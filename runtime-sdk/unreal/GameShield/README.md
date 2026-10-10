# GameShield (Unreal)

Runtime anti-tamper plugin for Unreal Engine 5 PC packaged builds (Windows
x64). Part of the game-shield project -- see the PRD linked from the repo
root for full scope and threat model.

**This plugin does not make your build uncrackable.** It raises the cost of
casual and off-the-shelf reverse-engineering. Pair it with the game-shield CLI
packer (build-time obfuscation, not yet built -- see `MILESTONES.md`) for the
full layered approach in the PRD; this plugin alone covers the "runtime SDK"
layer, plus a pointer to Unreal's own asset-encryption feature.

## Install

Copy `GameShield/` into your project's `Plugins/` folder, then enable it in
Edit > Plugins.

## Quick start

1. Project Settings > Plugins > GameShield: leave `Policy` on `SoftDegrade`
   (the default) until you've measured your false-positive rate.
2. List the module(s) you want integrity-checked under `ProtectedModuleNames`.
   Keep this short -- it's an allow-list, not a blanket scan.
3. In a Blueprint or C++, get `UGameShieldSubsystem` from the `GameInstance`
   and bind `OnTamperDetected` to your own soft-degrade response.
4. For mesh/UV/texture protection, see [`ASSET_PROTECTION.md`](./ASSET_PROTECTION.md)
   -- Unreal already has the mechanism (pak encryption); this plugin just
   tracks whether you've turned it on.

## What's in here

| File | Purpose |
| --- | --- |
| `GameShieldSettings.h/.cpp` | Project Settings panel: what to check, how to respond |
| `GameShieldModule.h/.cpp` | Anti-debug checks on a randomized ticker interval |
| `GameShieldSubsystem.h/.cpp` | Game-code-facing delegate + module integrity check |
| `SecureSaveLibrary.h/.cpp` | HMAC-SHA1 signed save read/write (Blueprint-callable) |
| `ASSET_PROTECTION.md` | How to turn on Unreal's built-in pak encryption |

## Known limitations (read before relying on this)

- The integrity check trusts the first hash seen this session until it's
  wired to a build-time signed manifest (the game-shield CLI packer writes
  one once built). Until then it only catches tampering *after* launch.
- `SecureSaveLibrary` needs a real per-build key, not a literal in source.
- None of this defeats a cheat tool running with equal OS privilege as the
  game process, and there is no kernel-mode component in this plugin.
- Reverse-engineering difficulty today: low-to-moderate against a mid-skill
  attacker. These are well-known, unobfuscated techniques; real deterrence
  comes from combining this with the (not-yet-built) build-time obfuscation
  CLI and measuring against a red team, per PRD milestone M1.
