# Simulated-binary test results

Two kinds of simulation, run in this container, logged here with real output
(not projected numbers). Re-run both after every change to the checks they
cover — this is a regression gate, not a one-time report.

## 1. Save/integrity crypto fuzzing (`fuzz_secure_save.py`)

Reimplements each engine's signing construction exactly (Unity:
HMAC-SHA256 matching `SecureSave.cs`; Unreal: manual RFC 2104 HMAC-SHA1
matching `SecureSaveLibrary.cpp`) and fuzzes each at escalating trial
counts with six mutation kinds (bit flip, byte flip, truncate, append
garbage, byte swap, zero a region).

**Result, 2026-10-09, seeds as in script, 100 → 1,000 → 10,000 trials per
engine, ~232,000 total mutation attempts across both engines:**

| Generation | Trials/engine | Mutations tested (both engines) | Round-trip failures | Wrong-key false accepts | Missed tampers | Catch rate |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 100 | 1,197 | 0 | 0 | 0 | 100% |
| 2 | 1,000 | 11,989 | 0 | 0 | 0 | 100% |
| 3 | 10,000 | 119,893 | 0 | 0 | 0 | 100% |

Zero missed tampers is the expected result for a correctly implemented
HMAC construction — it's a sanity check that the *implementation* matches
the *algorithm*, not evidence the algorithm itself is exotic or novel
(HMAC's tamper-detection property is a standard, proven cryptographic
guarantee, not something this project invented). What this run actually
rules out: an implementation bug (e.g. a comparison that isn't constant-time
circuit-equivalent, an off-by-one in the MAC-length check, byte-order
mismatch between sign/verify) that would make the construction look secure
but fail on real tampering. None found in ~232k attempts across 3
escalating generations.

**What this does NOT test:** key management (where the key comes from,
whether it's extractable from a running process), or anything about
anti-debug/obfuscation. See part 2 and `research/red-team-checklist.md`.

## 2. Anti-debug probe under Wine (`antidebug_probe.c`)

A minimal Windows PE binary built with mingw-w64, calling the exact same
Win32 APIs as `AntiDebugCheck.cs` (Unity) and `GameShieldModule.cpp`
(Unreal): `IsDebuggerPresent`, `CheckRemoteDebuggerPresent`, and a
`FindWindow` scan for known RE-tool window titles. Run under Wine (with
Xvfb providing a display, required for window creation/lookup to work at
all) in three cases.

**Result, 2026-10-09:**

| Case | IsDebuggerPresent | CheckRemoteDebuggerPresent | Window scan | Overall |
| --- | --- | --- | --- | --- |
| Baseline (no debugger, no decoy window) | FALSE | FALSE | none found | clean |
| Decoy window titled "Cheat Engine" present, no debugger | FALSE | FALSE | FOUND Cheat Engine | SUSPICIOUS |
| Launched under `winedbg` (real debugger attach) | **TRUE** | **TRUE** | none found | SUSPICIOUS |

This confirms, against a real Windows-API debugger-attach mechanism (not a
mock): the native debugger check fires correctly when a debugger is
actually attached from launch, and the window-scan signal fires
independently of it when a tool's window is present. That's the specific
claim the "second independent signal" design (added after the red-team
checklist flagged single-point-of-failure risk) rests on — it now has a
real test behind it, not just an assertion in a code comment.

**Caveats, read before treating this as conclusive:**

- Wine ≠ native Windows. Wine's PE loader and debugger subsystem
  (`winedbg`) implement these APIs faithfully enough for this test to be
  meaningful, but a real attacker on real Windows has tools (x64dbg, IDA)
  with anti-anti-debug plugins (ScyllaHide and similar) specifically built
  to defeat `IsDebuggerPresent`-style checks by patching the PEB flag these
  APIs read. This test did not attempt that — it confirms the check *works
  as designed*, not that the check *survives a determined attacker*, which
  is a different and harder question the manual red-team checklist still
  owns.
- This only tested *attach-from-launch*. A casual attacker commonly attaches
  *after* the game is already running past this check (if it only runs
  once at startup) — the real plugins run checks on a recurring randomized
  interval specifically to catch that case; this probe didn't test the
  recurring-interval behavior, only a single check call.
- No test here attempted the actual bypass (patching the binary to force
  `IsDebuggerPresent` to always return FALSE) — that's the next thing worth
  automating if this environment gets a disassembler, and it's already on
  the manual checklist's row 1.

## Honest summary

Both simulations did their job: the crypto fuzzing found zero implementation
bugs in ~232k adversarial mutation attempts, and the Wine probe gave a real,
non-mocked confirmation that the layered anti-debug design behaves as
intended against an actual debugger attach. Neither result, individually or
together, supports "bulletproof" — they support "these two specific
mechanisms do what they're supposed to do under test," which is a narrower
and more honest claim. The parts of the threat model this still hasn't
touched (build-time obfuscation, evasion of the checks themselves,
real-Windows crack-time measurement) stay on `research/red-team-checklist.md`
for testing on real hardware once available.
