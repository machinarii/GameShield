using System;
using System.Diagnostics;
#if (UNITY_STANDALONE_WIN || UNITY_STANDALONE_OSX) && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace GameShield
{
    /// <summary>Debugger attachment is actionable; timing and exact tool titles are optional diagnostic hints.</summary>
    public static class AntiDebugCheck
    {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("kernel32.dll")] private static extern bool IsDebuggerPresent();
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool CheckRemoteDebuggerPresent(IntPtr process, out bool attached);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)] private static extern IntPtr FindWindowW(string className, string title);
        private static readonly string[] ExactToolTitles = { "x64dbg", "x32dbg", "OLLYDBG", "Cheat Engine", "Process Hacker", "ScyllaHide" };
#endif
#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
        [DllImport("gameshield_native", EntryPoint = "gameshield_debugger_attached", ExactSpelling = true)]
        private static extern int MacDebuggerAttached();
#endif
        public static CheckResult Evaluate(bool enableTimingHint = false, bool enableWindowHint = false)
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (IntPtr.Size != 8) return new CheckResult(CheckStatus.Unsupported, "anti-debug-windows-x64-only");
            if (IsDebuggerPresent()) return new CheckResult(CheckStatus.TamperDetected, "native-debugger-present");
            if (CheckRemoteDebuggerPresent(GetCurrentProcess(), out bool attached) && attached)
                return new CheckResult(CheckStatus.TamperDetected, "remote-debugger-present");
            if (Debugger.IsAttached) return new CheckResult(CheckStatus.TamperDetected, "managed-debugger-attached");
            if (enableWindowHint)
                foreach (string title in ExactToolTitles)
                    if (FindWindowW(null, title) != IntPtr.Zero)
                        return new CheckResult(CheckStatus.Diagnostic, "known-tool-window:" + title);
            if (enableTimingHint && TimingCheckSuspicious()) return new CheckResult(CheckStatus.Diagnostic, "timing-anomaly");
            return CheckResult.Clean;
#elif UNITY_STANDALONE_OSX && !UNITY_EDITOR
            try
            {
                int attached = MacDebuggerAttached();
                if (attached < 0) return new CheckResult(CheckStatus.Unreadable, "mac-debugger-query-failed");
                if (attached != 0 || Debugger.IsAttached) return new CheckResult(CheckStatus.TamperDetected, "mac-debugger-present");
                if (enableTimingHint && TimingCheckSuspicious()) return new CheckResult(CheckStatus.Diagnostic, "timing-anomaly");
                return CheckResult.Clean;
            }
            catch (DllNotFoundException) { return new CheckResult(CheckStatus.Misconfigured, "mac-native-plugin-missing"); }
            catch (EntryPointNotFoundException) { return new CheckResult(CheckStatus.Misconfigured, "mac-native-plugin-invalid"); }
            catch (BadImageFormatException) { return new CheckResult(CheckStatus.Unsupported, "mac-native-plugin-architecture"); }
#else
            return new CheckResult(CheckStatus.Unsupported, "anti-debug-packaged-windows-or-macos-only");
#endif
        }

        public static bool IsSuspicious(out string reason)
        {
            var result = Evaluate(); reason = result.Reason; return result.CanRespond;
        }

        private static bool TimingCheckSuspicious()
        {
            var watch = Stopwatch.StartNew();
            long sum = 0;
            for (int i = 0; i < 2_000_000; ++i) sum += i;
            watch.Stop(); GC.KeepAlive(sum);
            return watch.ElapsedMilliseconds > 50;
        }
    }
}
