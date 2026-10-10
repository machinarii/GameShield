/*
 * A minimal Windows PE binary exercising the exact same Win32 calls as
 * AntiDebugCheck.cs (Unity) and GameShieldModule.cpp (Unreal):
 * IsDebuggerPresent, CheckRemoteDebuggerPresent, and a FindWindow scan.
 *
 * Built with mingw-w64, run under Wine. This is a real Windows API surface
 * (Wine implements these calls against its own PE loader / process model),
 * not a software mock -- it validates that the detection calls actually do
 * what the plugins assume, on an environment that isn't bare native Windows
 * either. Treat a positive result here as "the mechanism works under this
 * loader"; the manual red-team checklist on real Windows is still the
 * authority for real-world crack-time numbers.
 *
 * Results are written to antidebug_result.txt (next to the exe) rather than
 * stdout: when launched under winedbg, the child's console output does not
 * reliably reach the parent terminal, but the file always does.
 *
 * Usage: antidebug_probe.exe [window-title-to-create]
 *   With no argument: runs the checks once and exits (baseline test).
 *   With an argument: creates a window with that title first, so the
 *     FindWindow scan has something to find (proves the scan mechanism
 *     itself works, standing in for a real tool's window in this sandbox).
 */
#include <windows.h>
#include <stdio.h>

static FILE *g_log;

static int known_tool_window_present(const char *extra_title) {
    const char *titles[] = {
        "x64dbg", "x32dbg", "OLLYDBG", "IDA:", "IDA -",
        "Cheat Engine", "Process Hacker", "ScyllaHide"
    };
    for (int i = 0; i < 8; i++) {
        if (FindWindowA(NULL, titles[i]) != NULL) {
            fprintf(g_log, "WINDOW_SCAN: FOUND %s\n", titles[i]);
            return 1;
        }
    }
    if (extra_title && FindWindowA(NULL, extra_title) != NULL) {
        fprintf(g_log, "WINDOW_SCAN: FOUND test-window \"%s\"\n", extra_title);
        return 1;
    }
    fprintf(g_log, "WINDOW_SCAN: none found\n");
    return 0;
}

int main(int argc, char **argv) {
    g_log = fopen("antidebug_result.txt", "w");
    if (!g_log) g_log = stdout;

    fprintf(g_log, "GameShield antidebug_probe starting (pid behavior under current loader)\n");

    BOOL native = IsDebuggerPresent();
    fprintf(g_log, "IsDebuggerPresent: %s\n", native ? "TRUE" : "FALSE");

    BOOL remote = FALSE;
    CheckRemoteDebuggerPresent(GetCurrentProcess(), &remote);
    fprintf(g_log, "CheckRemoteDebuggerPresent: %s\n", remote ? "TRUE" : "FALSE");

    if (argc > 1) {
        /* Create a trivial hidden window with the given title so the scan
         * below has a real target, standing in for a tool's window. */
        WNDCLASSA wc = {0};
        wc.lpfnWndProc = DefWindowProcA;
        wc.hInstance = GetModuleHandleA(NULL);
        wc.lpszClassName = "GameShieldProbeTestClass";
        RegisterClassA(&wc);
        CreateWindowExA(0, "GameShieldProbeTestClass", argv[1],
                         0, 0, 0, 0, 0, NULL, NULL, wc.hInstance, NULL);
    }

    int window_hit = known_tool_window_present(argc > 1 ? argv[1] : NULL);

    int suspicious = native || remote || window_hit;
    fprintf(g_log, "OVERALL: %s\n", suspicious ? "SUSPICIOUS" : "clean");
    fflush(g_log);
    fclose(g_log);
    return suspicious ? 1 : 0;
}
