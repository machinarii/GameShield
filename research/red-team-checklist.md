# Red-team & false-positive testing protocol

This is the actual test described by PRD requirements N1 (performance),
N3 (false positives), and the "5-10x time-to-first-crack" success metric.
Run it against every build before calling anything "beta-ready" (see
MILESTONES.md M1/M4 exit criteria). Nothing here is theoretical -- each row
is something to actually attempt by hand (or script) and record a result for.

## 1. Time-to-crack (does it raise the cost?)

Attempt each bypass below against a protected build, starting a stopwatch at
the first attempt and stopping it when the check no longer fires. Record the
time. Re-run after every change to the checks (regression tracking).

| Attack | Tool | Target check | Expected result today (unobfuscated runtime-SDK only) |
| --- | --- | --- | --- |
| Attach debugger, step over the check | x64dbg | `IsDebuggerPresent` call | Patched in minutes -- single known API, one call site |
| Attach, then hide tool window title | x64dbg + rename window / ScyllaHide | Window-scan signal | Costs a second, separate step once the first is patched -- confirm it actually does |
| Dump process memory while running | Process Hacker / x64dbg memory dump | Integrity check (session-fallback mode) | Trivial if no manifest loaded -- baseline was recorded from the already-patched binary |
| Dump process memory with a manifest loaded | same | Integrity check (manifest mode) | Should fail the dump's hash against the pre-recorded good hash -- verify this actually fires |
| Edit a save file byte, reload | hex editor | `SecureSave` / `SecureSaveLibrary` | Must fail verification -- covered by unit/automation tests, re-confirm manually once per release |
| Extract AssetBundle / pak with a ripping tool | AssetStudio / AssetRipper / UModel | Encrypted bundle loader / pak encryption | Plaintext extraction succeeds **today** -- the build-time encryption step doesn't exist yet (CLI packer, M1/M3). Don't claim this is protected until it does. |
| Static disassembly of the check functions themselves | IDA Free / Ghidra | All checks | Fully readable -- no obfuscation applied yet. This IS the gap that M1 (build-time obfuscation CLI) exists to close. |

**Baseline to compare against:** time-to-crack on a completely unprotected
build of the same game (no GameShield at all). The PRD's 5-10x target is
*relative to that baseline*, not an absolute number -- record both.

## 2. False positives (does it wrongly flag real players?)

Run a build with all checks enabled under each of these and confirm no
tamper signal fires. Any failure here is a shipped bug, not a successful
protection -- N3's <0.1% budget is tight.

- [ ] Streaming/capture overlay running (OBS, Discord overlay, GeForce Experience)
- [ ] Antivirus real-time scanning active (Windows Defender, at minimum)
- [ ] Running inside a VM (Parallels, VMware) -- common for reviewers/QA
- [ ] Running under Steam's own overlay
- [ ] Accessibility software attached (screen reader, input remapper)
- [ ] Low-end hardware for the timing check (confirm the threshold in
      `AntiDebugCheck.TimingCheckSuspicious` doesn't trip on a slow machine --
      this is explicitly called out as untuned in the code comment)
- [ ] Cold boot / first launch after a Windows Update (slower I/O can affect timing)

## 3. Performance regression (PRD N1: <2% FPS impact)

1. Pick 2-3 representative benchmark scenes (a busy one, a typical one).
2. Run each scene unprotected, record average + 1st-percentile-low FPS over a
   fixed run (e.g. 60 seconds, same hardware, same settings).
3. Run the same scenes with GameShield enabled, same conditions.
4. `(unprotected_fps - protected_fps) / unprotected_fps` must be under 2%.
5. If it's not: the integrity-check interval or protected-assembly/module
   list is probably too aggressive -- narrow the allow-list before anything
   else (per CLAUDE.md's working agreement against blanket protection).

## 4. What this checklist does NOT cover yet

- Build-time obfuscation / virtualization effectiveness -- there's nothing to
  red-team here until the CLI packer (M1/M3) exists.
- Server-side economy validation -- out of v1 scope (PRD non-goals).
- Memory-dump attacks against the encrypted-asset pipeline once it exists --
  add a row here once the CLI packer ships (decrypted assets still exist in
  memory while rendering; this checklist should test for that gap too, not
  just claim the encryption "solves" asset protection).

## Recording results

Keep a dated row per test run, not just the latest result -- time-to-crack
numbers are the whole point of measuring improvement over successive builds.
A spreadsheet or the Sheets artifact type works fine for this; this file is
the protocol, not the data.
