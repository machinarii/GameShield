using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// Hashes the on-disk bytes of configured assemblies and compares against a
    /// baseline. In a build produced by the game-shield CLI packer, that baseline
    /// ships as a signed manifest written at build time (expected, tamper-evident).
    /// Without the CLI step -- e.g. while wiring this plugin up for the first time --
    /// it falls back to "record on first run this session", which only catches a
    /// patch applied *after* the game has already started and is NOT a substitute
    /// for the build-time manifest. Don't ship on the fallback alone.
    /// </summary>
    public static class IntegrityCheck
    {
        private static readonly System.Collections.Generic.Dictionary<string, string> _baseline
            = new System.Collections.Generic.Dictionary<string, string>();

        public static bool IsSuspicious(GameShieldConfig config, out string reason)
        {
            reason = null;

            foreach (var assemblyFileName in config.protectedAssemblyNames)
            {
                string path = ResolveAssemblyPath(assemblyFileName);
                if (path == null || !File.Exists(path)) continue;

                string hash = HashFile(path);

                if (!_baseline.TryGetValue(assemblyFileName, out string expected))
                {
                    // TODO: replace this with reading the CLI-written signed manifest
                    // instead of trusting the first hash seen this session.
                    _baseline[assemblyFileName] = hash;
                    continue;
                }

                if (!string.Equals(hash, expected, StringComparison.Ordinal))
                {
                    reason = $"integrity-mismatch:{assemblyFileName}";
                    return true;
                }
            }

            return false;
        }

        private static string HashFile(string path)
        {
            using var sha256 = SHA256.Create();
            using var stream = File.OpenRead(path);
            byte[] hash = sha256.ComputeHash(stream);
            return Convert.ToBase64String(hash);
        }

        private static string ResolveAssemblyPath(string fileName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    if (!string.IsNullOrEmpty(asm.Location) &&
                        string.Equals(Path.GetFileName(asm.Location), fileName, StringComparison.OrdinalIgnoreCase))
                    {
                        return asm.Location;
                    }
                }
                catch (NotSupportedException)
                {
                    // Dynamic assemblies have no Location; skip.
                }
            }
            return null;
        }
    }
}
