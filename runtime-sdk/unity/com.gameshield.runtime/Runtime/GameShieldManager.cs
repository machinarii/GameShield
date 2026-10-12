using System;
using System.Collections;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace GameShield
{
    public static class GameShieldManager
    {
        public static GameShieldConfig ActiveConfig;
        public static CheckResult Status { get; internal set; } = new CheckResult(CheckStatus.Misconfigured, "runtime-not-started");
        private static GameShieldRunner _runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            ActiveConfig = null; _runner = null; IntegrityCheck.Reset();
            Status = new CheckResult(CheckStatus.Misconfigured, "runtime-not-started");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            if (_runner != null) return;
            if (ActiveConfig == null) ActiveConfig = Resources.Load<GameShieldConfig>("GameShieldConfig");
            if (ActiveConfig == null) { Debug.LogWarning("[GameShield] No Resources/GameShieldConfig asset; checks disabled."); return; }
            if (Application.isEditor && !ActiveConfig.runInEditor) return;
            var go = new GameObject("GameShield.Runtime");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _runner = go.AddComponent<GameShieldRunner>();
            _runner.Begin(ActiveConfig);
        }
    }

    internal class GameShieldRunner : MonoBehaviour
    {
        private GameShieldConfig _config;
        private string _root;
        private string _lastReported;

        public void Begin(GameShieldConfig config)
        {
            _config = config;
            _root = Path.GetDirectoryName(Application.dataPath);
            if (!config.ValidateIntervals())
            {
                Report(new CheckResult(CheckStatus.Misconfigured, "invalid-check-intervals")); return;
            }
            if (config.enableIntegrityCheck)
            {
                IntegrityCheck.Reset();
                try
                {
                    IntegrityCheck.LoadBaselineFromManifest(RuntimeFiles.Resolve(_root, config.manifestRelativePath),
                        RuntimeFiles.Resolve(_root, config.manifestRelativePath + ".sig"), config.manifestModulusBase64, config.manifestExponentBase64);
                }
                catch (ArgumentException) { Report(new CheckResult(CheckStatus.Misconfigured, "invalid-manifest-path")); return; }
            }
            StartCoroutine(CheckLoop());
        }

        private IEnumerator CheckLoop()
        {
            yield return null; // Give scene code a frame to bind response callbacks.
            while (true)
            {
                GameShieldManager.Status = CheckResult.Clean;
                if (!_config.ValidateIntervals()) { Report(new CheckResult(CheckStatus.Misconfigured, "invalid-check-intervals")); yield break; }
                // Check immediately, then wait in real time; pausing gameplay does not pause validation.
                if (_config.enableAntiDebug) Report(AntiDebugCheck.Evaluate(_config.enableTimingHint, _config.enableWindowHint));
                if (_config.enableIntegrityCheck)
                {
                    string[] paths = _config.protectedAssemblyNames?.ToArray();
                    bool diagnostic = _config.allowDiagnosticSessionBaseline;
                    Task<CheckResult> check = Task.Run(() => IntegrityCheck.Evaluate(_root, paths, diagnostic));
                    while (!check.IsCompleted) yield return null;
                    Report(check.IsFaulted ? new CheckResult(CheckStatus.Unreadable, "integrity-worker-failed") : check.Result);
                }
                yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(_config.checkIntervalMinSeconds, _config.checkIntervalMaxSeconds));
            }
        }

        private static int Priority(CheckStatus status)
        {
            switch (status)
            {
                case CheckStatus.TamperDetected: return 7;
                case CheckStatus.Misconfigured: return 6;
                case CheckStatus.Missing: return 5;
                case CheckStatus.Unreadable: return 4;
                case CheckStatus.Unsupported: return 3;
                case CheckStatus.Diagnostic: return 2;
                default: return 0;
            }
        }

        private void Report(CheckResult result)
        {
            if (Priority(result.Status) >= Priority(GameShieldManager.Status.Status)) GameShieldManager.Status = result;
            if (result.Status == CheckStatus.Clean) { _lastReported = null; return; }
            string reportId = result.Status + ":" + result.Reason;
            if (!result.CanRespond)
            {
                if (_lastReported != reportId) Debug.LogWarning("[GameShield] " + reportId);
                _lastReported = reportId; return;
            }
            Debug.LogWarning("[GameShield] " + reportId);
            if (_config.policy != TamperPolicy.LogOnly)
            {
                try { _config.onTamperDetected?.Invoke(result.Reason); }
                catch (Exception e) { Debug.LogError("[GameShield] Response callback failed: " + e.Message); }
            }
            if (_config.policy == TamperPolicy.Terminate) Application.Quit();
            if (_config.enableTelemetry) Debug.LogWarning("[GameShield] Telemetry transport is not configured; no event was sent.");
        }
    }
}
