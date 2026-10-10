using System;
using System.IO;
using System.Security.Cryptography;

namespace GameShield
{
    /// <summary>
    /// HMAC-SHA256-signed save files: a save edited outside the game fails
    /// verification on load instead of being trusted. This protects local
    /// integrity (no silent save-editing); it does NOT replace server-side
    /// validation for anything that affects an online economy or leaderboard --
    /// pair it with server checks for that case (PRD requirement F5/non-goal on
    /// server-side protocol protection).
    ///
    /// Key management is the part you must not skip: do not ship the key as a
    /// literal in this file. Derive it per-build (e.g. injected by your build
    /// pipeline / the game-shield CLI packer) so a key extracted from one build
    /// doesn't unlock every player's saves across every version.
    /// </summary>
    public static class SecureSave
    {
        private const int MacLength = 32; // SHA-256 output size in bytes

        public static void WriteSignedFile(string path, byte[] payload, byte[] key)
        {
            using var hmac = new HMACSHA256(key);
            byte[] mac = hmac.ComputeHash(payload);

            using var stream = File.Create(path);
            stream.Write(mac, 0, mac.Length);
            stream.Write(payload, 0, payload.Length);
        }

        /// <summary>Returns false (and no payload) if the file is missing, truncated, or the MAC doesn't match.</summary>
        public static bool TryReadVerifiedFile(string path, byte[] key, out byte[] payload)
        {
            payload = null;
            if (!File.Exists(path)) return false;

            byte[] raw = File.ReadAllBytes(path);
            if (raw.Length < MacLength) return false;

            byte[] storedMac = new byte[MacLength];
            byte[] body = new byte[raw.Length - MacLength];
            Array.Copy(raw, 0, storedMac, 0, MacLength);
            Array.Copy(raw, MacLength, body, 0, body.Length);

            using var hmac = new HMACSHA256(key);
            byte[] computedMac = hmac.ComputeHash(body);

            if (!FixedTimeEquals(storedMac, computedMac)) return false;

            payload = body;
            return true;
        }

        /// <summary>Constant-time comparison so mismatch timing doesn't leak how many bytes matched.</summary>
        private static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
