# Project review — 2026-10-12

GameShield is an early Windows x64 anti-tamper toolkit for Unity and Unreal Engine 5. The repository contains runtime reference implementations, save-file tests, a Python model of the save algorithms, and a Windows API probe. The build-time packer, obfuscator, manifest generator, and CI pipeline are not implemented. The largest immediate improvements are correctness, trustworthy integrity baselines, safe save handling, and tests of the actual plugins.

This is a static review of the repository at commit `05cfa72`. Unity, Unreal Editor, and `dotnet` were not available on PATH; engine builds and tests were not run. The linked external PRD could not be retrieved, so scope was taken from README.md, CLAUDE.md, and MILESTONES.md. Runtime source files were not changed.

## Project map

| Component | Current behavior | Important boundary |
| --- | --- | --- |
| Unity manager | Starts a persistent coroutine when a config asset is available | No explicit readiness or initialization result |
| Unity integrity | Hashes loaded managed assemblies using SHA-256; accepts JSON baselines or records first-seen hashes | Manifest is not authenticated; does not implement native IL2CPP artifact checking |
| Unreal module | Schedules native debugger and window-title checks | Does not invoke the integrity subsystem or its gameplay delegate |
| Unreal integrity subsystem | Exposes a manually callable file check and delegate | All configured names resolve to the same executable; first observation is trusted |
| Save helpers | Unity uses HMAC-SHA256; Unreal uses manual HMAC-SHA1 | Authentication keys are supplied by game code; no format version or migration support |
| Unity bundle loader | Decrypts caller-supplied AES-CTR data, then loads a bundle from memory | No authentication tag or corresponding build-time encryptor |
| Research harness | Tests Python save algorithms and a separate C Windows API probe | Does not execute either engine plugin |

## Findings, in recommended repair order

### 1. High — Unreal detection and response are disconnected

Evidence: [GameShieldModule.cpp](../runtime-sdk/unreal/GameShield/Source/GameShield/Private/GameShieldModule.cpp), lines 43–84 and 87–105; [GameShieldSubsystem.cpp](../runtime-sdk/unreal/GameShield/Source/GameShield/Private/GameShieldSubsystem.cpp), lines 8–43.

The recurring module check only runs anti-debug detection. No source code calls `RunIntegrityCheck`. Binding `OnTamperDetected`, as the quick start instructs, does not receive anti-debug detections: the module's SoftDegrade branch only logs. Conversely, a manually invoked integrity mismatch broadcasts the delegate without applying the configured response policy.

Improvement: give the game-instance subsystem ownership of scheduled checks and route every detection through one response handler. Explicitly manage startup/shutdown and editor behavior. Verify periodic integrity execution, anti-debug delegate delivery, and consistent LogOnly/SoftDegrade/Terminate handling.

### 2. High — Unity manifest mode trusts attacker-editable hashes

Evidence: [IntegrityCheck.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/IntegrityCheck.cs), lines 33–50.

The loader accepts a JSON file without verifying a signature. Someone able to change a protected binary can also update its manifest hash. Removing or corrupting the manifest switches back to a weaker baseline mode. No manager code loads a manifest automatically. A failed reload can also retain old or partially populated baseline state.

Improvement: specify a signed manifest format, verify it with an embedded public key, and validate entries into a temporary dictionary before publishing state. Validate hash length, duplicates, paths, and coverage of the allow-list. Report absent/invalid manifests as an explicit protection status; reserve first-seen baselines for deliberately selected diagnostic mode. Building a manifest does not require an obfuscator, but implementation should respect the project's milestone gates.

### 3. High — Integrity checks can report clean without checking the configured files

Evidence: [IntegrityCheck.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/IntegrityCheck.cs), lines 71–76 and 111–128; [GameShieldSubsystem.cpp](../runtime-sdk/unreal/GameShield/Source/GameShield/Private/GameShieldSubsystem.cpp), lines 13–19.

Unity skips unresolved and missing assembly files. Unreal ignores `ModuleBaseName` when resolving a path and hashes the main executable repeatedly, assigning its hash to every configured module name. Missing/unreadable files are skipped. Empty allow-lists also result in a clean return. Unity's resolver covers managed assembly locations, so the stated IL2CPP support has no corresponding native artifact resolver.

