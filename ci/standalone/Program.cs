using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GameShield;
using UnityEngine;

internal static class Program
{
    private static readonly byte[] Key = Enumerable.Repeat((byte)0x0b, 20).ToArray();
    private static readonly List<(string Name, Action Run)> Cases = new List<(string, Action)>();
    private static string Root;
    private static string Save => Path.Combine(Root, "save.dat");
    private static string Artifact => Path.Combine(Root, "game.dll");
    private static string Manifest => Path.Combine(Root, "manifest.json");
    private static RSA Signing;

    private static int Main()
    {
        Root = Path.Combine(Path.GetTempPath(), "gameshield-checks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
        Application.dataPath = Path.Combine(Root, "Game_Data");
        Signing = RSA.Create(2048);
        RegisterCases();
        int failures = 0;
        try
        {
            foreach (var test in Cases)
            {
                IntegrityCheck.Reset(); Application.QuitCount = 0; Debug.Messages.Clear();
                GameShieldManager.Status = CheckResult.Clean;
                try { test.Run(); Console.WriteLine("PASS " + test.Name); }
                catch (Exception e) { failures++; Console.Error.WriteLine("FAIL " + test.Name + ": " + e); }
            }
            Console.WriteLine($"{Cases.Count - failures}/{Cases.Count} checks passed (actual runtime sources; Unity host facade).");
        }
        finally { Signing.Dispose(); Directory.Delete(Root, true); }
        return failures == 0 ? 0 : 1;
    }

    private static void Test(string name, Action run) => Cases.Add((name, run));
    private static void Assert(bool condition, string message = "Assertion failed") { if (!condition) throw new Exception(message); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private static void Equal(byte[] left, byte[] right) => Assert(left.SequenceEqual(right), "Bytes differ");
    private static void Status(CheckStatus expected, CheckResult result) => Assert(result.Status == expected, $"Expected {expected}, got {result.Status}: {result.Reason}");

    private static void RegisterCases()
    {
        Test("Save matches RFC 4231 HMAC-SHA256 known answer", () => {
            var payload = Encoding.ASCII.GetBytes("Hi There"); SecureSave.WriteSignedFile(Save, payload, Key);
            var raw = File.ReadAllBytes(Save);
            Assert(Convert.ToHexString(raw.AsSpan(0, 32)).ToLowerInvariant() == "b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7");
            Assert(SecureSave.TryReadVerifiedFile(Save, Key, out var result)); Equal(payload, result);
        });
        Test("Save replacement preserves format and new payload", () => {
            SecureSave.WriteSignedFile(Save, new byte[] { 1 }, Key); SecureSave.WriteSignedFile(Save, new byte[] { 2, 3 }, Key);
            Assert(SecureSave.TryReadVerifiedFile(Save, Key, out var result)); Equal(new byte[] { 2, 3 }, result);
        });
        Test("Interrupted atomic write preserves last good file", () => {
            File.WriteAllBytes(Save, new byte[] { 9 });
            Throws<IOException>(() => RuntimeFiles.WriteAtomic(Save, stream => { stream.WriteByte(7); throw new IOException("simulated interrupted write"); }));
            Equal(new byte[] { 9 }, File.ReadAllBytes(Save)); Assert(Directory.GetFiles(Root, "save.dat.*.tmp").Length == 0);
        });
        Test("Invalid save reads always clear output", () => {
            SecureSave.WriteSignedFile(Save, new byte[] { 1, 2 }, Key);
            byte[] bytes = File.ReadAllBytes(Save); bytes[bytes.Length - 1] ^= 1; File.WriteAllBytes(Save, bytes);
            Assert(!SecureSave.TryReadVerifiedFile(Save, Key, out var output) && output == null);
            Assert(!SecureSave.TryReadVerifiedFile(Save, new byte[32], out output) && output == null);
            File.WriteAllBytes(Save, new byte[] { 1 }); Assert(!SecureSave.TryReadVerifiedFile(Save, Key, out output) && output == null);
            Assert(!SecureSave.TryReadVerifiedFile(Save + ".missing", Key, out output) && output == null);
        });
        Test("Save size bound is checked before allocation", () => {
            using (var stream = File.Create(Save)) stream.SetLength(100_000_000);
            Assert(!SecureSave.TryReadVerifiedFile(Save, Key, out var result, 1024) && result == null);
        });
        Test("Save empty payload and invalid key contracts", () => {
            SecureSave.WriteSignedFile(Save, Array.Empty<byte>(), Key);
            Assert(SecureSave.TryReadVerifiedFile(Save, Key, out var result) && result.Length == 0);
            Throws<ArgumentException>(() => SecureSave.WriteSignedFile(Save, Array.Empty<byte>(), Array.Empty<byte>()));
            Assert(!SecureSave.TryReadVerifiedFile(Save, null, out result) && result == null);
            Assert(!SecureSave.TryReadVerifiedFile(Root, Key, out result) && result == null);
        });
        Test("Signed manifest detects artifact mismatch", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1, 2, 3 }); Sign(ValidJson()); Assert(Load());
            Status(CheckStatus.Clean, Evaluate()); File.WriteAllBytes(Artifact, new byte[] { 4 }); Status(CheckStatus.TamperDetected, Evaluate());
        });
        Test("Editing manifest and file cannot forge signature", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1 }); Sign(ValidJson());
            File.WriteAllBytes(Artifact, new byte[] { 2 }); File.WriteAllBytes(Manifest, ValidJson());
            Assert(!Load()); Status(CheckStatus.Misconfigured, Evaluate());
        });
        Test("Invalid manifest reload clears trusted state", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1 }); Sign(ValidJson()); Assert(Load());
            File.Delete(Manifest + ".sig"); Assert(!Load()); Status(CheckStatus.Misconfigured, Evaluate());
        });
        Test("Wrong manifest key rejected", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1 }); Sign(ValidJson());
            using var wrong = RSA.Create(2048); var key = wrong.ExportParameters(false);
            Assert(!IntegrityCheck.LoadBaselineFromManifest(Manifest, Manifest + ".sig", Convert.ToBase64String(key.Modulus), Convert.ToBase64String(key.Exponent)));
        });
        Test("Signed malformed, duplicate, and invalid-hash manifests rejected", () => {
            foreach (string json in new[] { "not json", "{}", "{\"version\":2,\"files\":[]}",
                "{\"version\":1,\"files\":[null]}",
                "{\"version\":1,\"files\":[{\"fileName\":\"game.dll\",\"sha256Base64\":\"AA==\"}]}",
                "{\"version\":1,\"files\":[{\"fileName\":\"../game.dll\",\"sha256Base64\":\"" + Convert.ToBase64String(new byte[32]) + "\"}]}" })
            { Sign(Encoding.UTF8.GetBytes(json)); Assert(!Load()); }
            File.WriteAllBytes(Artifact, new byte[] { 1 }); var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(new { version = 1, files = new[] { Entry(), Entry() } });
            Sign(jsonBytes); Assert(!Load());
            using (var stream = File.Create(Manifest)) stream.SetLength(2 * 1024 * 1024); Assert(!Load());
        });
        Test("Missing files, uncovered entries, empty lists are explicit", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1 }); Sign(ValidJson()); Assert(Load());
            Status(CheckStatus.Misconfigured, IntegrityCheck.Evaluate(Root, Array.Empty<string>()));
            Status(CheckStatus.Misconfigured, IntegrityCheck.Evaluate(Root, new[] { "unknown.dll" }));
            File.Delete(Artifact); Status(CheckStatus.Missing, Evaluate());
        });
        Test("Diagnostic fallback never creates actionable detection", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1 }); Status(CheckStatus.Diagnostic, IntegrityCheck.Evaluate(Root, new[] { "game.dll" }, true));
            File.WriteAllBytes(Artifact, new byte[] { 2 }); var result = IntegrityCheck.Evaluate(Root, new[] { "game.dll" }, true);
            Status(CheckStatus.Diagnostic, result); Assert(!result.CanRespond);
        });
        Test("Mac manifests live outside app signing seal", () => {
            string appContents = Path.Combine(Root, "MyGame.app", "Contents");
            Assert(RuntimeFiles.BuildRoot(appContents, true) == Root);
            Assert(RuntimeFiles.BuildRoot(Path.Combine(Root, "MyGame_Data"), false) == Root);
        });
        Test("Path traversal and linked artifacts rejected", () => {
            foreach (string path in new[] { "../escape", "/absolute", "C:/absolute", "a\\b", "a//b", "./a" })
                Throws<ArgumentException>(() => RuntimeFiles.Resolve(Root, path));
            File.WriteAllBytes(Artifact, new byte[] { 1 }); string link = Path.Combine(Root, "linked.dll");
            File.CreateSymbolicLink(link, Artifact); Throws<ArgumentException>(() => RuntimeFiles.Resolve(Root, "linked.dll")); File.Delete(link);
        });
        Test("Bundles round-trip empty and partial AES blocks", () => {
            var enc = RandomNumberGenerator.GetBytes(32); var mac = RandomNumberGenerator.GetBytes(32);
            foreach (int length in new[] { 0, 1, 15, 16, 17, 1001 }) {
                var plain = RandomNumberGenerator.GetBytes(length); File.WriteAllBytes(Save, AuthenticatedBundle.CreateEnvelope(plain, enc, mac));
                Equal(plain, AuthenticatedBundle.ReadFile(Save, enc, mac));
            }
        });
        Test("Bundles authenticate header, ciphertext, and tag", () => {
            var enc = RandomNumberGenerator.GetBytes(32); var mac = RandomNumberGenerator.GetBytes(32);
            var envelope = AuthenticatedBundle.CreateEnvelope(new byte[] { 1, 2, 3 }, enc, mac);
            foreach (int offset in new[] { 4, 28, envelope.Length - 1 }) {
                var changed = (byte[])envelope.Clone(); changed[offset] ^= 1; File.WriteAllBytes(Save, changed);
                Throws<CryptographicException>(() => AuthenticatedBundle.ReadFile(Save, enc, mac));
            }
            File.WriteAllBytes(Save, envelope); Throws<CryptographicException>(() => AuthenticatedBundle.ReadFile(Save, enc, RandomNumberGenerator.GetBytes(32)));
        });
        Test("Bundle size, format, and key validation", () => {
            var enc = RandomNumberGenerator.GetBytes(32); var mac = RandomNumberGenerator.GetBytes(32);
            File.WriteAllBytes(Save, AuthenticatedBundle.CreateEnvelope(new byte[100], enc, mac));
            Throws<InvalidDataException>(() => AuthenticatedBundle.ReadFile(Save, enc, mac, 50));
            var raw = File.ReadAllBytes(Save); raw[20] ^= 1; File.WriteAllBytes(Save, raw);
            Throws<InvalidDataException>(() => AuthenticatedBundle.ReadFile(Save, enc, mac));
            Throws<ArgumentException>(() => AuthenticatedBundle.CreateEnvelope(new byte[1], enc, enc));
        });
        Test("Intervals reject zero, reversed, NaN, and infinity", () => {
            var config = new GameShieldConfig(); Assert(config.ValidateIntervals());
            foreach (float invalid in new[] { 0f, -1f, float.NaN, float.PositiveInfinity, 50f }) {
                config.checkIntervalMinSeconds = invalid; Assert(!config.ValidateIntervals());
            }
        });
        Test("Weak hints and configuration failures cannot terminate", () => {
            var config = new GameShieldConfig { enableIntegrityCheck = false, policy = TamperPolicy.Terminate };
            int callbacks = 0; config.onTamperDetected = _ => callbacks++;
            var runner = new GameShieldRunner(); runner.Begin(config);
            foreach (CheckStatus status in new[] { CheckStatus.Diagnostic, CheckStatus.Missing, CheckStatus.Misconfigured, CheckStatus.Unreadable, CheckStatus.Unsupported })
                Report(runner, new CheckResult(status, "test"));
            Assert(callbacks == 0 && Application.QuitCount == 0);
            Report(runner, new CheckResult(CheckStatus.TamperDetected, "confirmed")); Assert(callbacks == 1 && Application.QuitCount == 1);
            Report(runner, CheckResult.Clean); Status(CheckStatus.TamperDetected, GameShieldManager.Status);
        });
        Test("Failing callback does not bypass termination", () => {
            var config = new GameShieldConfig { enableIntegrityCheck = false, policy = TamperPolicy.Terminate, onTamperDetected = _ => throw new Exception("game error") };
            var runner = new GameShieldRunner(); runner.Begin(config); Report(runner, new CheckResult(CheckStatus.TamperDetected, "confirmed"));
            Assert(Application.QuitCount == 1 && Debug.Messages.Any(message => message.Contains("callback failed")));
        });
        Test("Check loop schedules with realtime wait", () => {
            var runner = new GameShieldRunner(); runner.Begin(new GameShieldConfig { enableAntiDebug = false, enableIntegrityCheck = false });
            Assert(runner.Routine.MoveNext() && runner.Routine.Current == null);
            Assert(runner.Routine.MoveNext() && runner.Routine.Current is WaitForSecondsRealtime);
        });
        Test("Background integrity result returns to loop", () => {
            File.WriteAllBytes(Artifact, new byte[] { 1 });
            var runner = new GameShieldRunner(); runner.Begin(new GameShieldConfig { enableAntiDebug = false, allowDiagnosticSessionBaseline = true, protectedAssemblyNames = new List<string> { "game.dll" } });
            Assert(runner.Routine.MoveNext()); Assert(runner.Routine.MoveNext());
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!(runner.Routine.Current is WaitForSecondsRealtime) && DateTime.UtcNow < deadline) { Thread.Sleep(1); Assert(runner.Routine.MoveNext()); }
            Assert(runner.Routine.Current is WaitForSecondsRealtime); Status(CheckStatus.Diagnostic, GameShieldManager.Status);
        });
    }

    private static object Entry() => new { fileName = "game.dll", sha256Base64 = Convert.ToBase64String(SHA256.HashData(File.ReadAllBytes(Artifact))) };
    private static byte[] ValidJson() => JsonSerializer.SerializeToUtf8Bytes(new { version = 1, files = new[] { Entry() } });
    private static void Sign(byte[] json) { File.WriteAllBytes(Manifest, json); File.WriteAllBytes(Manifest + ".sig", Signing.SignData(json, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)); }
    private static bool Load() { var key = Signing.ExportParameters(false); return IntegrityCheck.LoadBaselineFromManifest(Manifest, Manifest + ".sig", Convert.ToBase64String(key.Modulus), Convert.ToBase64String(key.Exponent)); }
    private static CheckResult Evaluate() => IntegrityCheck.Evaluate(Root, new[] { "game.dll" });
    private static void Report(GameShieldRunner runner, CheckResult result) => typeof(GameShieldRunner).GetMethod("Report", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(runner, new object[] { result });
}
