using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameShield;

internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--version") { Console.WriteLine("GameShield.Tool 0.3.0"); return 0; }
            if (args.Length == 0 || args[0] == "--help")
            {
                Console.WriteLine("GameShield build support (.NET 8)\n" +
                    "  keygen --out <private-directory>\n" +
                    "  manifest --root <build-directory> --key <signing-private.pem> --allow-list <paths.json>\n" +
                    "  bundle --input <plain-bundle> --output <encrypted-bundle> --keys <bundle-keys.json>\n" +
                    "Allow-list format: a JSON array of forward-slash build-relative paths.\n" +
                    "Keep private signing keys outside shipped builds. These tools do not obfuscate binaries.");
                return 0;
            }
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 1; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || !args[i].StartsWith("--", StringComparison.Ordinal) || !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Expected unique --option value pairs.");
            }
            string Need(string name) => options.TryGetValue(name, out string? value) ? value : throw new ArgumentException("Missing " + name);
            switch (args[0])
            {
                case "keygen":
                    RequireOptions(options, "--out");
                    Keygen(Need("--out")); break;
                case "manifest":
                    RequireOptions(options, "--root", "--key", "--allow-list");
                    Manifest(Need("--root"), Need("--key"), Need("--allow-list")); break;
                case "bundle":
                    RequireOptions(options, "--input", "--output", "--keys");
                    Bundle(Need("--input"), Need("--output"), Need("--keys")); break;
                default: throw new ArgumentException("Unknown command: " + args[0]);
            }
            return 0;
        }
        catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException ||
                                  e is CryptographicException || e is JsonException || e is FormatException)
        { Console.Error.WriteLine("GameShield: " + e.Message); return 1; }
    }

    private static void RequireOptions(Dictionary<string, string> options, params string[] names)
    {
        if (options.Count != names.Length || options.Keys.Any(key => !names.Contains(key)))
            throw new ArgumentException("Incorrect command options. Use --help.");
    }

    private static void Keygen(string directory)
    {
        directory = Path.GetFullPath(directory);
        // A new directory prevents partially replacing an existing signing identity.
        if (Directory.Exists(directory) || File.Exists(directory)) throw new ArgumentException("Key output directory must not exist.");
        Directory.CreateDirectory(directory);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        using var rsa = RSA.Create(3072);
        var parameters = rsa.ExportParameters(false);
        WriteNew(Path.Combine(directory, "signing-private.pem"), Encoding.ASCII.GetBytes(rsa.ExportRSAPrivateKeyPem()), true);
        WriteNew(Path.Combine(directory, "signing-public.json"), JsonSerializer.SerializeToUtf8Bytes(new {
            modulusBase64 = Convert.ToBase64String(parameters.Modulus!), exponentBase64 = Convert.ToBase64String(parameters.Exponent!) }), false);
        WriteNew(Path.Combine(directory, "bundle-keys.json"), JsonSerializer.SerializeToUtf8Bytes(new {
            encryptionKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            authenticationKeyBase64 = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }), true);
        Console.WriteLine("Created signing and independent bundle keys in " + directory);
    }

    private static void Manifest(string root, string privateKey, string allowList)
    {
        root = Path.GetFullPath(root);
        if (!Directory.Exists(root)) throw new ArgumentException("Build root must exist.");
        string[] paths = JsonSerializer.Deserialize<string[]>(RuntimeFiles.ReadBounded(allowList, 1024 * 1024)) ?? throw new ArgumentException("Invalid allow-list.");
        if (paths.Length == 0) throw new ArgumentException("Allow-list is empty.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<object>();
        foreach (string relative in paths.OrderBy(path => path, StringComparer.Ordinal))
        {
            string path = RuntimeFiles.Resolve(root, relative);
            if (!seen.Add(relative)) throw new ArgumentException("Duplicate allow-list entry: " + relative);
            if (relative.Equals("gameshield-manifest.json", StringComparison.OrdinalIgnoreCase) || relative.Equals("gameshield-manifest.json.sig", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("A manifest cannot include itself.");
            using var stream = File.OpenRead(path);
            byte[] digest = SHA256.HashData(stream);
            files.Add(new { fileName = relative, sha256Base64 = Convert.ToBase64String(digest) });
        }
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, files });
        if (json.Length > 1024 * 1024) throw new ArgumentException("Manifest exceeds runtime size limit.");
        using var rsa = RSA.Create();
        rsa.ImportFromPem(Encoding.ASCII.GetString(RuntimeFiles.ReadBounded(privateKey, 32 * 1024)));
        if (rsa.KeySize < 2048 || rsa.KeySize > 4096) throw new ArgumentException("RSA key must be 2048–4096 bits.");
        byte[] signature = rsa.SignData(json, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        string output = Path.Combine(root, "gameshield-manifest.json");
        RuntimeFiles.WriteAtomic(output + ".sig", file => file.Write(signature));
        RuntimeFiles.WriteAtomic(output, file => file.Write(json));
        Console.WriteLine("Signed " + files.Count + " artifact(s): " + output);
    }

    private static void Bundle(string input, string output, string keysPath)
    {
        if (Path.GetFullPath(input).Equals(Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Input and output must differ.");
        using var keys = JsonDocument.Parse(RuntimeFiles.ReadBounded(keysPath, 16 * 1024));
        if (!keys.RootElement.TryGetProperty("encryptionKeyBase64", out var encryption) ||
            !keys.RootElement.TryGetProperty("authenticationKeyBase64", out var authentication)) throw new ArgumentException("Invalid bundle key file.");
        byte[] encryptionKey = Convert.FromBase64String(encryption.GetString() ?? "");
        byte[] authenticationKey = Convert.FromBase64String(authentication.GetString() ?? "");
        byte[] plain = RuntimeFiles.ReadBounded(input, AuthenticatedBundle.DefaultMaximumBundleBytes);
        try
        {
            byte[] envelope = AuthenticatedBundle.CreateEnvelope(plain, encryptionKey, authenticationKey);
            RuntimeFiles.WriteAtomic(output, file => file.Write(envelope));
        }
        finally { Array.Clear(plain); Array.Clear(encryptionKey); Array.Clear(authenticationKey); }
        Console.WriteLine("Wrote authenticated bundle: " + Path.GetFullPath(output));
    }

    private static void WriteNew(string path, byte[] bytes, bool secret)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (secret && !OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        stream.Write(bytes); stream.Flush(true);
    }
}
