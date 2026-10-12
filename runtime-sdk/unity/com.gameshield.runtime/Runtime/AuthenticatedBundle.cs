using System;
using System.IO;
using System.Security.Cryptography;

namespace GameShield
{
    /// <summary>Authenticated GSB1 envelopes; AES-256-CTR with an independent HMAC-SHA256 key.</summary>
    public static class AuthenticatedBundle
    {
        public const int DefaultMaximumBundleBytes = 256 * 1024 * 1024;
        private const int HeaderLength = 28;
        private const int MacLength = 32;
        public static byte[] ReadFile(string path, byte[] encryptionKey, byte[] authenticationKey,
            int maximumBundleBytes = DefaultMaximumBundleBytes)
        {
            if (encryptionKey == null || encryptionKey.Length != 32) throw new ArgumentException("AES-256 requires a 32-byte key.");
            SecureSave.ValidateKey(authenticationKey);
            if (authenticationKey.Length == encryptionKey.Length)
            {
                int same = 0;
                for (int i = 0; i < encryptionKey.Length; ++i) same |= encryptionKey[i] ^ authenticationKey[i];
                if (same == 0) throw new ArgumentException("Encryption and authentication keys must be independent.");
            }
            if (maximumBundleBytes < 0 || maximumBundleBytes > int.MaxValue - HeaderLength - MacLength) throw new ArgumentOutOfRangeException(nameof(maximumBundleBytes));
            byte[] raw = RuntimeFiles.ReadBounded(path, maximumBundleBytes + HeaderLength + MacLength);
            if (raw.Length < HeaderLength + MacLength || raw[0] != 'G' || raw[1] != 'S' || raw[2] != 'B' || raw[3] != '1')
                throw new InvalidDataException("Unsupported bundle format.");
            ulong size = 0;
            for (int i = 0; i < 8; ++i) size |= (ulong)raw[20 + i] << (8 * i);
            if (size != (ulong)(raw.Length - HeaderLength - MacLength)) throw new InvalidDataException("Invalid bundle length.");
            using var hmac = new HMACSHA256(authenticationKey);
            byte[] mac = hmac.ComputeHash(raw, 0, raw.Length - MacLength);
            int diff = 0;
            for (int i = 0; i < MacLength; ++i) diff |= mac[i] ^ raw[raw.Length - MacLength + i];
            if (diff != 0) throw new CryptographicException("Bundle authentication failed.");
            using var aes = Aes.Create();
            aes.Key = encryptionKey; aes.Mode = CipherMode.ECB; aes.Padding = PaddingMode.None;
            using var encryptor = aes.CreateEncryptor();
            byte[] counter = new byte[16]; Buffer.BlockCopy(raw, 4, counter, 0, 16);
            byte[] block = new byte[16]; byte[] output = new byte[(int)size];
            for (int offset = 0; offset < output.Length; offset += 16)
            {
                encryptor.TransformBlock(counter, 0, 16, block, 0);
                for (int i = 0; i < Math.Min(16, output.Length - offset); ++i) output[offset + i] = (byte)(raw[HeaderLength + offset + i] ^ block[i]);
                for (int i = 15; i >= 0; --i) if (++counter[i] != 0) break;
            }
            Array.Clear(block, 0, block.Length);
            return output;
        }

        public static byte[] CreateEnvelope(byte[] plain, byte[] encryptionKey, byte[] authenticationKey)
        {
            if (plain == null || plain.Length > DefaultMaximumBundleBytes) throw new ArgumentException("Invalid bundle size.");
            if (encryptionKey == null || encryptionKey.Length != 32) throw new ArgumentException("AES-256 requires a 32-byte key.");
            SecureSave.ValidateKey(authenticationKey);
            if (encryptionKey.Length == authenticationKey.Length)
            {
                int diff = 0;
                for (int i = 0; i < encryptionKey.Length; ++i) diff |= encryptionKey[i] ^ authenticationKey[i];
                if (diff == 0) throw new ArgumentException("Keys must be independent.");
            }
            byte[] raw = new byte[HeaderLength + plain.Length + MacLength];
            raw[0] = (byte)'G'; raw[1] = (byte)'S'; raw[2] = (byte)'B'; raw[3] = (byte)'1';
            byte[] counter = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(counter);
            Buffer.BlockCopy(counter, 0, raw, 4, 16);
            for (int i = 0; i < 8; ++i) raw[20 + i] = (byte)((ulong)plain.Length >> (8 * i));
            using var aes = Aes.Create();
            aes.Key = encryptionKey; aes.Mode = CipherMode.ECB; aes.Padding = PaddingMode.None;
            using var encryptor = aes.CreateEncryptor();
            byte[] block = new byte[16];
            for (int offset = 0; offset < plain.Length; offset += 16)
            {
                encryptor.TransformBlock(counter, 0, 16, block, 0);
                for (int i = 0; i < Math.Min(16, plain.Length - offset); ++i) raw[HeaderLength + offset + i] = (byte)(plain[offset + i] ^ block[i]);
                for (int i = 15; i >= 0; --i) if (++counter[i] != 0) break;
            }
            using var mac = new HMACSHA256(authenticationKey);
            byte[] tag = mac.ComputeHash(raw, 0, raw.Length - MacLength);
            Buffer.BlockCopy(tag, 0, raw, raw.Length - MacLength, MacLength);
            Array.Clear(block, 0, block.Length);
            return raw;
        }
    }
}
