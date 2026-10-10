# Testing & CI

Three kinds of testing, three different cadences:

| Kind | Where | Run when | Docs |
| --- | --- | --- | --- |
| Unit tests (crypto correctness) | `runtime-sdk/unity/.../Tests/`, `runtime-sdk/unreal/.../Private/Tests/` | Every commit (CI) | below |
| Red-team / false-positive protocol | manual + scripted, against a built game | Every milestone exit, every beta build | `research/red-team-checklist.md` |
| Performance benchmark | manual, against a built game | Every milestone exit, every beta build | `research/red-team-checklist.md` §3 |

## Unit tests

**Unity:** `com.gameshield.runtime/Tests/Runtime/SecureSaveTests.cs` runs under
the Unity Test Framework (Window > General > Test Runner). No engine
dependency in this test class, so it also runs via `dotnet test` if you pull
the file into a standalone NUnit project. Covers: round-trip verification,
single-byte tamper detection, wrong-key rejection, truncated-file handling,
missing-file handling, empty-payload edge case.

**Unreal:** `Source/GameShield/Private/Tests/SecureSaveLibraryTests.cpp`
(gated behind `WITH_DEV_AUTOMATION_TESTS`, so it only builds in Development/
Debug editor builds, not Shipping). Run via Window > Developer Tools >
Session Frontend > Automation, filter `GameShield`, or headlessly:

```
UnrealEditor-Cmd.exe <project>.uproject -ExecCmds="Automation RunTests GameShield; Quit" -unattended -nullrhi
```

Same three cases as the Unity tests, so a fix made in one engine's plugin
has a parallel test to update in the other.

## What's not automated yet

The red-team checklist (`research/red-team-checklist.md`) is manual for now
-- "attach a debugger and time how long it takes to patch" doesn't reduce to
a CI assertion. If a step there becomes scriptable (e.g. driving x64dbg via
its Python API to automate the IsDebuggerPresent-patch timing), it can move
into this folder as an actual script; until then, treat the checklist as the
process, not a backlog of untested features.

## Suggested CI wiring (not yet implemented)

- Unity: `Unity -batchmode -runTests -testPlatform PlayMode` on each PR,
  failing the build on any red result.
- Unreal: the `UnrealEditor-Cmd` automation command above, same trigger.
- Neither the red-team checklist nor the performance benchmark belongs in
  per-PR CI (both need a full packaged build and, for the benchmark, stable
  hardware) -- run those on a milestone/release cadence instead (see
  MILESTONES.md).
