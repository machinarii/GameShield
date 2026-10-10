# GameShield Runtime (Unity)

Drop-in anti-debug, integrity-check, and signed-save checks for Unity PC builds
(Windows x64; Mono and IL2CPP). Part of the game-shield project -- see the
[PRD](../../../README.md) for full scope and threat model.

**This plugin does not make your build uncrackable.** It raises the cost of
casual and off-the-shelf reverse-engineering. Pair it with the game-shield CLI
packer (build-time obfuscation) for the full layered approach described in the
PRD; this package alone covers the "runtime SDK" layer only.

## Install

Copy `com.gameshield.runtime/` into your project's `Packages/` folder, or add it
as a local/git package via the Unity Package Manager.

## Quick start

1. Create a config asset: `Assets > Create > GameShield > Config`.
2. Move it to `Assets/Resources/GameShieldConfig.asset` (or assign it yourself via
   `GameShieldManager.ActiveConfig` before the first scene loads, e.g. from a
   bootstrap script marked to run earlier).
3. List the assemblies you want integrity-checked (e.g. `Assembly-CSharp.dll`) in
   `protectedAssemblyNames`. Keep this list short -- it's an allow-list, not a
   blanket scan.
4. Leave `policy` on `SoftDegrade` (the default) until you've measured your
   false-positive rate. Hook `config.onTamperDetected` to whatever your own
   soft-degrade response should be (e.g. disable online matchmaking).

## What's in here

| File | Purpose |
| --- | --- |
| `GameShieldConfig.cs` | ScriptableObject config: what to check, how to respond |
| `AntiDebugCheck.cs` | Debugger-presence + timing checks (Windows) |
| `IntegrityCheck.cs` | Assembly hash check against a baseline |
| `SecureSave.cs` | HMAC-SHA256 signed save read/write |
| `GameShieldManager.cs` | Auto-starts the check loop, no scene setup needed |

## Known limitations (read before relying on this)

- `IntegrityCheck` falls back to "trust the first hash seen this session" until
  you wire it up to a build-time manifest (the game-shield CLI packer writes
  one). The fallback alone only catches *post-launch* tampering, not a build
  that was already patched before it started.
- `SecureSave` needs a real per-build key, not a literal in source. See the
  comment in `SecureSave.cs`.
- None of this defeats a cheat tool running with equal OS privilege as the
  game process, and there is no kernel-mode component in this plugin.

## Asset protection (mesh / UV / texture)

Meshes, UVs, and textures packaged into AssetBundles or Addressables are a
*separate* attack surface from the code checks above -- this is what tools
like AssetStudio, AssetRipper, and UABE target directly, by reading plaintext
bundle files off disk, not by reverse-engineering your code.

`EncryptedAssetBundleLoader.cs` is the runtime half of the fix: it decrypts an
AES-CTR-encrypted bundle into memory before Unity loads it, so a ripping tool
pointed at the files on disk sees ciphertext. **The build-time half -- actually
encrypting your bundles -- is not in this repo yet** (planned as a CLI packer
step; see `MILESTONES.md`). Until that exists, treat bundles as plaintext even
if this loader is present, and verify that assumption before relying on it.

Even once wired up end-to-end, this defends against *static* ripping of files
on disk. It does not defend against someone dumping a running game's GPU/CPU
memory, where decrypted mesh/texture data necessarily exists while rendering.
