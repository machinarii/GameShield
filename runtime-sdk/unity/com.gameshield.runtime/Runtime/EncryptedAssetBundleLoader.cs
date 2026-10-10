using System;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// Loads AssetBundles (or Addressables content, which uses bundles under the
    /// hood) that were encrypted at build time, so tools like AssetStudio/
    /// AssetRipper/UABE see ciphertext on disk instead of plain meshes, UVs and
    /// textures. Unity's own AssetBundle.LoadFromFile has no built-in encryption
    /// hook, so this decrypts into memory first and loads from that buffer.
    ///
    /// This plugin does NOT encrypt bundles for you -- that has to happen at
    /// build time (planned as a game-shield CLI packer step, not yet built; see
    /// MILESTONES.md M1/M3). This loader is the matching runtime half. Until the
    /// CLI step exists, bundles on disk are plaintext and this class is a no-op
    /// passthrough -- don't assume asset protection is active without checking.
    ///
    /// Caveat that doesn't go away even once wired up: whatever key decrypts the
    /// bundle has to exist in the running process, so a memory-dump attack on a
    /// live game (not a static file scan) can still recover decrypted assets.
    /// This raises the bar against static ripping tools; it does not defeat
    /// someone dumping GPU/CPU memory from a running instance.
    /// </summary>
    public static class EncryptedAssetBundleLoader
    {
        /// <summary>
        /// Decrypts an AES-CTR encrypted bundle file into memory and loads it.
        /// Key/IV must come from your own per-build secret (see the same note in
        /// SecureSave.cs) -- never a literal here.
        /// </summary>
        public static AssetBundle LoadEncrypted(string encryptedBundlePath, byte[] key, byte[] iv)
        {
            byte[] cipherBytes = File.ReadAllBytes(encryptedBundlePath);
            byte[] plainBytes = DecryptAesCtr(cipherBytes, key, iv);
            return AssetBundle.LoadFromMemory(plainBytes);
        }

        /// <summary>
        /// Plain passthrough for bundles you haven't encrypted yet (or deliberately
        /// leave unprotected, e.g. non-sensitive UI assets). Named explicitly so a
        /// code review can see which load path a given bundle takes.
        /// </summary>
        public static AssetBundle LoadUnencrypted(string bundlePath)
        {
            return AssetBundle.LoadFromFile(bundlePath);
        }

        private static byte[] DecryptAesCtr(byte[] cipherBytes, byte[] key, byte[] iv)
        {
            // AES-CTR via .NET's AES in ECB mode over a manually incremented
            // counter block, since System.Security.Cryptography has no native
            // CTR mode. CTR lets us decrypt without needing the full ciphertext
            // length to be block-aligned, which suits streaming bundle data.
            using var aes = Aes.Create();
            aes.Key = key;
            aes.Mode = CipherMode.ECB;
            aes.Padding = PaddingMode.None;
            using var encryptor = aes.CreateEncryptor();

            byte[] output = new byte[cipherBytes.Length];
            byte[] counterBlock = (byte[])iv.Clone();
            byte[] keystreamBlock = new byte[16];

            for (int offset = 0; offset < cipherBytes.Length; offset += 16)
            {
                encryptor.TransformBlock(counterBlock, 0, 16, keystreamBlock, 0);

                int chunkLen = Math.Min(16, cipherBytes.Length - offset);
                for (int i = 0; i < chunkLen; i++)
                {
                    output[offset + i] = (byte)(cipherBytes[offset + i] ^ keystreamBlock[i]);
                }

                IncrementCounter(counterBlock);
            }

            return output;
        }

        private static void IncrementCounter(byte[] counterBlock)
        {
            for (int i = counterBlock.Length - 1; i >= 0; i--)
            {
                if (++counterBlock[i] != 0) break;
            }
        }
    }
}
