# Runtime improvements in 0.2

The [initial review](code-review.md) describes the repository before these changes. This implementation repairs check wiring, signed baselines, file resolution, diagnostic policy, save replacement, read failure contracts, and bundle authentication. The original packer/obfuscation milestones remain pending.

Unity now validates RSA-signed manifests and explicit paths, hashes on a worker, uses real-time waits, validates intervals, isolates callback exceptions, and keeps weak signals diagnostic. Unreal moves scheduling and responses into the game-instance subsystem, publishes check statuses and gameplay delegates, hashes each configured path separately on a worker, and verifies manifests with Windows CNG. Both engines default to conservative responses and disable editor checks.

Save formats are preserved for compatibility. Writes flush temporary files before replacement; reads enforce bounds and clear invalid output. The new Unity bundle envelope authenticates metadata and ciphertext before decryption. The .NET CLI creates independent signing and bundle keys, signed manifests, and authenticated bundles. Private key output is excluded from Git.

Validation completed in the development workspace: the CLI builds without warnings; 22 checks compile and exercise the actual Unity runtime source against a host facade; seven CLI integration checks independently verify signatures and decryption through OpenSSL; the Windows P/Invoke code branch compiles. The tests cover interrupted temporary writes, missing/oversized saves, known-answer HMAC, manifest tampering/reloads, path escapes, bundle modifications, response confidence, callback failures, and real-time coroutine waits.

Unity and Unreal engines are not installed in this workspace. Native builds, Unity serialization/lifecycle, actual Windows API calls, Unreal CNG execution, and IL2CPP behavior remain unverified. Engine test cases and a build script are included; the optional CI engine job requires a configured licensed Windows runner. Performance and false-positive milestone criteria remain unmeasured. Runtime checks cannot establish that a game is unbreakable.

The save format still needs a version/key identifier and an explicit migration policy before changing keys or unifying engine formats. Bundle loading is bounded but still allocates ciphertext and plaintext buffers; performance and memory require packaged-game measurements. No telemetry transport, executable packer, obfuscation pass, or automatic Addressables provider was added.

## macOS and tool audit in 0.3

The user added macOS runtime support. A shared universal native helper provides debugger queries, SHA-256, Apple Security RSA verification, atomic replacement, and symlink detection. Unity imports this helper; Unreal compiles the same source and links Apple frameworks. Native APIs pass 13 checks on the macOS test host. The source harness now has 23 checks, including Mac manifest layout outside the app signing seal.

Actual AssetRipper and AssetStudio parser tests recovered assets from plaintext controls but no mesh/texture from the encrypted disk fixture; decryption restored extractability. Il2CppDumper and Cpp2IL restored metadata/assemblies before and after manifest signing. These are measured limits of the current pipeline; code obfuscation and live loader resistance remain pending. See the tool-audit report for fixture hashes, tool versions, and untested/out-of-scope entries.
