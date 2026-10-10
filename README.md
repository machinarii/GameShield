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
