<p align="center">
  <img src="docs/assets/banner.svg" alt="GameShield: encrypt selected game assets, authenticate them, then load them in Unity or Unreal on Windows and macOS" width="100%">
</p>

<h1 align="center">GameShield</h1>
<p align="center">Anti-tamper and asset protection for Unity and Unreal Engine 5.</p>
<p align="center">Prototype 0.3 · Windows x64 · macOS Apple silicon + Intel</p>

<p align="center">
  <a href="#quick-start">Quick start</a> ·
  <a href="#how-protection-works">Architecture</a> ·
  <a href="#tested-against-real-tools">Test results</a> ·
  <a href="#extraction-and-modding-tools">Tool coverage</a> ·
  <a href="#performance-and-loading-times">Performance</a> ·
  <a href="#engine-integration">Integration</a> ·
  <a href="#limits-and-roadmap">Limits</a>
</p>

GameShield is designed to prevent casual ripping of meshes, textures, materials, animations, and other assets from shipped game builds and binary asset archives. It encrypts selected assets, authenticates protected files, and gives game code conservative responses to confirmed tamper signals.

The current prototype protects encrypted Unity AssetBundles against direct static extraction in the recorded fixture tests. Code decompilation remains possible, and decrypted assets remain recoverable. The planned executable packer and obfuscator are still pending.

## Why I built GameShield

I built GameShield to support indie game developers. I've developed games in the past, and I know how much work goes into their meshes, textures, animations, and worlds. Game developers spend countless hours creating those assets, and I'd hate to see my own work ripped from a build and reused in ways I never intended. This project comes from wanting to give other developers a practical way to protect that investment and make unauthorized extraction harder.

| Protection | What it does | Current implementation |
| --- | --- | --- |
| Asset encryption | Keeps selected mesh and texture data encrypted on disk | Authenticated Unity bundles; Unreal uses engine packaging encryption |
| Signed artifacts | Verifies expected disk hashes against a trusted build key | RSA-signed SHA-256 manifests in both runtime plugins |
| Save authentication | Rejects edited save payloads and clears invalid output | HMAC helpers with bounded reads and temporary-file replacement |
| Debugger checks | Reports ordinary debugger attachment | Windows APIs; native macOS `sysctl` helper |
| Gameplay response | Lets developers respond to confirmed detections | LogOnly, SoftDegrade, or Terminate; weak hints remain diagnostic |

## Quick start

