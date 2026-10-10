using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// Hashes the on-disk bytes of configured assemblies and compares against a
    /// baseline. Two modes:
    ///
    ///  - Manifest mode (preferred): a JSON file of {"fileName": "base64sha256"}
    ///    written at build time (by the game-shield CLI packer once it exists --
    ///    see MILESTONES.md M1/M3) and loaded via LoadBaselineFromManifest. A
    ///    build tampered with before first run is caught immediately.
    ///  - Session fallback (used only if no manifest is loaded): records the
    ///    first hash seen and compares later ones against it. This only catches
    ///    tampering that happens *after* the game has already started -- it is
    ///    weaker than manifest mode, and we log that loudly on every check cycle
    ///    (not once) so it can't be silently relied on by accident.
    /// </summary>
    public static class IntegrityCheck
    {
        private static readonly Dictionary<string, string> _baseline = new Dictionary<string, string>();
        private static bool _manifestLoaded;

        /// <summary>
        /// Call once at startup, before the first RunChecksOnce, with the path to
        /// a manifest written by the build pipeline. Returns false (and stays in
        /// session-fallback mode) if the file is missing or malformed.
        /// </summary>
        public static bool LoadBaselineFromManifest(string manifestPath)
        {
            _manifestLoaded = false;
            if (!File.Exists(manifestPath)) return false;

            try
            {
                string json = File.ReadAllText(manifestPath);
                var entries = JsonUtility.FromJson<ManifestWrapper>(json);
                if (entries?.files == null || entries.files.Length == 0) return false;

                _baseline.Clear();
                foreach (var entry in entries.files)
                {
                    _baseline[entry.fileName] = entry.sha256Base64;
                }
                _manifestLoaded = true;
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[GameShield] failed to parse integrity manifest at {manifestPath}: {e.Message}");
                return false;
            }
        }

        public static bool IsSuspicious(GameShieldConfig config, out string reason)
        {
            reason = null;

            if (!_manifestLoaded)
            {
                Debug.LogWarning("[GameShield] IntegrityCheck has no build-time manifest loaded -- " +
                    "running in session-fallback mode, which only catches tampering that happens " +
                    "AFTER this process started. Call IntegrityCheck.LoadBaselineFromManifest at " +
                    "startup once your build pipeline writes one.");
            }

            foreach (var assemblyFileName in config.protectedAssemblyNames)
            {
                string path = ResolveAssemblyPath(assemblyFileName);
                if (path == null || !File.Exists(path)) continue;

                string hash = HashFile(path);

                if (!_baseline.TryGetValue(assemblyFileName, out string expected))
                {
                    if (_manifestLoaded)
                    {
                        // The manifest didn't mention this file -- that's a config
                        // error (it's in protectedAssemblyNames but not the
                        // manifest), not a tamper signal. Flag it distinctly.
                        reason = $"integrity-manifest-missing-entry:{assemblyFileName}";
                        return true;
                    }
                    // Session fallback: record and move on.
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

        [Serializable]
        private class ManifestEntry
        {
            public string fileName;
            public string sha256Base64;
        }

        [Serializable]
        private class ManifestWrapper
        {
            public ManifestEntry[] files;
        }
    }
}
