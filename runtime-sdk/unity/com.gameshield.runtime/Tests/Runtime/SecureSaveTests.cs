using System;
using System.IO;
using System.Text;
using NUnit.Framework;

namespace GameShield.Tests
{
    /// <summary>
    /// These are the correctness tests the PRD's requirement N3 (under 0.1%
    /// false-positive integrity failures) depends on: if SecureSave can't
    /// reliably tell "untouched" from "edited," the false-positive/false-negative
    /// rate is unknowable. Run via Window > General > Test Runner > PlayMode (or
    /// EditMode; this class has no engine dependency).
    /// </summary>
    public class SecureSaveTests
    {
        private string _tempPath;
        private byte[] _key;

        [SetUp]
        public void SetUp()
        {
            _tempPath = Path.Combine(Path.GetTempPath(), $"gameshield-test-{Guid.NewGuid():N}.sav");
            _key = Encoding.UTF8.GetBytes("test-key-not-for-production-use");
        }

        [TearDown]
        public void TearDown()
        {
            if (File.Exists(_tempPath)) File.Delete(_tempPath);
        }

        [Test]
        public void RoundTrip_UnmodifiedFile_VerifiesAndReturnsOriginalPayload()
        {
            byte[] payload = Encoding.UTF8.GetBytes("{\"level\":12,\"gold\":450}");
            SecureSave.WriteSignedFile(_tempPath, payload, _key);

            bool ok = SecureSave.TryReadVerifiedFile(_tempPath, _key, out byte[] result);

            Assert.IsTrue(ok, "an untouched signed file must verify");
            Assert.AreEqual(payload, result);
        }

        [Test]
        public void TamperedPayload_SingleByteFlip_FailsVerification()
        {
            byte[] payload = Encoding.UTF8.GetBytes("{\"level\":12,\"gold\":450}");
            SecureSave.WriteSignedFile(_tempPath, payload, _key);

            // Simulate a player editing the save in a hex editor: flip one byte
            // in the payload region, leave the MAC untouched.
            byte[] raw = File.ReadAllBytes(_tempPath);
            raw[raw.Length - 1] ^= 0xFF;
            File.WriteAllBytes(_tempPath, raw);

            bool ok = SecureSave.TryReadVerifiedFile(_tempPath, _key, out byte[] result);

            Assert.IsFalse(ok, "a single-byte edit to the payload must fail verification");
            Assert.IsNull(result);
        }

        [Test]
        public void WrongKey_FailsVerification()
        {
            byte[] payload = Encoding.UTF8.GetBytes("{\"level\":12,\"gold\":450}");
            SecureSave.WriteSignedFile(_tempPath, payload, _key);

            byte[] wrongKey = Encoding.UTF8.GetBytes("a-completely-different-key-value");
            bool ok = SecureSave.TryReadVerifiedFile(_tempPath, wrongKey, out byte[] result);

            Assert.IsFalse(ok, "verifying with the wrong key must fail, not silently succeed");
        }

        [Test]
        public void TruncatedFile_FailsVerificationInsteadOfThrowing()
        {
            byte[] payload = Encoding.UTF8.GetBytes("{\"level\":12,\"gold\":450}");
            SecureSave.WriteSignedFile(_tempPath, payload, _key);

            byte[] raw = File.ReadAllBytes(_tempPath);
            File.WriteAllBytes(_tempPath, new byte[] { raw[0] }); // leave 1 byte, below MAC length

            bool ok = SecureSave.TryReadVerifiedFile(_tempPath, _key, out byte[] result);

            Assert.IsFalse(ok, "a truncated file must fail gracefully, never throw or return garbage");
        }

        [Test]
        public void MissingFile_ReturnsFalseWithoutThrowing()
        {
            bool ok = SecureSave.TryReadVerifiedFile(
                Path.Combine(Path.GetTempPath(), "gameshield-does-not-exist.sav"), _key, out byte[] result);

            Assert.IsFalse(ok);
            Assert.IsNull(result);
        }

        [Test]
        public void EmptyPayload_StillRoundTrips()
        {
            byte[] payload = Array.Empty<byte>();
            SecureSave.WriteSignedFile(_tempPath, payload, _key);

            bool ok = SecureSave.TryReadVerifiedFile(_tempPath, _key, out byte[] result);

            Assert.IsTrue(ok);
            Assert.AreEqual(0, result.Length);
        }
    }
}
