using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GameShield;

string nativePath = Environment.GetEnvironmentVariable("GAMESHIELD_NATIVE_LIBRARY");
if (!string.IsNullOrEmpty(nativePath))
    NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, assembly, search) =>
        name == "gameshield_native" ? NativeLibrary.Load(nativePath) : IntPtr.Zero);
if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Native checks require macOS.");
string root = Path.Combine(Path.GetTempPath(), "gameshield-native-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int checks = 0;
void Assert(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine("PASS " + name); checks++; }
try
{
    Assert(Native.Debugger() == 0, "unattached process is clean");
    Assert(AntiDebugCheck.Evaluate().Status == CheckStatus.Clean, "Unity macOS native debugger bridge");
    byte[] message = Encoding.ASCII.GetBytes("abc"); byte[] hash = new byte[32];
    Assert(Native.Hash(message, (nuint)message.Length, hash) == 1 && hash.SequenceEqual(SHA256.HashData(message)), "native SHA256 known answer");
    byte[] empty = Array.Empty<byte>();
    Assert(Native.Hash(empty, 0, hash) == 1 && hash.SequenceEqual(SHA256.HashData(empty)), "native empty SHA256");
    using var rsa = RSA.Create(2048);
    var key = rsa.ExportParameters(false);
    byte[] signature = rsa.SignData(message, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    int Verify(byte[] data, byte[] sig, RSAParameters parameters) => Native.Verify(data, (nuint)data.Length, sig, (nuint)sig.Length,
        parameters.Modulus, (nuint)parameters.Modulus.Length, parameters.Exponent, (nuint)parameters.Exponent.Length);
    Assert(Verify(message, signature, key) == 1, "Apple Security verifies .NET RSA signature");
    Assert(Verify(Encoding.ASCII.GetBytes("abd"), signature, key) == 0, "changed signed message rejected");
    signature[0] ^= 1;
    Assert(Verify(message, signature, key) == 0, "modified signature rejected");
    signature[0] ^= 1;
    using var wrong = RSA.Create(2048);
    Assert(Verify(message, signature, wrong.ExportParameters(false)) == 0, "wrong public key rejected");
    foreach (int bits in new[] { 3072, 4096 })
    {
        using var sized = RSA.Create(bits);
        byte[] signed = sized.SignData(message, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Assert(Verify(message, signed, sized.ExportParameters(false)) == 1, "native RSA " + bits + " interoperability");
    }
    string file = Path.Combine(root, "save"), temporary = file + ".tmp";
    File.WriteAllText(file, "old"); File.WriteAllText(temporary, "new");
    Assert(Native.Replace(temporary, file) == 1 && File.ReadAllText(file) == "new" && !File.Exists(temporary), "native atomic replacement");
    Assert(Native.Replace(temporary, file) == 0 && File.ReadAllText(file) == "new", "failed replacement preserves existing file");
    string link = Path.Combine(root, "link"); File.CreateSymbolicLink(link, file);
    Assert(Native.IsLink(link) == 1 && Native.IsLink(file) == 0, "native symlink detection");
    Console.WriteLine($"{checks} macOS native checks passed.");
}
finally { Directory.Delete(root, true); }

internal static class Native
{
    [DllImport("gameshield_native", EntryPoint = "gameshield_debugger_attached")] internal static extern int Debugger();
    [DllImport("gameshield_native", EntryPoint = "gameshield_sha256")] internal static extern int Hash(byte[] data, nuint length, byte[] output);
    [DllImport("gameshield_native", EntryPoint = "gameshield_verify_manifest")] internal static extern int Verify(byte[] data, nuint length,
        byte[] signature, nuint signatureLength, byte[] modulus, nuint modulusLength, byte[] exponent, nuint exponentLength);
    [DllImport("gameshield_native", EntryPoint = "gameshield_atomic_replace")] internal static extern int Replace(string temporary, string destination);
    [DllImport("gameshield_native", EntryPoint = "gameshield_path_is_link")] internal static extern int IsLink(string path);
}
