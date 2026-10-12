#!/usr/bin/env python3
"""
Fuzz-tests the signed-save tamper-detection ALGORITHM as each engine's plugin
implements it, since this container has no Unity/Unreal/engine runtime to
compile and run real binaries against. Two "simulated binaries," matching the
actual code shipped in runtime-sdk/:

  - unity_profile:  HMAC-SHA256 over payload; file format (mac || payload), as in SecureSave.cs
  - unreal_profile: HMAC-SHA1 via a manual RFC 2104 construction over
                     FSHA1, as in SecureSaveLibrary.cpp

This does NOT simulate anti-debug / window-scan checks -- those are
Windows-API-specific and are covered separately (see antidebug_probe.c,
tested under Wine). What this gives: a hard, repeatable, scriptable answer to
"does the signed-save construction actually catch tampering," run at
escalating trial counts as a real regression gate, not a one-off claim.
"""

import hashlib
import hmac
import os
import random
import sys
import json
from datetime import datetime, timezone

MAC_LEN_SHA256 = 32
MAC_LEN_SHA1 = 20


# ---------- Unity-equivalent: HMAC-SHA256, matches SecureSave.cs ----------
def unity_sign(payload: bytes, key: bytes) -> bytes:
    mac = hmac.new(key, payload, hashlib.sha256).digest()
    return mac + payload


def unity_verify(blob: bytes, key: bytes):
    if len(blob) < MAC_LEN_SHA256:
        return False, None
    mac, payload = blob[:MAC_LEN_SHA256], blob[MAC_LEN_SHA256:]
    expected = hmac.new(key, payload, hashlib.sha256).digest()
    if not hmac.compare_digest(mac, expected):
        return False, None
    return True, payload


# ---------- Unreal-equivalent: manual RFC 2104 HMAC-SHA1, matches
# SecureSaveLibrary.cpp's hand-rolled construction (UE has no built-in HMAC) ----------
def _sha1(b: bytes) -> bytes:
    return hashlib.sha1(b).digest()


def unreal_hmac_sha1(key: bytes, message: bytes) -> bytes:
    block_size = 64
    if len(key) > block_size:
        key = _sha1(key)
    key = key + b"\x00" * (block_size - len(key))
    inner_pad = bytes(b ^ 0x36 for b in key)
    outer_pad = bytes(b ^ 0x5C for b in key)
    inner_hash = _sha1(inner_pad + message)
    return _sha1(outer_pad + inner_hash)


def unreal_sign(payload: bytes, key: bytes) -> bytes:
    mac = unreal_hmac_sha1(key, payload)
    return mac + payload


def unreal_verify(blob: bytes, key: bytes):
    if len(blob) < MAC_LEN_SHA1:
        return False, None
    mac, payload = blob[:MAC_LEN_SHA1], blob[MAC_LEN_SHA1:]
    expected = unreal_hmac_sha1(key, payload)
    if not hmac.compare_digest(mac, expected):
        return False, None
    return True, payload


PROFILES = {
    "unity_profile": (unity_sign, unity_verify, MAC_LEN_SHA256),
    "unreal_profile": (unreal_sign, unreal_verify, MAC_LEN_SHA1),
}


def random_payload(rng: random.Random) -> bytes:
    size = rng.randint(0, 4096)
    return rng.randbytes(size)


def apply_mutation(blob: bytes, rng: random.Random, kind: str) -> bytes:
    b = bytearray(blob)
    if len(b) == 0:
        return bytes(b)
    if kind == "single_bit_flip":
        idx = rng.randrange(len(b))
        bit = 1 << rng.randrange(8)
        b[idx] ^= bit
    elif kind == "single_byte_flip":
        idx = rng.randrange(len(b))
        b[idx] ^= 0xFF
    elif kind == "truncate":
        cut = rng.randrange(1, len(b) + 1)
        return bytes(b[:cut])
    elif kind == "append_garbage":
        b.extend(rng.randbytes(rng.randint(1, 32)))
    elif kind == "byte_swap":
        if len(b) >= 2:
            i, j = rng.sample(range(len(b)), 2)
            b[i], b[j] = b[j], b[i]
    elif kind == "zero_region":
        start = rng.randrange(len(b))
        end = min(len(b), start + rng.randint(1, 16))
        for i in range(start, end):
            b[i] = 0
    return bytes(b)


MUTATION_KINDS = [
    "single_bit_flip", "single_byte_flip", "truncate",
    "append_garbage", "byte_swap", "zero_region",
]


def run_profile(profile_name: str, trials: int, seed: int):
    sign_fn, verify_fn, mac_len = PROFILES[profile_name]
    rng = random.Random(seed)

    results = {
        "profile": profile_name,
        "trials": trials,
        "seed": seed,
        "round_trip_failures": 0,
        "missed_tampers": [],
        "wrong_key_false_accepts": 0,
        "mutation_counts": {k: 0 for k in MUTATION_KINDS},
    }

    for i in range(trials):
        key = rng.randbytes(32)
        payload = random_payload(rng)
        blob = sign_fn(payload, key)

        ok, out = verify_fn(blob, key)
        if not ok or out != payload:
            results["round_trip_failures"] += 1
            continue

        wrong_key = bytearray(key)
        wrong_key[rng.randrange(len(wrong_key))] ^= 0xFF
        ok_wrong, _ = verify_fn(blob, bytes(wrong_key))
        if ok_wrong:
            results["wrong_key_false_accepts"] += 1

        for kind in MUTATION_KINDS:
            mutated = apply_mutation(blob, rng, kind)
            if mutated == blob:
                continue
            results["mutation_counts"][kind] += 1
            ok_mut, out_mut = verify_fn(mutated, key)
            if ok_mut:
                results["missed_tampers"].append({"trial": i, "mutation": kind})

    return results


def main():
    trial_schedule = [100, 1000, 10000]
    all_runs = []
    for generation, trials in enumerate(trial_schedule, start=1):
        for profile_name in PROFILES:
            res = run_profile(profile_name, trials, seed=1000 * generation + {"unity_profile": 82, "unreal_profile": 66}[profile_name])
            res["generation"] = generation
            total_mutations_tested = sum(res["mutation_counts"].values())
            caught = total_mutations_tested - len(res["missed_tampers"])
            res["total_mutations_tested"] = total_mutations_tested
            res["catch_rate"] = (caught / total_mutations_tested) if total_mutations_tested else None
            all_runs.append(res)
            print(json.dumps({
                "generation": generation,
                "profile": profile_name,
                "trials": trials,
                "round_trip_failures": res["round_trip_failures"],
                "wrong_key_false_accepts": res["wrong_key_false_accepts"],
                "total_mutations_tested": total_mutations_tested,
                "missed_tampers": len(res["missed_tampers"]),
                "catch_rate": res["catch_rate"],
            }))

    out_path = os.path.join(os.path.dirname(__file__), "results.json")
    with open(out_path, "w") as f:
        json.dump({
            "run_at_utc": datetime.now(timezone.utc).isoformat(),
            "runs": all_runs,
        }, f, indent=2)
    print(f"\nWrote full results to {out_path}")

    any_failures = any(
        r["round_trip_failures"] > 0 or r["wrong_key_false_accepts"] > 0 or r["missed_tampers"]
        for r in all_runs
    )
    sys.exit(1 if any_failures else 0)


if __name__ == "__main__":
    main()
