using System.Collections;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// Entry point. Auto-starts before the first scene loads -- no prefab or
    /// GameObject placement required. Drop the package in, assign a
    /// GameShieldConfig asset via GameShieldManager.ActiveConfig (or load one
    /// from Resources named "GameShieldConfig"), and the checks run themselves.
    /// </summary>
    public static class GameShieldManager
    {
        public static GameShieldConfig ActiveConfig;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Init()
        {
            if (ActiveConfig == null)
            {
                ActiveConfig = Resources.Load<GameShieldConfig>("GameShieldConfig");
            }

            if (ActiveConfig == null)
            {
                Debug.LogWarning("[GameShield] No GameShieldConfig assigned or found at " +
                    "Resources/GameShieldConfig. Checks are disabled until one is provided.");
                return;
            }

            var go = new GameObject("GameShield.Runtime");
            Object.DontDestroyOnLoad(go);
            var runner = go.AddComponent<GameShieldRunner>();
            runner.Begin(ActiveConfig);
        }
    }

    internal class GameShieldRunner : MonoBehaviour
    {
        private GameShieldConfig _config;

        public void Begin(GameShieldConfig config)
        {
            _config = config;
            StartCoroutine(CheckLoop());
        }

        private IEnumerator CheckLoop()
        {
            while (true)
            {
                float wait = Random.Range(_config.checkIntervalMinSeconds, _config.checkIntervalMaxSeconds);
                yield return new WaitForSeconds(wait);
                RunChecksOnce();
            }
        }

        private void RunChecksOnce()
        {
            if (_config.enableAntiDebug && AntiDebugCheck.IsSuspicious(out string debugReason))
            {
                HandleTamper(debugReason);
                return;
            }

            if (_config.enableIntegrityCheck && IntegrityCheck.IsSuspicious(_config, out string integrityReason))
            {
                HandleTamper(integrityReason);
            }
        }

        private void HandleTamper(string reason)
        {
            switch (_config.policy)
            {
                case TamperPolicy.LogOnly:
                    Debug.LogWarning($"[GameShield] tamper signal: {reason}");
                    break;

                case TamperPolicy.SoftDegrade:
                    Debug.LogWarning($"[GameShield] tamper signal: {reason} (soft-degrade)");
                    _config.onTamperDetected?.Invoke(reason);
                    break;

                case TamperPolicy.Terminate:
                    Debug.LogError($"[GameShield] tamper signal: {reason} (terminating)");
                    _config.onTamperDetected?.Invoke(reason);
                    Application.Quit();
                    break;
            }

            if (_config.enableTelemetry && !string.IsNullOrEmpty(_config.telemetryEndpointUrl))
            {
                SendTamperTelemetry(reason);
            }
        }

        private void SendTamperTelemetry(string reason)
        {
            // Intentionally minimal: reason string + timestamp only, no player-
            // identifying data. Wire up your own HTTP client / UnityWebRequest
            // here; left unimplemented in this reference plugin.
            Debug.Log($"[GameShield] telemetry (not sent -- implement transport): {reason}");
        }
    }
}
