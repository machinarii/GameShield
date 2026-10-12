using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameShield
{
    public enum TamperPolicy { LogOnly, SoftDegrade, Terminate }

    [CreateAssetMenu(fileName = "GameShieldConfig", menuName = "GameShield/Config", order = 0)]
    public class GameShieldConfig : ScriptableObject
    {
        [Header("Checks")]
        public bool enableAntiDebug = true;
        public bool enableIntegrityCheck = true;
        public bool runInEditor = false;
        [Tooltip("Diagnostic hints only; these never degrade gameplay or terminate the game.")]
        public bool enableTimingHint = false;
        public bool enableWindowHint = false;
        [Header("Response")]
        public TamperPolicy policy = TamperPolicy.SoftDegrade;
        public float checkIntervalMinSeconds = 20f;
        public float checkIntervalMaxSeconds = 45f;
        [Header("Integrity check")]
        [Tooltip("Paths relative to the packaged build root, using forward slashes.")]
        public List<string> protectedAssemblyNames = new List<string>();
        public string manifestRelativePath = "gameshield-manifest.json";
        [Tooltip("Trusted RSA public parameters. Never put the private signing key in the game.")]
        public string manifestModulusBase64 = "";
        public string manifestExponentBase64 = "AQAB";
        [Tooltip("First-seen baselines are diagnostic only. Disabled by default.")]
        public bool allowDiagnosticSessionBaseline = false;
        [Header("Telemetry (reserved; no transport is implemented)")]
        public bool enableTelemetry = false;
        public string telemetryEndpointUrl = "";
        [NonSerialized] public Action<string> onTamperDetected;

        public bool ValidateIntervals()
        {
            return !float.IsNaN(checkIntervalMinSeconds) && !float.IsInfinity(checkIntervalMinSeconds) &&
                !float.IsNaN(checkIntervalMaxSeconds) && !float.IsInfinity(checkIntervalMaxSeconds) &&
                checkIntervalMinSeconds >= 5f && checkIntervalMaxSeconds >= checkIntervalMinSeconds;
        }
    }
}
