# game-shield — project guidance for Claude Code

Full PRD (source of truth for scope): https://claude.ai/code/artifact/f327271d-635a-47d4-8981-c69f2d6c9c99

## What this project is

A build-time + runtime toolkit that raises the cost and time of reverse-engineering
a PC game build. It is a **defensive security tool for developers to protect their
own shipped software** — not a cracking, piracy, or reverse-engineering tool, and
not a tool for attacking someone else's software. Keep README/docs language and
any generated code consistent with that framing.

## Explicit non-goals (do not silently expand scope)

- No claim of "uncrackable" anywhere in docs, code comments, or marketing copy.
- No kernel-mode (ring-0) driver in v1. If ever added, it is a separate, clearly
  disclosed, opt-in module with its own security review — raise this as a question
  to the user before writing any ring-0 code.
- No server-side/network-protocol protection in v1 — client build protection only.
- No bundled covert telemetry. Any telemetry is opt-in, anonymized, and documented.
- Platform/engine scope: Windows x64 and macOS (Apple silicon + Intel), Unity
  (Mono + IL2CPP) and Unreal Engine 5 (C++). The user explicitly added macOS
  support on 2026-10-12. Console, mobile, other engines, and native Linux runtime
  support remain outside scope.

## v1 architecture (see PRD "Architecture" section for the diagram)

```
Source build (Unity/UE5)
  → Build-time pipeline (obfuscator, packer, string encryption)   [cli/]
  → Protected binary
  → Runtime SDK (anti-debug, integrity checks, save/license validation) [runtime-sdk/]
  → optional opt-in telemetry (tamper signal only)
```

## Repo layout

- `cli/` — build-time pipeline: packer, obfuscator, string/constant encryption,
  per-build "polymorphism" (regenerated obfuscation layout per build).
- `runtime-sdk/` — small native library linked into the game: anti-debug/anti-dump
  checks, periodic integrity checksums, HMAC-signed save file format.
- `ci/` — CI integration (build-pipeline plugin), reference benchmark + red-team
  harness for measuring performance regression and crack-time deltas.
- `research/` — threat-model notes, reference attack corpus, survey of existing
  approaches (LLVM-based control-flow obfuscation, Steamworks DRM wrapper, etc.).
  Not shipped to users.
- `docs/` — developer-facing docs (integration guide, allow-list config, Steamworks
  integration, privacy-policy language for opt-in telemetry).

## Working agreements

- Every protected build must pass the performance regression benchmark (target:
  <2% FPS regression) and the false-positive integrity check (<0.1%) before being
  called "beta-ready" — see PRD Requirements N1/N3.
- Anti-debug/anti-tamper responses default to the conservative policy (log + soft
  degrade) unless the user explicitly asks for a stricter policy; false-positives
  that lock out legitimate players are a worse outcome than a missed detection.
- New "sensitive function" markings (control-flow obfuscation targets) go through
  an explicit allow-list file, never a blanket "obfuscate everything" default —
  blanket obfuscation is what causes the worst performance/bug risk (PRD Risks).
