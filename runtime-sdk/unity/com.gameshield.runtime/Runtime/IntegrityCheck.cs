using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace GameShield
{
    /// <summary>Checks explicit build-relative disk artifacts against an RSA-signed SHA-256 manifest.</summary>
    public static class IntegrityCheck
    {
        private static readonly object Gate = new object();
        private static Dictionary<string, string> _baseline = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private static bool _manifestLoaded;
        private static CheckResult _initialization = new CheckResult(CheckStatus.Misconfigured, "integrity-not-initialized");
        public static CheckResult Initialization { get { lock (Gate) return _initialization; } }

        public static void Reset()
        {
            lock (Gate)
            {
                _baseline.Clear(); _manifestLoaded = false;
                _initialization = new CheckResult(CheckStatus.Misconfigured, "integrity-not-initialized");
            }
        }

        [Obsolete("Unsigned manifests are rejected. Supply signature and trusted RSA public parameters.")]
        public static bool LoadBaselineFromManifest(string manifestPath) { Reset(); return false; }

        public static bool LoadBaselineFromManifest(string manifestPath, string signaturePath,
            string modulusBase64, string exponentBase64)
        {
            lock (Gate)
            {
                _baseline.Clear(); _manifestLoaded = false;
                _initialization = new CheckResult(CheckStatus.Misconfigured, "integrity-manifest-invalid");
                try
                {
                    byte[] json = RuntimeFiles.ReadBounded(manifestPath, 1024 * 1024);
                    byte[] signature = RuntimeFiles.ReadBounded(signaturePath, 1024);
                    byte[] modulus = Convert.FromBase64String(modulusBase64);
                    byte[] exponent = Convert.FromBase64String(exponentBase64);
                    if (modulus.Length < 256 || modulus.Length > 512 || exponent.Length == 0 || exponent.Length > 4) return false;
                    using var rsa = RSA.Create();
                    rsa.ImportParameters(new RSAParameters { Modulus = modulus, Exponent = exponent });
                    if (!rsa.VerifyData(json, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return false;
                    var manifest = JsonUtility.FromJson<ManifestWrapper>(new UTF8Encoding(false, true).GetString(json));
                    if (manifest == null || manifest.version != 1 || manifest.files == null || manifest.files.Length == 0) return false;
                    var candidate = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in manifest.files)
                    {
                        if (entry == null || entry.fileName == null || entry.sha256Base64 == null) return false;
                        RuntimeFiles.Resolve(Path.GetTempPath(), entry.fileName);
                        if (Convert.FromBase64String(entry.sha256Base64).Length != 32 || candidate.ContainsKey(entry.fileName)) return false;
                        candidate.Add(entry.fileName, entry.sha256Base64);
                    }
                    _baseline = candidate; _manifestLoaded = true; _initialization = CheckResult.Clean;
                    return true;
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException || e is ArgumentException ||
                                          e is FormatException || e is CryptographicException)
                { return false; }
            }
        }

        /// <summary>Thread-safe; no Unity API is used during hashing. Disk checks do not detect memory patches.</summary>
        public static CheckResult Evaluate(string root, string[] relativePaths, bool diagnosticSessionBaseline = false)
        {
            lock (Gate)
            {
                if (relativePaths == null || relativePaths.Length == 0)
                    return new CheckResult(CheckStatus.Misconfigured, "integrity-empty-allow-list");
                if (!_manifestLoaded && !diagnosticSessionBaseline) return _initialization;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string name in relativePaths)
                {
                    try
                    {
                        string path = RuntimeFiles.Resolve(root, name);
                        if (!seen.Add(name)) return new CheckResult(CheckStatus.Misconfigured, "integrity-duplicate-path");
                        if (_manifestLoaded && !_baseline.ContainsKey(name))
                            return new CheckResult(CheckStatus.Misconfigured, "integrity-manifest-missing-entry:" + name);
                        if (!File.Exists(path)) return new CheckResult(CheckStatus.Missing, "integrity-file-missing:" + name);
                        using var sha = SHA256.Create();
                        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                        string hash = Convert.ToBase64String(sha.ComputeHash(stream));
                        if (!_baseline.TryGetValue(name, out string expected)) _baseline.Add(name, hash);
                        else if (!string.Equals(hash, expected, StringComparison.Ordinal))
                            return new CheckResult(_manifestLoaded ? CheckStatus.TamperDetected : CheckStatus.Diagnostic, "integrity-mismatch:" + name);
                    }
                    catch (ArgumentException) { return new CheckResult(CheckStatus.Misconfigured, "integrity-invalid-path:" + name); }
                    catch (IOException) { return new CheckResult(CheckStatus.Unreadable, "integrity-file-unreadable:" + name); }
                    catch (UnauthorizedAccessException) { return new CheckResult(CheckStatus.Unreadable, "integrity-file-unreadable:" + name); }
                }
                return _manifestLoaded ? CheckResult.Clean : new CheckResult(CheckStatus.Diagnostic, "integrity-session-baseline-only");
            }
        }

        internal static string GetBuildRoot() => RuntimeFiles.BuildRoot(Application.dataPath, Application.platform == RuntimePlatform.OSXPlayer);

        public static bool IsSuspicious(GameShieldConfig config, out string reason)
        {
            var result = Evaluate(GetBuildRoot(), config.protectedAssemblyNames?.ToArray(), config.allowDiagnosticSessionBaseline);
            reason = result.Reason;
            return result.CanRespond;
        }

        [Serializable] private class ManifestEntry { public string fileName; public string sha256Base64; }
        [Serializable] private class ManifestWrapper { public int version; public ManifestEntry[] files; }
    }
}
