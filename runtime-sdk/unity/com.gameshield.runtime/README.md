# GameShield Runtime for Unity

Unity 2021.3 package for Windows x64 and macOS games. Includes recurring debugger checks, RSA-signed SHA-256 artifact verification, HMAC-SHA256 saves, and authenticated encrypted AssetBundle loading.

See the [root README](../../../README.md) for build tools and complete setup. Copy this folder into your project's `Packages` directory, create `Assets/Resources/GameShieldConfig.asset`, and configure manifest public parameters and build-relative protected paths. The build root is the parent of `Application.dataPath` on Windows and the directory containing the `.app` on macOS. Run `ci/build-native-macos.sh` before packaging a Mac player. Editor checks are off by default; missing configuration and weak hints never trigger gameplay penalties.

`GameShieldManager.Status` exposes the highest-priority current-cycle result. `config.onTamperDetected` handles confirmed detections according to the selected policy. Hashing runs on a worker; results and gameplay callbacks run on the engine thread. The loop uses real-time waits independent of gameplay speed.

Use `SecureSave.WriteSignedFile` and `TryReadVerifiedFile` with a dedicated persistent key of at least 16 bytes. The 32-byte MAC + payload format remains compatible with 0.1. Reads clear output on failure, enforce size limits, and handle recoverable I/O errors. Writes flush a sibling temporary file before replacing the destination.

`EncryptedAssetBundleLoader.LoadAuthenticated` and `LoadAuthenticatedAsync` consume authenticated `GSB1` bundles produced by the CLI. Call the async method on the Unity main thread. The obsolete raw AES-CTR loader rejects unauthenticated files. Addressables needs a custom provider.

[Format and migration details](../../../docs/formats.md) explain protected path changes, signed manifests, diagnostic-only first-seen baselines, key handling, and bundle memory limits. [Validation instructions](../../../ci/README.md) distinguish source checks from native engine, Mono, and IL2CPP testing. Decrypted assets and client-held keys remain accessible to an attacker controlling the running process.