Install [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Python 3.12 and OpenSSL are needed for the CLI integration checks. macOS native builds also require Xcode Command Line Tools.

```sh
git clone https://github.com/machinarii/game-shield.git
cd game-shield
dotnet build tools/GameShield.Tool -c Release
dotnet run --project ci/standalone/GameShield.Checks.csproj -c Release
python3 ci/test_tool.py
```

On macOS, build the universal native library before using the Unity package:

```sh
./ci/build-native-macos.sh
```

Generate keys in a new directory outside the shipped build:

```sh
dotnet run --project tools/GameShield.Tool -c Release -- keygen \
  --out ../game-shield-private-keys
```

The CLI creates a private manifest-signing key, public verification parameters, and independent bundle-encryption/authentication keys. Keep the private signing key in your build environment. Supply client keys through your game's own key provider.

<details>
<summary>Encrypt a Unity bundle</summary>

```sh
dotnet run --project tools/GameShield.Tool -c Release -- bundle \
  --input ./AssetsBuilt/environment.bundle \
  --output ./Build/MyGame/environment.gsb \
  --keys ../game-shield-private-keys/bundle-keys.json
```

Load it from Unity's main thread with the corresponding keys:

```csharp
AssetBundle bundle = await EncryptedAssetBundleLoader.LoadAuthenticatedAsync(
    encryptedBundlePath, encryptionKey, authenticationKey);
```

Protection applies to assets encrypted and loaded through this path. Addressables requires a custom provider. Decrypted bytes exist in the running game.

</details>

<details>
<summary>Sign a packaged build</summary>

Create `protected-files.json` with paths relative to your build root. A Windows Unity Mono example:

```json
["MyGame_Data/Managed/Assembly-CSharp.dll"]
```

Then generate the manifest after finalizing the protected bytes:

```sh
dotnet run --project tools/GameShield.Tool -c Release -- manifest \
  --root ./Build/MyGame \
  --key ../game-shield-private-keys/signing-private.pem \
  --allow-list ./protected-files.json
```

Configure the runtime's public modulus/exponent and the same protected paths. This creates `gameshield-manifest.json` and `.sig`; it authenticates file contents without encrypting or obfuscating code. Mac manifests live beside the `.app`; protected paths include the app name. Sign the app before generating its manifest. [Full integration instructions](docs/integration.md).

</details>

## How protection works

```mermaid
flowchart LR
    A[Built assets] --> B[Encrypt selected bundles]
    B --> C[Authenticated ciphertext]
    C --> D[Runtime verifies MAC]
    D --> E[Decrypt and load]
    F[Final disk artifacts] --> G[Build signs SHA-256 manifest]
    G --> H[Runtime verifies signature and hashes]
    H --> I[Publish check result]
    J[Debugger checks] --> I
    I --> K[Apply configured response]
```

Unity bundles use AES-256-CTR with an independent HMAC-SHA256 key. The loader authenticates metadata and ciphertext before decryption or engine parsing. Signed manifests verify disk artifacts with a public key; the private key stays in the build system. Unreal uses Windows CNG or Apple's Security framework for manifest verification.

Checks use real-time intervals and background hashing. Missing files, invalid configuration, and weak timing/window hints produce explicit statuses without automatic gameplay penalties. Confirmed debugger attachment or a verified artifact mismatch follows the configured policy, which defaults to SoftDegrade. Editor checks are off by default, and telemetry sends no data.

[Formats and migration](docs/formats.md) · [Threat model](docs/threat-model.md)

## Tested against real tools

A valid Unity 2017.4.37f1 test bundle containing a mesh and texture was tested as plaintext, as an encrypted `GSB1` file, and after decryption through the actual GameShield bundle reader.

| Tool | Plain bundle | Encrypted disk bundle | Recovered plaintext |
| --- | --- | --- | --- |
| AssetRipper 2.0.0 | 1 mesh + 1 texture exported | 0 meshes + 0 textures exported | 1 mesh + 1 texture exported |
| AssetStudio upstream parser | 724-vertex mesh + 2048 × 976 texture recovered | 0 meshes + 0 textures recovered | Same mesh and texture recovered |

This demonstrates resistance to direct static extraction for one bundle and these tool versions. It also demonstrates that recovering plaintext defeats that layer. The AssetStudio test uses its actual parser in a small .NET probe; its Windows GUI and native FBX exporter were not exercised.

A separate Unity 2019.4.34f1 IL2CPP fixture was tested before and after adding a signed manifest:

| Tool | Result after manifest signing | Implication |
| --- | --- | --- |
| Il2CppDumper 6.7.46 | Same 4,460,834-byte `dump.cs` recovered | Manifest signing does not hide code metadata |
| Cpp2IL 2022.0.7 | 42 assemblies and 2,288 metadata files restored | Static IL2CPP restoration remains possible |

These tests exercise the current build-support pipeline on upstream fixtures. They do not substitute for an integrated game, live injection tests, or a full decompiler analysis benchmark. [Recorded results, logs, and reproduction](research/tool-audit/README.md).

## Extraction and modding tools

The design targets unauthorized extraction, analysis, and modification of developers' own games. The table distinguishes measured protections from planned coverage and other-engine examples.

| Tool or framework | Relevant workflow | Current coverage |
| --- | --- | --- |
| [AssetRipper](https://github.com/AssetRipper/AssetRipper) | Reconstruct Unity assets into a Unity project | Encrypted-bundle fixture tested; broader versions/builds need evaluation |
| [AssetStudio](https://github.com/Perfare/AssetStudio) and forks | Explore/export Unity assets, including models | Upstream parser tested; GUI, native FBX export, and forks remain untested |
| [Il2CppDumper](https://github.com/Perfare/Il2CppDumper) | Recover IL2CPP metadata and assembly representations | Restoration succeeds today; code protection is planned |
| [Cpp2IL](https://github.com/SamboyCoding/Cpp2IL) | Reverse the IL2CPP compilation pipeline | Metadata/assembly restoration succeeds today; full analysis remains to be evaluated |
| [BepInEx](https://github.com/BepInEx/BepInEx) | Inject plugins into Unity Mono/IL2CPP and .NET games | Live loader resistance is unimplemented and untested |
| [MelonLoader](https://github.com/LavaGang/MelonLoader) | Load mods into Unity games | Live loader resistance is unimplemented and untested |
| [RE-UE4SS](https://github.com/UE4SS-RE/RE-UE4SS) | Inject Lua, generate SDKs, inspect UE4/UE5 properties | UE5 evaluation target; live injection resistance is unimplemented and untested |
| [Reloaded-II](https://github.com/Reloaded-Project/Reloaded-II) | Modify native x86/x64 games with plugins | Native x64 evaluation target; live injection resistance is unimplemented and untested |
| [ValveResourceFormat](https://github.com/ValveResourceFormat/ValveResourceFormat) | Browse/extract/decompile Source 2 resources | Source 2 support is outside the current engine scope |
| [open-goal/jak-project](https://github.com/open-goal/jak-project) | Decompile/recompile Jak and Daxter | Preservation/decompilation example; its platform and formats are outside scope |
| [N64Recomp](https://github.com/N64Recomp/N64Recomp) | Recompile N64 binaries to C and enable mods | Recompilation example; N64 support is outside scope |
| [godot-mod-loader](https://github.com/GodotModding/godot-mod-loader) | Modify Godot scripts, scenes, and resources | Godot support is outside the current engine scope |
| [Archipelago](https://github.com/ArchipelagoMW/Archipelago) / [MultiworldGG](https://github.com/MultiworldGG/MultiworldGG) | Connect game randomizers into multiworld runs | No framework-wide detection or network blocking; game adapters need separate evaluation |

## Engine integration

| Engine | Install | Configure | Gameplay hook |
| --- | --- | --- | --- |
| Unity 2021.3+ | Copy `com.gameshield.runtime` into `Packages`; build the native helper for Mac | Create `Resources/GameShieldConfig.asset`; set protected paths and manifest public parameters | `config.onTamperDetected`; inspect `GameShieldManager.Status` |
| Unreal Engine 5 | Copy `GameShield` into `Plugins` and enable it | Set protected paths, manifest public parameters, and matching integrity root | `UGameShieldSubsystem.OnTamperDetected` and `OnCheckReported` |

Unity and Unreal engine builds remain to be verified on installed engines. Apple silicon/Intel native helper builds and API checks are available independently. For distribution, validate app signing, notarization, and manifest layout together.

[Unity package](runtime-sdk/unity/com.gameshield.runtime) · [Unreal plugin](runtime-sdk/unreal/GameShield) · [Step-by-step integration](docs/integration.md) · [Unreal asset encryption](runtime-sdk/unreal/GameShield/ASSET_PROTECTION.md)

## Performance and loading times

Measured on a Mac Studio (M4 Max, 128 GB RAM, macOS 26.6.2), using the actual Unity runtime C# sources in .NET 8 Release mode and the native macOS debugger helper. Each operation has 31 observations after warm-up; files are in the warm OS cache.

| Payload | Plain file read, median | Authenticated read + decrypt, median | Added time, paired median | Protected p95 |
| --- | ---: | ---: | ---: | ---: |
| 1 MiB | 0.112 ms | 3.066 ms | 2.958 ms | 4.454 ms |
| 16 MiB | 1.023 ms | 43.036 ms | 41.963 ms | 45.075 ms |
| 64 MiB | 5.666 ms | 161.137 ms | 155.468 ms | 174.943 ms |

These timings cover preparing decrypted bytes before Unity parses them. They exclude engine loading, decompression, GPU uploads, and final plaintext clearing. The baseline reads bytes into memory; it does not benchmark Unity's `LoadFromFile`. No packaged game was available, so FPS, frame pacing, total scene loading, Mono/IL2CPP, and Unreal performance remain unmeasured.

A 64 MiB integrity scan took 30.737 ms median in the worker; the default native debugger check took 0.0139 ms per call averaged across batches. For a 1 MiB save, authentication added 0.624 ms to atomic writing and 0.372 ms to reading (paired medians). Protected bundle reads allocated about twice the payload size: 128.01 MiB for a 64 MiB payload, excluding engine/native buffers.

Use `LoadAuthenticatedAsync` and preload large bundles: synchronous preparation can consume several frame budgets on this machine. Background work still competes for CPU and memory, and engine profiling is needed to establish actual frame impact. [Full report, methodology, raw observations, and reproduction](research/performance/REPORT.md).

## Validation

| Check | Evidence |
| --- | --- |
| Unity runtime source | 23 checks against actual source with substituted engine host APIs |
| Build-support CLI | 7 integration checks, including independent OpenSSL verification |
| macOS native layer | 13 API checks; universal arm64/x86_64 library build |
| Extraction tools | Real AssetRipper/AssetStudio controls and IL2CPP restoration tests |
| Performance | Mac runtime operation timings; full game performance remains unmeasured |
| Full engines and live injection | Requires integrated games and installed engines |

GitHub Actions runs source and CLI checks on Ubuntu, Windows, and macOS, with native Mac API checks and a downloadable universal library artifact. Engine jobs use an optional licensed self-hosted runner. [Build and CI instructions](ci/README.md).

## Limits and roadmap

Client-held keys, decrypted assets, and verification code remain accessible to an attacker controlling the game process. Disk hashes do not detect arbitrary memory patches, and signed saves permit replay. A missing manifest never silently becomes a trusted baseline; diagnostic first-seen baselines are explicitly opt-in.

The executable packer, obfuscation passes, loader/injection resistance, automatic Addressables integration, and versioned save migration remain pending. Full game performance, false-positive rates, packaged-game behavior, and notarized app deployment still need measurement before beta readiness. Runtime operation overhead is recorded in the [performance report](research/performance/REPORT.md). [Milestones](MILESTONES.md).

## Documentation

- [Engine integration and Mac setup](docs/integration.md)
- [Manifest, save, and bundle formats](docs/formats.md)
- [Tool audit and reproducible results](research/tool-audit/README.md)
- [Threat model](docs/threat-model.md) and [red-team protocol](research/red-team-checklist.md)
- [Implementation notes](docs/implementation-notes.md) and [build/CI instructions](ci/README.md)