Improvement: resolve explicit, normalized paths under the installed build directory and validate the allow-list at initialization. Distinguish Clean, Mismatch, Missing, Unreadable, Misconfigured, and Unsupported results, preserving conservative gameplay responses. Add separate Mono and IL2CPP artifact layouts. Unity's [IL2CPP documentation](https://docs.unity.com/en-us/engine/6000.6/manual/programming-environment/scripting-backends/il2cpp/il2cpp-introduction) explains that scripts are converted into C++ and compiled into native binaries; the need for a different resolver follows from that architecture and the current managed-only code.

These implementations hash disk files. They do not detect arbitrary in-memory patches or a memory dump. Update the red-team checklist to distinguish disk changes, memory changes, and extraction: dumping memory does not itself change the file being hashed.

### 4. High — A weak timing signal can terminate a legitimate Unity session

Evidence: [AntiDebugCheck.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/AntiDebugCheck.cs), lines 82–85 and 107–121; [GameShieldManager.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/GameShieldManager.cs), lines 60–63 and 85–89.

The comment promises that timing is not used alone to drive Terminate, but a loop taking over 50 ms returns the same boolean as confirmed debugger attachment. The manager applies Terminate to that result. Scheduling delays and slow hardware can therefore exit the game when that policy is selected. Under the default policy, they can still invoke gameplay degradation. Editor execution is not excluded from the managed-debugger and timing checks.

Improvement: return a structured signal with kind and confidence. Keep timing anomalies diagnostic by default; require stronger evidence for disruptive responses. Explicitly gate checks in editor/development builds, calibrate thresholds on supported hardware, and avoid letting one signal prevent other checks from running.

### 5. High — Save writes can destroy the last good save

Evidence: [SecureSave.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/SecureSave.cs), lines 24–31; [SecureSaveLibrary.cpp](../runtime-sdk/unreal/GameShield/Source/GameShield/Private/SecureSaveLibrary.cpp), lines 49–57.

Both helpers write directly to the destination. Unity explicitly truncates it before writing. A crash, disk-full condition, or interrupted write can leave a truncated save that fails verification on the next launch.

Improvement: write a unique temporary file in the destination directory, flush it, then use the platform's supported atomic replacement operation. Preserve a recovery copy when appropriate and report write failures clearly. Test interrupted replacement and insufficient space with the actual file APIs.

### 6. Medium — The Unity check loop can stop or pause unexpectedly

Evidence: [GameShieldManager.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/GameShieldManager.cs), lines 48–69; [IntegrityCheck.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/IntegrityCheck.cs), lines 103–108.

