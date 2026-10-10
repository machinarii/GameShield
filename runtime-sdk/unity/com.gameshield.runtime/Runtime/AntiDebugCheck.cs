#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System.Runtime.InteropServices;
using System.Text;
#endif
using System.Diagnostics;
using UnityEngine;

namespace GameShield
{
    /// <summary>
    /// Baseline debugger-presence checks. These are the same well-documented
    /// techniques any anti-tamper tool uses -- they slow down casual and
    /// off-the-shelf tooling, they do not stop a motivated reverse engineer who
    /// patches around them. Windows x64 only, per v1 scope.
    ///
    /// Deliberately uses THREE independent signals (API check, timing, window
    /// scan) rather than one: a reverse engineer who finds and patches the
    /// IsDebuggerPresent call (the obvious one to look for) still trips the
    /// window scan unless they also close/hide their tool, which is a second,
    /// separate step. See research/red-team-checklist.md for how to verify this
    /// actually holds up rather than taking the claim on faith.
    /// </summary>
    public static class AntiDebugCheck
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [DllImport("kernel32.dll")]
        private static extern bool IsDebuggerPresent();

        [DllImport("kernel32.dll")]
        private static extern bool CheckRemoteDebuggerPresent(System.IntPtr hProcess, ref bool isDebuggerPresent);

        [DllImport("user32.dll")]
        private static extern System.IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern System.IntPtr FindWindowEx(System.IntPtr parent, System.IntPtr childAfter, string className, string windowTitle);

        // Window class/title substrings for common static/dynamic analysis tools.
        // Easy to evade by renaming the window (so treat this as one signal among
        // several, not a strong guarantee) -- but it costs the attacker an extra
        // step, which is the point of a layered approach.
        private static readonly string[] KnownToolWindowTitles =
        {
            "x64dbg", "x32dbg", "OLLYDBG", "IDA:", "IDA -", "Cheat Engine",
            "Process Hacker", "ScyllaHide"
        };
#endif

        /// <summary>Returns true if a debugger or common RE tool is detected by any check below.</summary>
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

            if (KnownToolWindowDetected(out string toolName))
            {
                reason = $"known-tool-window:{toolName}";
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

#if UNITY_STANDALONE_WIN
        private static bool KnownToolWindowDetected(out string toolName)
        {
            toolName = null;
            foreach (var title in KnownToolWindowTitles)
            {
                if (FindWindow(null, title) != System.IntPtr.Zero)
                {
                    toolName = title;
                    return true;
                }
            }
            return false;
        }
#endif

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
            System.GC.KeepAlive(sum);
            // Tune this threshold against your own target hardware before relying on it.
            return sw.ElapsedMilliseconds > 50;
        }
    }
}
