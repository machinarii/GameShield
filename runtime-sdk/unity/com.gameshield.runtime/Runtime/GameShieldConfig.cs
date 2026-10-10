using System;
using System.Collections.Generic;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// What happens when a tamper signal (debugger attach, integrity mismatch) fires.
    /// Default is SoftDegrade: a false positive here costs a player a degraded
    /// experience, never a hard lockout. Pick Terminate only if you have measured
    /// your false-positive rate (PRD requirement N3: under 0.1%) and accept the risk.
    /// </summary>
    public enum TamperPolicy
    {
        LogOnly,
        SoftDegrade,
        Terminate
    }

    [CreateAssetMenu(fileName = "GameShieldConfig", menuName = "GameShield/Config", order = 0)]
    public class GameShieldConfig : ScriptableObject
    {
        [Header("Checks")]
        public bool enableAntiDebug = true;
        public bool enableIntegrityCheck = true;

        [Header("Response")]
        public TamperPolicy policy = TamperPolicy.SoftDegrade;

        [Tooltip("Checks run on a randomized interval in this range, not a fixed tick, " +
                 "so the schedule itself isn't a predictable hook point.")]
        public float checkIntervalMinSeconds = 20f;
        public float checkIntervalMaxSeconds = 45f;

        [Header("Integrity check")]
        [Tooltip("Managed assemblies to hash-check at runtime, by file name " +
                 "(e.g. \"Assembly-CSharp.dll\"). Keep this list short: it is the " +
                 "allow-list of what gets checked, not a blanket scan.")]
        public List<string> protectedAssemblyNames = new List<string>();

        [Header("Telemetry (opt-in, off by default)")]
        [Tooltip("If enabled, a tamper signal (reason string + timestamp only, no " +
                 "player-identifying data) is sent to telemetryEndpointUrl. Leave off " +
                 "unless you disclose this in your privacy policy (PRD requirement F8).")]
        public bool enableTelemetry = false;
        public string telemetryEndpointUrl = "";

        [NonSerialized]
        public Action<string> onTamperDetected;
    }
}
