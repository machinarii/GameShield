# Performance and loading overhead

Measured on the macOS test host on October 12, 2026 (October 13 UTC), using the GameShield runtime at `d7c959f`. The benchmark compiles the actual Unity C# runtime sources and calls the actual macOS native debugger helper. Unity host APIs are substituted by the existing CI facade.

The results measure protection operations on a Mac Studio with an Apple M4 Max, 16 CPU cores, 128 GB RAM, macOS 26.6.2, and .NET 8.0.31 (SDK 8.0.425), in Release mode on arm64. No packaged game or engine was run. FPS, frame pacing, scene loading, Unity bundle parsing/decompression, Unreal packaging encryption, Mono, and IL2CPP performance remain unmeasured.

## Asset loading

Each row uses a generated, incompressible payload. Plain loading calls `File.ReadAllBytes`; protected loading calls `AuthenticatedBundle.ReadFile`, including file reading, envelope validation, HMAC-SHA256 authentication, and AES-256-CTR decryption. Both return the payload in a managed byte array. The reader's returned bytes were checked against the input before timing.

| Payload | Plain read median | Protected read median | Added time, paired median | Protected read p95 | Protected managed allocation |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 MiB | 0.112 ms | 3.066 ms | 2.958 ms | 4.454 ms | 2.01 MiB |
| 16 MiB | 1.023 ms | 43.036 ms | 41.963 ms | 45.075 ms | 32.01 MiB |
| 64 MiB | 5.666 ms | 161.137 ms | 155.468 ms | 174.943 ms | 128.01 MiB |

The protected reader takes about 2.4–2.9 ms per MiB on this machine. Its median process CPU time was 3.075, 43.517, and 161.067 ms respectively. Most of the protected loading time is CPU work under these cache conditions.

These are preparation times before Unity consumes the decrypted bytes. The baseline does not call Unity's `AssetBundle.LoadFromFile`, which can use different I/O and memory strategies. The protected path does not include `LoadFromMemory`, decompression, object creation, texture/GPU uploads, async scheduling, or the loader's final plaintext clearing. The measured difference therefore cannot predict total scene loading time.

The reader allocates both the envelope and plaintext arrays: approximately twice the payload size. These figures count total managed allocations per call, not peak RSS or live heap. Engine buffers and native allocations are excluded. Loading several large bundles together can increase memory pressure beyond a single operation.

## Recurring checks and saves

| Operation | Median wall time | p95 wall time | Median process CPU time | Managed allocation |
| --- | ---: | ---: | ---: | ---: |
| Load and verify RSA-3072 manifest, one entry | 0.263 ms | 0.775 ms | 0.267 ms | 43.48 KiB |
| Hash and verify 1 MiB artifact | 0.538 ms | 0.899 ms | 0.558 ms | 6.55 KiB |
| Hash and verify 16 MiB artifact | 7.815 ms | 8.898 ms | 7.987 ms | 6.55 KiB |
| Hash and verify 64 MiB artifact | 30.737 ms | 33.732 ms | 30.879 ms | 6.55 KiB |
| Native debugger check, hints disabled | 0.0139 ms | 0.0262 ms | 0.0139 ms | 0 bytes |
| Atomic plain save write, 1 MiB | 4.652 ms | 5.512 ms | 0.642 ms | 1.34 KiB |
| Signed atomic save write, 1 MiB | 5.386 ms | 5.880 ms | 1.054 ms | 6.09 KiB |
| Plain save read, 1 MiB | 0.091 ms | 0.223 ms | 0.096 ms | 1.00 MiB |
| Verified save read, 1 MiB | 0.469 ms | 0.884 ms | 0.471 ms | 2.01 MiB |

Save writing compares the same flushed temporary-file/atomic-replacement policy with and without HMAC. The paired median added time was 0.624 ms for writing and 0.372 ms for reading. A simple non-flushed write would be a different baseline. Save contents were verified before the read benchmark; every protected read also had to return success and the expected length.

