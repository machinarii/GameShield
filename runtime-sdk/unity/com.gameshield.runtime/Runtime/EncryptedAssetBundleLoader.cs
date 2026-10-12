using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;

namespace GameShield
{
    /// <summary>GSB1 encrypt-then-MAC bundles. Authentication is checked before decryption or Unity parsing.</summary>
    public static class EncryptedAssetBundleLoader
    {
        public const int DefaultMaximumBundleBytes = 256 * 1024 * 1024;

        [Obsolete("Unauthenticated AES-CTR is unsupported. Use LoadAuthenticated with independent encryption and MAC keys.")]
        public static AssetBundle LoadEncrypted(string path, byte[] key, byte[] iv)
        { throw new NotSupportedException("Legacy bundles require migration to the authenticated GSB1 format."); }

        public static AssetBundle LoadAuthenticated(string path, byte[] encryptionKey, byte[] authenticationKey)
        {
            byte[] plain = ReadAuthenticatedBytes(path, encryptionKey, authenticationKey);
            try { return AssetBundle.LoadFromMemory(plain); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        /// <summary>Call from the Unity main thread; file reading/decryption runs in a worker.</summary>
        public static async Task<AssetBundle> LoadAuthenticatedAsync(string path, byte[] encryptionKey, byte[] authenticationKey)
        {
            byte[] plain = await Task.Run(() => ReadAuthenticatedBytes(path, encryptionKey, authenticationKey));
            try
            {
                var request = AssetBundle.LoadFromMemoryAsync(plain);
                while (!request.isDone) await Task.Yield();
                return request.assetBundle;
            }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        public static AssetBundle LoadUnencrypted(string path) => AssetBundle.LoadFromFile(path);

        public static byte[] ReadAuthenticatedBytes(string path, byte[] encryptionKey, byte[] authenticationKey,
            int maximumBundleBytes = DefaultMaximumBundleBytes) => AuthenticatedBundle.ReadFile(path, encryptionKey, authenticationKey, maximumBundleBytes);
    }
}