The loop uses scaled `WaitForSeconds`, so pausing gameplay also pauses protection checks. Unity documents that the wait uses scaled time: [WaitForSeconds](https://docs.unity3d.com/2021.3/Documentation/ScriptReference/WaitForSeconds.html). Hashing runs synchronously on the main thread. File exceptions or exceptions thrown by a game callback have no recovery boundary and can stop the coroutine. Interval values have no runtime validation.

Improvement: use unscaled scheduling, validate finite positive ordered intervals, and isolate recoverable I/O errors and callbacks. Hash files on a bounded worker, publishing results on the engine thread, and prevent overlapping checks. Measure frame-time spikes as well as average FPS; periodic stalls can be hidden by average FPS.

### 7. Medium — Failed Unreal save reads leave stale output available

Evidence: [SecureSaveLibrary.cpp](../runtime-sdk/unreal/GameShield/Source/GameShield/Private/SecureSaveLibrary.cpp), lines 60–76; [SecureSave.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/SecureSave.cs), lines 35–40.

Unreal only replaces `OutPayload` on success. A failed read after a successful read leaves the old bytes in the caller's array, unlike Unity, which clears its output. Unity's Try method also allows read exceptions to escape after its existence check. Both readers load the entire file before enforcing any size limit, then allocate additional payload copies.

Improvement: clear outputs at entry, distinguish validation failure from I/O failure, enforce configurable size limits before allocation, and reject absent/empty keys explicitly. Add tests that reuse a previously populated output across missing, truncated, and invalid-MAC reads.

### 8. Medium — Bundle encryption has no integrity verification

Evidence: [EncryptedAssetBundleLoader.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/EncryptedAssetBundleLoader.cs), lines 34–38 and 51–77.

The AES-CTR loader authenticates neither ciphertext nor metadata before passing decrypted bytes to Unity's parser. Ciphertext edits can change plaintext without an authentication error. The API also accepts an arbitrary IV without enforcing a 16-byte counter or a uniqueness contract. Reading ciphertext and allocating equally sized plaintext increases peak memory for large bundles.

Improvement: define a versioned authenticated envelope with bounded lengths and an explicitly unique nonce per key. Use a supported authenticated encryption implementation and verify its tag before loading the bundle. AES-GCM is one standard option, subject to validation on the targeted Mono and IL2CPP versions; [NIST SP 800-38D](https://csrc.nist.gov/pubs/sp/800/38/d/final) defines its authenticated encryption operation. Add an async loading API and measure memory use. Do not claim protection is enabled merely because this loader exists.

### 9. Medium — Window detection does not implement its documented matching behavior

Evidence: [AntiDebugCheck.cs](../runtime-sdk/unity/com.gameshield.runtime/Runtime/AntiDebugCheck.cs), lines 38–45 and 92–103; [GameShieldModule.cpp](../runtime-sdk/unreal/GameShield/Source/GameShield/Private/GameShieldModule.cpp), lines 67–76.

The list is described as title substrings, but `FindWindow` matches a whole window title. Titles such as `IDA - example.exe` do not match the entry `IDA -`. The decoy test only verifies an exact title. Microsoft documents title matching in [FindWindowW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-findwindoww). An unrelated tool window also does not establish that the game is being debugged.

Improvement: explicitly choose exact matching or enumeration and bounded substring matching, and make the behavior consistent with its documentation and tests. Treat desktop tool presence as an optional low-confidence hint. Adding broader matching without changing response confidence would increase false positives.

### 10. Medium — Current test evidence overstates implementation coverage

Evidence: [fuzz_secure_save.py](../research/simulated-binaries/fuzz_secure_save.py), lines 31–76 and 171; [results.md](../research/simulated-binaries/results.md), lines 15–33; the engine save test files and ci/README.md.

The fuzz script tests separate Python functions. It cannot rule out a defect in the C# or C++ implementation, file handling, ABI, or generated engine binaries, and it cannot establish constant-time execution in those binaries. The stored JSON totals 133,079 tested mutations, matching the table but not the repeated claim of approximately 232,000. Seeds depend on Python's process-randomized string `hash`, so normal independent invocations are not reproducible; see [Python's hash documentation](https://docs.python.org/3/reference/datamodel.html#object.__hash__). Unity has six save tests and Unreal has three; integrity, response policy, scheduling, and bundle decryption have no direct tests. No CI workflow is present.

Improvement: add engine build/test jobs using explicit supported versions, known-answer HMAC vectors, and shared binary fixtures consumed by the actual helpers. Cover the failures above before expanding mutation counts. Use stable explicit profile seeds and preserve dated result artifacts. Label Python runs as algorithm-model tests and correct the recorded totals and claims.

## Design improvements after the correctness fixes

- Define one detection/result contract per engine with check type, confidence, status, and reason. Keep detection separate from response policy so configuration failures need not punish players.
- Replace ambiguous first-seen baseline state with explicit protection readiness. Initialization should report what is active, unsupported, or incomplete, including telemetry, which is currently a logging stub.
- Define a versioned save envelope containing a format version and key identifier, with authenticated metadata. Rotating the suggested per-build key currently makes old saves fail verification; specify migration and compatibility before shipping updates. Document that local HMAC does not prevent replay of an older valid save or extraction of a client-held key. Unifying the engines on HMAC-SHA256 would simplify maintenance; this review does not claim HMAC-SHA1 is broken by SHA-1 collision attacks.
- Keep manifest verification, save authentication, and bundle encryption keys separate. Signing build manifests requires a private signing key held by the build system; clients only need the public verification key.
- Store the PRD and threat model in the repo, identify implemented versus planned features, and update the milestone evidence. Complete the M0 baseline and false-positive measurements before advancing the packer milestones, as MILESTONES.md requires.

Suggested sequence: repair Unreal wiring and output contracts; make save writes recoverable; correct Unity signal policy and scheduling; specify trustworthy artifact verification; test actual engine builds; then advance the build pipeline using measured milestone exits.