Debugger measurements use 31 batches of 1,000 calls; the table divides each batch by 1,000. The p95 describes batch-average cost, not the tail latency of individual calls. Every call had to return `Clean`. Timing and window hints were disabled. No debugger was attached.

## What this means for a game

The synchronous bundle loader performs the measured preparation work on its caller. A 64 MiB load took about 161 ms here; performing that work on the gameplay thread could visibly interrupt rendering. Even the 16 MiB preparation exceeded a 60 Hz frame's 16.67 ms budget. This is a comparison of operation time with a frame budget, not an observed FPS result.

Use `LoadAuthenticatedAsync` from the Unity main thread and preload assets before they are needed. Its file reading, authentication, and decryption run in a worker. Unity parsing, continuation work, and memory pressure can still affect frames; this benchmark did not test that scheduling path. Avoid starting several large loads at once until profiling the game's memory use.

The manager already schedules integrity hashing in a worker at configured intervals (20–45 seconds by default). For one 64 MiB artifact, the measured 30.879 ms of CPU time corresponds arithmetically to 0.07–0.15% of one core averaged over a 45–20 second interval. This estimate assumes similar cached-file performance, one scan per interval, and no other protected files. It does not measure gameplay contention or average utilization of the entire machine. A scan still reads the complete artifact, and larger allow-lists, cold storage, and contention can increase its cost.

The default native debugger query was small in this test. Signed-save writes were dominated by the shared atomic flush policy; benchmark the game's actual save size and storage device before deciding when to save.

The bundle reader's per-16-byte AES transform loop is a candidate for optimization. A follow-up change could process several counter blocks per transform, then repeat correctness and performance checks. No runtime optimization was made as part of this report.

## Method and limits

- 31 observations per operation after three warm-up calls; paired baselines use a seeded randomized execution order. Added time is the median of the 31 within-pair differences, so it need not equal the difference of the two medians.
- p95 is the nearest-rank 30th observation out of 31. It is a sample statistic, not a confidence interval or a production latency guarantee.
- Files are created and warmed before timing. The OS cache is not purged. Cold launches, first-use JIT, slow drives, mobile devices, Intel Macs, Windows, and lower-spec hardware are unmeasured.
- Full GC runs outside each measured observation to reduce carry-over garbage. Collections occurring inside an operation are included. This isolates operations and does not simulate sustained game allocations or GC pauses.
- Wall time uses `Stopwatch`; CPU time uses process-wide `TotalProcessorTime`, which can include runtime threads and is quantized. Allocation counts cover the current managed thread only. This is one process run on a shared host, with no claim that other activity was absent.
- Random data prevents a compressibility advantage. These payloads are not Unity bundles, and their byte-level costs exclude engine parsing. The manifest fixture has one entry; verification of large manifests was not measured.
- Temporary fixtures and generated keys are deleted after the run. No private key is written to the report or results.

## Reproduce on macOS

From the repository root, with .NET 8 and Xcode Command Line Tools installed:

```sh
./ci/build-native-macos.sh
export GAMESHIELD_NATIVE_LIBRARY="$PWD/runtime-sdk/unity/com.gameshield.runtime/Runtime/Plugins/macOS/libgameshield_native.dylib"
export GAMESHIELD_SOURCE_COMMIT="$(git rev-parse HEAD)"
dotnet run --project research/performance/GameShield.Performance.csproj \
  -c Release -- research/performance/results-macos-arm64.json
```

The harness refuses to run if the native helper is missing or the initial debugger check is not clean. It checks decrypted payload equality, manifest signatures, every integrity scan, save recovery, and debugger status. The completed run exited successfully.

[Raw observations and environment](results-macos-arm64.json) · [Benchmark source](Program.cs)

To measure game performance next, compare protected and unprotected builds of the same owned game on the same hardware. Record time to first interactive frame, representative scene loads, frame-time median/p95/p99 during asset streaming and integrity scans, peak memory, and repeated warm/cold launches. Run the shipping engine backend and release configuration; measure both synchronous and asynchronous integration. Those results are required before stating an FPS impact or a percentage increase in total loading time.
