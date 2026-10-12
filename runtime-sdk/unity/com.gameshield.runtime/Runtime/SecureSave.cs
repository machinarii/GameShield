#nullable disable
using System;
using System.IO;
using System.Security.Cryptography;

namespace GameShield
{
    /// <summary>
    /// Compatible HMAC-SHA256 saves: 32-byte MAC followed by payload. Supply a
    /// persistent game key; changing it requires migrating existing saves.
    /// Client-held keys and valid old saves remain extractable/replayable.
    /// </summary>
    public static class SecureSave
    {
        private const int MacLength = 32;
        public const int DefaultMaximumPayloadBytes = 64 * 1024 * 1024;

        public static void WriteSignedFile(string path, byte[] payload, byte[] key)
        {
            ValidateKey(key);
            if (payload == null) throw new ArgumentNullException(nameof(payload));
            if (payload.Length > DefaultMaximumPayloadBytes) throw new ArgumentException("Save exceeds size limit.", nameof(payload));
            using var hmac = new HMACSHA256(key);
            byte[] mac = hmac.ComputeHash(payload);
            RuntimeFiles.WriteAtomic(path, stream => { stream.Write(mac, 0, mac.Length); stream.Write(payload, 0, payload.Length); });
        }

        /// <summary>Returns false with null output for invalid files, keys, or recoverable I/O failures.</summary>
        public static bool TryReadVerifiedFile(string path, byte[] key, out byte[] payload,
            int maximumPayloadBytes = DefaultMaximumPayloadBytes)
        {
            payload = null;
            if (key == null || key.Length < 16 || maximumPayloadBytes < 0 || maximumPayloadBytes > int.MaxValue - MacLength) return false;
            try
            {
                byte[] raw = RuntimeFiles.ReadBounded(path, maximumPayloadBytes + MacLength);
                if (raw.Length < MacLength) return false;
                using var hmac = new HMACSHA256(key);
                byte[] computed = hmac.ComputeHash(raw, MacLength, raw.Length - MacLength);
                int difference = 0;
                for (int i = 0; i < MacLength; ++i) difference |= raw[i] ^ computed[i];
                if (difference != 0) return false;
                payload = new byte[raw.Length - MacLength];
                Buffer.BlockCopy(raw, MacLength, payload, 0, payload.Length);
                return true;
            }
            catch (InvalidDataException) { return false; }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (ArgumentException) { return false; }
            catch (CryptographicException) { return false; }
        }

        internal static void ValidateKey(byte[] key)
        {
            if (key == null || key.Length < 16) throw new ArgumentException("A key of at least 16 bytes is required.", nameof(key));
        }
    }
}
