# GameShield

GameShield is an anti-tamper and asset-protection toolkit for developers protecting their own Windows x64 games. It is designed to prevent casual ripping of meshes, textures, materials, animations, and other game assets from shipped builds and binary asset archives, and to raise the cost of reverse engineering and modification.

Asset protection keeps selected packaged assets encrypted on disk and decrypts them when the game loads them. Unity uses the included CLI and authenticated AssetBundle loader; Unreal uses the engine's packaging encryption settings. Protection requires encrypting the assets and configuring the matching load path. Adding the runtime plugin alone does not protect every asset or arbitrary data embedded in an executable. Decrypted assets and client-held keys can still be recovered from a running game.

The project contains Unity and Unreal Engine 5 runtime plugins, a .NET build-support CLI, and checks for the runtime source and generated files.

The runtime verifies signed artifact manifests, authenticates save files, and checks debugger attachment. Unity also loads authenticated encrypted AssetBundles. Checks use real-time intervals and hash files on background workers. Timing and tool-window hints are diagnostic only; confirmed detections use a configurable response that defaults to soft degradation.

## Status

Version 0.2 is a prototype. The .NET CLI builds, and the source harness passes 22 checks against the Unity runtime source. Seven CLI integration checks independently verify generated signatures and ciphertext using OpenSSL. Unity host APIs are substituted in the source harness. Native Windows engine builds, IL2CPP validation, performance measurements, and false-positive measurements still require engine testing.

The planned obfuscator and executable packer are not implemented. The current CLI generates signed manifests and encrypts bundles. See [the milestone plan](MILESTONES.md), [threat model](docs/threat-model.md), and [validation instructions](ci/README.md).

## Build and check

