# Milestones

Mirrors the PRD's Milestones table. Check items off as they land; don't start a
milestone's work until the prior one's exit criteria are met.

## M0 — Research & threat modeling (weeks 1–3)
- [ ] Reference attack corpus (sample unprotected builds + known crack techniques)
- [ ] Red-team baseline: time-to-first-crack on an unprotected reference build
- [ ] Survey of existing techniques (OLLVM-style control-flow obfuscation, commercial packers, Steamworks DRM wrapper)

## M1 — Unity pipeline MVP (weeks 4–9)
- [ ] CLI packer for Unity Mono builds
- [ ] String/constant encryption pass
- [ ] Anti-debug runtime SDK (Windows x64)
- [ ] Exit: packed build runs correctly, red-team crack time measurably increases

## M2 — Integrity & save protection (weeks 10–13)
- [ ] Runtime integrity checksums (randomized interval)
- [ ] HMAC-signed save file format
- [ ] Tamper-response policy (default: conservative, log + soft degrade)
- [ ] Exit: <0.1% false-positive rate on internal test matrix

## M3 — UE5 & IL2CPP support (weeks 14–20)
- [ ] Control-flow obfuscation pass for UE5 C++ (sensitive-function allow-list)
- [ ] IL rewriting for Unity IL2CPP
- [ ] Exit: both engines pass the M1 exit bar

## M4 — Closed beta (weeks 21–26)
- [ ] 3–5 pilot studios integrated
- [ ] Red-team re-test against beta builds
- [ ] Performance regression tuned to <2% FPS impact (PRD N1)

## M5 — GA (week 27+)
- [ ] Public CLI release + docs
- [ ] Steamworks DRM integration guide
- [ ] Opt-in telemetry privacy-policy language finalized
