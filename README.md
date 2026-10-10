# game-shield

A layered anti-tamper / anti-reverse-engineering toolkit for PC game builds
(Windows x64, Unity + Unreal Engine 5). Build-time pipeline (packer, obfuscator,
string encryption) plus a small runtime SDK (anti-debug, integrity checks,
signed saves).

**Scope note:** this raises the cost and time of reverse-engineering a build —
it does not and cannot make a PC build unbreakable. See the PRD for the full
threat model and non-goals.

- PRD: https://claude.ai/code/artifact/f327271d-635a-47d4-8981-c69f2d6c9c99
- Project guidance for Claude Code: [CLAUDE.md](./CLAUDE.md)
- Milestone plan: [MILESTONES.md](./MILESTONES.md)

## Status

Pre-M0 (research & threat modeling). Nothing here yet builds or ships.

## Layout

| Path | Purpose |
| --- | --- |
| `cli/` | Build-time pipeline: packer, obfuscator, string/constant encryption |
| `runtime-sdk/` | Runtime library linked into the game: anti-debug, integrity checks, signed saves |
| `ci/` | CI plugin, benchmark + red-team harness |
| `research/` | Threat-model notes, attack corpus, technique survey (internal, not shipped) |
| `docs/` | Developer-facing integration docs |

## Runtime SDK plugins

- [`runtime-sdk/unity/`](./runtime-sdk/unity/com.gameshield.runtime) — Unity package (anti-debug, integrity check, signed saves, encrypted AssetBundle loader)
- [`runtime-sdk/unreal/`](./runtime-sdk/unreal/GameShield) — Unreal Engine 5 plugin (same checks, plus guidance on Unreal's built-in pak encryption for mesh/UV/texture protection)

Both are reference implementations of the runtime-SDK layer only (see PRD
Architecture). Reverse-engineering difficulty today is low-to-moderate against
a mid-skill attacker — these are well-known, unobfuscated techniques. Real
deterrence requires pairing this with the build-time CLI packer (obfuscation,
virtualization — not yet built, see M1/M3 below) and measuring against a red
team, not relying on the runtime SDK alone.