Install [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Python 3.12 and OpenSSL are needed for the CLI integration checks.

```sh
dotnet build tools/GameShield.Tool/GameShield.Tool.csproj -c Release
dotnet run --project ci/standalone/GameShield.Checks.csproj -c Release
python ci/test_tool.py
```

GitHub Actions runs these checks on Ubuntu and Windows. Engine builds use the optional self-hosted Windows job described in [ci/README.md](ci/README.md).

## Generate a signed manifest

Create keys outside the build directory. `keygen` requires a new output directory and creates `signing-private.pem`, `signing-public.json`, and independent `bundle-keys.json`.

```sh
dotnet run --project tools/GameShield.Tool -c Release -- keygen --out ../game-shield-private-keys
```

Create an allow-list of paths relative to the packaged build root. For a Unity Mono build named `MyGame`, `protected-files.json` might contain:

```json
["MyGame_Data/Managed/Assembly-CSharp.dll"]
```

For IL2CPP, choose the native artifact paths in the build you produced, such as `GameAssembly.dll` and `MyGame_Data/il2cpp_data/Metadata/global-metadata.dat`. For Unreal, list the executable and specific DLL paths you want checked. The runtime resolves each configured path separately.

After packaging the final files:

```sh
dotnet run --project tools/GameShield.Tool -c Release -- manifest \
  --root ./Build/MyGame \
  --key ../game-shield-private-keys/signing-private.pem \
  --allow-list ./protected-files.json
```

This writes `gameshield-manifest.json` and its `.sig` file into the build root. Put the `modulusBase64` and `exponentBase64` values from `signing-public.json` into the runtime configuration before building the game. Distribute the manifest and signature with the game; keep the private signing key in the build environment.

## Unity integration

Copy [com.gameshield.runtime](runtime-sdk/unity/com.gameshield.runtime) into your Unity project's `Packages` directory. The package declares Unity 2021.3 as its minimum version; validate your Mono and IL2CPP targets with your installed editor.

1. Create a config asset through `Assets > Create > GameShield > Config`.
2. Save it as `Assets/Resources/GameShieldConfig.asset`.
3. Set `protectedAssemblyNames` to the same build-relative paths used in the manifest allow-list.
4. Fill in `manifestModulusBase64` and `manifestExponentBase64` from the signing public key.
5. Leave `manifestRelativePath` as `gameshield-manifest.json`, or set an explicit relative path.
6. Bind `config.onTamperDetected` to your gameplay response. The default policy is `SoftDegrade`.

The build root is the parent of `Application.dataPath`. Checks start automatically, run immediately after a frame for gameplay initialization, and repeat every 20–45 seconds by default. `GameShieldManager.Status` reports the highest-priority result from the current check cycle. Missing or invalid manifests, missing files, and unsupported checks produce explicit statuses without terminating the game. Editor checks are disabled unless `runInEditor` is enabled.

Save bytes with a dedicated, persistent save key supplied by your game:

```csharp
SecureSave.WriteSignedFile(savePath, payload, saveKey);
if (SecureSave.TryReadVerifiedFile(savePath, saveKey, out byte[] verified))
{
    LoadSave(verified);
}
```

Writes use a flushed temporary file and destination replacement. Failed reads return `false` with no payload. Keys require at least 16 bytes; use 32 random bytes. Changing a save key requires migrating existing saves.

## Unity bundle encryption

Encrypt a built bundle using the independent keys generated by `keygen`:

```sh
dotnet run --project tools/GameShield.Tool -c Release -- bundle \
  --input ./AssetsBuilt/environment.bundle \
  --output ./Build/MyGame/environment.gsb \
  --keys ../game-shield-private-keys/bundle-keys.json
```

Supply the encryption and authentication keys through your game's key provider:

```csharp
AssetBundle bundle = await EncryptedAssetBundleLoader.LoadAuthenticatedAsync(
    encryptedBundlePath, encryptionKey, authenticationKey);
```

Call this method from Unity's main thread. Authentication is verified before decryption and engine parsing. Existing raw AES-CTR bundles must be re-encrypted into the `GSB1` format; the obsolete unauthenticated loader rejects them. Addressables requires a custom provider to use this path.

## Unreal integration

Copy [GameShield](runtime-sdk/unreal/GameShield) into your project's `Plugins` directory and enable it. In `Project Settings > Plugins > GameShield`, configure `ProtectedModuleNames` with build-relative paths and set the manifest public parameters. `IntegrityRootDirectory` defaults to the packaged project directory; override it if your manifest was generated against a different root.

`UGameShieldSubsystem` owns recurring debugger and integrity checks. Get it from your game instance and bind `OnTamperDetected` to the gameplay response. `OnCheckReported` also reports diagnostic and configuration results. `LastIntegrityStatus` and `LastIntegrityReason` expose the latest integrity outcome.

`USecureSaveLibrary::SaveSignedBytes` and `LoadVerifiedBytes` are Blueprint-callable. Failed loads clear the output array. The existing HMAC-SHA1 save format remains compatible; Unity uses HMAC-SHA256, so the two save formats are distinct. Unreal asset protection uses the engine's packaging encryption settings, described in [ASSET_PROTECTION.md](runtime-sdk/unreal/GameShield/ASSET_PROTECTION.md).

To compile and test with installed Windows engines:

```powershell
./ci/build-engines.ps1 -UnityEditor 'C:/Unity/Editor/Unity.exe' -UnrealRoot 'C:/Unreal/UE_5.4'
```

See [ci/README.md](ci/README.md) for Unreal automation host setup and the optional engine CI job.

## Protection limits

An attacker with the game's OS privileges can patch checks, extract client-held keys, and read decrypted assets from memory. Signed manifests authenticate disk hashes; they do not detect arbitrary memory patches or memory dumps. Signed saves permit replay of an older valid save. Client protection does not replace server-side validation for online economies.

Telemetry transport is unimplemented and sends no data. Kernel drivers and server protocol protection are outside this project's scope. Performance and false-positive exit criteria must be measured on native Windows before calling a build beta-ready.

[docs/formats.md](docs/formats.md) specifies the manifest, save, and bundle formats and configuration migration from 0.1. [docs/implementation-notes.md](docs/implementation-notes.md) records the changes and validation limits. [research/red-team-checklist.md](research/red-team-checklist.md) contains the packaged-build test protocol.
