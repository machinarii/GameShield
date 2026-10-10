#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
#endif
using System.Diagnostics;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// Baseline debugger-presence checks. These are the same well-documented
    /// techniques any anti-tamper tool uses (IsDebuggerPresent, a managed-debugger
    /// check, a timing check) -- they slow down casual and off-the-shelf tooling,
    /// they do not stop a motivated reverse engineer who patches around them.
    /// Windows x64 only, per v1 scope.
    /// </summary>
    public static class AntiDebugCheck
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")]
        private static extern bool IsDebuggerPresent();

        [DllImport("kernel32.dll")]
        private static extern bool CheckRemoteDebuggerPresent(System.IntPtr hProcess, ref bool isDebuggerPresent);
#endif

        /// <summary>Returns true if a debugger is detected by any check below.</summary>
        public static bool IsSuspicious(out string reason)
        {
            reason = null;

#if UNITY_STANDALONE_WIN
            if (IsDebuggerPresent())
            {
                reason = "native-debugger-present";
                return true;
            }

            bool remoteDebugger = false;
            CheckRemoteDebuggerPresent(System.Diagnostics.Process.GetCurrentProcess().Handle, ref remoteDebugger);
            if (remoteDebugger)
            {
                reason = "remote-debugger-present";
                return true;
            }
#endif

            if (System.Diagnostics.Debugger.IsAttached)
            {
                reason = "managed-debugger-attached";
                return true;
            }

            if (TimingCheckSuspicious())
            {
                reason = "timing-anomaly";
                return true;
            }

            return false;
        }

        /// <summary>
        /// A single-stepped or breakpointed process takes orders of magnitude
        /// longer to run a short, tight loop than real execution does. This is a
        /// soft signal -- a slow machine or a GC pause can also trip it -- so it
        /// is one input among several, not used alone to drive Terminate.
        /// </summary>
        private static bool TimingCheckSuspicious()
        {
            var sw = Stopwatch.StartNew();
            long sum = 0;
            for (int i = 0; i < 2_000_000; i++) sum += i;
            sw.Stop();
            GC.KeepAlive(sum);
            // Tune this threshold against your own target hardware before relying on it.
            return sw.ElapsedMilliseconds > 50;
        }

        private static class GC
        {
            public static void KeepAlive(object o) { System.GC.KeepAlive(o); }
        }
    }
}
