# GameShield for Unreal Engine 5

Runtime plugin for packaged Windows x64 and macOS games. The game-instance subsystem owns recurring debugger checks and background artifact hashing, publishes results, and applies the configured response policy. Editor checks are disabled by default.

Copy this folder into your project's `Plugins` directory and enable it. In `Project Settings > Plugins > GameShield`, set `ProtectedModuleNames` to explicit paths relative to the packaged build root. Configure the RSA public modulus and exponent from the build-support CLI. The default root is the packaged project directory on Windows and the app parent on macOS; set `IntegrityRootDirectory` if your manifest was generated against a different root.

Get `UGameShieldSubsystem` from the game instance. Bind `OnTamperDetected` for confirmed detections under SoftDegrade or Terminate policy. Bind `OnCheckReported` to observe all result categories; missing files, configuration failures, and optional tool-window hints are reported without gameplay penalties. `LastIntegrityStatus` and `LastIntegrityReason` expose the most recent integrity result. Integrity checks run automatically; `RunIntegrityCheck` also offers a synchronous manual call.

Save helpers remain Blueprint-callable. The legacy 20-byte HMAC-SHA1 + payload format stays compatible. Keys must contain at least 16 bytes; use a persistent, dedicated key across updates. Reads clear output on every failure and cap payloads at 64 MiB. Writes flush a temporary sibling file and replace the destination through platform file APIs.

The signed-manifest implementation uses Windows CNG or Apple Security; native plugin builds remain to be validated with your installed Unreal version. [The root README](../../../README.md) describes the CLI, [formats.md](../../../docs/formats.md) specifies key handling and migration, and [ci/README.md](../../../ci/README.md) describes engine builds and automation. For assets, use [Unreal's packaging encryption settings](ASSET_PROTECTION.md). The reminder setting does not verify that encryption is enabled.

On-disk integrity does not detect arbitrary memory patches. Client-held keys can be extracted, valid saves can be replayed, and debugger API checks can be evaded. Telemetry is a reserved setting; no data is sent.
