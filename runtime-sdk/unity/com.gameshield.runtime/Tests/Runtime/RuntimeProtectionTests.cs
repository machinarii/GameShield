using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;

namespace GameShield.Tests
{
    public class RuntimeProtectionTests
    {
        private string _root;
        private byte[] _key;
        [SetUp] public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "gameshield-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root); _key = new byte[32]; _key[0] = 1; IntegrityCheck.Reset();
        }
        [TearDown] public void TearDown() { IntegrityCheck.Reset(); Directory.Delete(_root, true); }
        [Test] public void SaveReplacementAndFailedReadOutput()
        {
            string path = Path.Combine(_root, "save");
            SecureSave.WriteSignedFile(path, new byte[] { 1 }, _key);
            SecureSave.WriteSignedFile(path, new byte[] { 2 }, _key);
            Assert.IsTrue(SecureSave.TryReadVerifiedFile(path, _key, out byte[] result));
            CollectionAssert.AreEqual(new byte[] { 2 }, result);
            File.WriteAllBytes(path, new byte[100]);
            Assert.IsFalse(SecureSave.TryReadVerifiedFile(path, _key, out result, 1)); Assert.IsNull(result);
        }
        [Test] public void HmacKnownAnswer()
        {
            byte[] key = new byte[20]; for (int i = 0; i < key.Length; ++i) key[i] = 0x0b;
            string path = Path.Combine(_root, "save"); SecureSave.WriteSignedFile(path, Encoding.ASCII.GetBytes("Hi There"), key);
            string actual = BitConverter.ToString(File.ReadAllBytes(path), 0, 32).Replace("-", "").ToLowerInvariant();
            Assert.AreEqual("b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7", actual);
        }
        [Test] public void SignedManifestRejectsChangesAndMissingFiles()
        {
            string artifact = Path.Combine(_root, "game.dll"), manifest = Path.Combine(_root, "manifest.json");
            File.WriteAllBytes(artifact, new byte[] { 1 });
            using var sha = SHA256.Create();
            string json = "{\"version\":1,\"files\":[{\"fileName\":\"game.dll\",\"sha256Base64\":\"" + Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(artifact))) + "\"}]}";
            using var rsa = RSA.Create(); rsa.KeySize = 2048;
            byte[] bytes = Encoding.UTF8.GetBytes(json); File.WriteAllBytes(manifest, bytes);
            File.WriteAllBytes(manifest + ".sig", rsa.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            var key = rsa.ExportParameters(false);
            Assert.IsTrue(IntegrityCheck.LoadBaselineFromManifest(manifest, manifest + ".sig", Convert.ToBase64String(key.Modulus), Convert.ToBase64String(key.Exponent)));
            Assert.AreEqual(CheckStatus.Clean, IntegrityCheck.Evaluate(_root, new[] { "game.dll" }).Status);
            File.WriteAllBytes(artifact, new byte[] { 2 }); Assert.AreEqual(CheckStatus.TamperDetected, IntegrityCheck.Evaluate(_root, new[] { "game.dll" }).Status);
            File.Delete(artifact); Assert.AreEqual(CheckStatus.Missing, IntegrityCheck.Evaluate(_root, new[] { "game.dll" }).Status);
            File.AppendAllText(manifest, " ");
            Assert.IsFalse(IntegrityCheck.LoadBaselineFromManifest(manifest, manifest + ".sig", Convert.ToBase64String(key.Modulus), Convert.ToBase64String(key.Exponent)));
            Assert.AreEqual(CheckStatus.Misconfigured, IntegrityCheck.Evaluate(_root, new[] { "game.dll" }).Status);
        }
        [Test] public void BundlesRejectTamperingBeforeLoading()
        {
            byte[] enc = new byte[32], mac = new byte[32]; enc[0] = 1; mac[0] = 2;
            byte[] payload = new byte[] { 1, 2, 3 }; string path = Path.Combine(_root, "bundle");
            byte[] raw = AuthenticatedBundle.CreateEnvelope(payload, enc, mac); File.WriteAllBytes(path, raw);
            CollectionAssert.AreEqual(payload, AuthenticatedBundle.ReadFile(path, enc, mac));
            raw[28] ^= 1; File.WriteAllBytes(path, raw);
            Assert.Throws<CryptographicException>(() => AuthenticatedBundle.ReadFile(path, enc, mac));
        }
        [Test] public void DiagnosticsCannotRespond()
        {
            Assert.IsFalse(new CheckResult(CheckStatus.Diagnostic, "timing-anomaly").CanRespond);
            Assert.IsFalse(new CheckResult(CheckStatus.Missing, "missing-file").CanRespond);
            Assert.IsTrue(new CheckResult(CheckStatus.TamperDetected, "confirmed").CanRespond);
        }
    }
}
