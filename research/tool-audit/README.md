# Extraction-tool audit

The recorded run compares actual tools against valid plaintext controls and the current GameShield pipeline. It confirms static extraction resistance for one encrypted asset fixture, and confirms that manifest signing alone does not prevent IL2CPP restoration.

Run timestamp: 2026-10-13 UTC (2026-10-12 on the development host). Environment: Linux arm64. [Raw results and hashes](results/2026-10-13-linux-arm64/results.json) · [Tool logs](results/2026-10-13-linux-arm64).

## Results

| Tool | Control | GameShield output | Recovered plaintext |
| --- | --- | --- | --- |
| AssetRipper 2.0.0, official Linux arm64 release | 1 mesh and 1 PNG texture exported to a Unity project | 0 meshes and 0 textures exported | Both exported again |
| AssetStudio upstream `d158e864`, actual parser built for .NET 8 | 724 vertices, 1,086 indices; 2048 × 976 texture with 1,998,848 raw bytes | No assets parsed/recovered | Identical extracted counts and bytes |
| Il2CppDumper 6.7.46, .NET 6 release | 4,460,834-byte `dump.cs`; 43 dummy DLLs | Same dump hash and counts after manifest signing | Not applicable |
| Cpp2IL 2022.0.7, metadata/dummy-assembly mode | 42 assemblies; 2,288 metadata text files | Same counts after manifest signing | Not applicable |

The AssetStudio probe calls the upstream parser and exports its decoded vertex/index arrays and texture bytes. It does not exercise the Windows GUI or native FBX exporter. Cpp2IL was run with `--skip-analysis`; this measures metadata/assembly restoration rather than accuracy of recovered method bodies. No whole-game GameShield runtime was linked into these upstream fixtures; the tests evaluate the build-support pipeline's static effects.

The recovery control uses `AuthenticatedBundle.ReadFile` from the actual runtime source. Its output has the same SHA-256 as the original valid bundle. This is a controlled model of plaintext/key recovery; it is not a live process-memory dump. It establishes that plaintext recovery bypasses the asset-encryption layer.

## Inputs and tools

The bundle is the publicly distributed [UnityPy mesh/texture fixture](https://github.com/K0lb3/UnityPy/tree/417d59522a998fdee9a9c2b29fe35f3063222457/tests/samples), pinned to commit `417d5952`. It is a 634,283-byte UnityFS bundle from Unity 2017.4.37f1. Its SHA-256 is recorded and enforced by the audit script.

The IL2CPP binary and metadata are from [Cpp2IL's Simple_2019_4_34 test fixture](https://github.com/SamboyCoding/Cpp2IL/tree/b5ad444b82267cb1e4b88b8b373c008105bdea52/TestFiles/Simple_2019_4_34), pinned to commit `b5ad444b`. Their hashes are recorded. Downloaded fixtures, recovered assets/code, private test keys, and third-party binaries are not committed.

Tools came from [AssetRipper's 2.0.0 release](https://github.com/AssetRipper/AssetRipper/releases/tag/2.0.0), [AssetStudio upstream](https://github.com/Perfare/AssetStudio/tree/d158e864b556b5970709c2a52e47944d53aa98a2), [Il2CppDumper 6.7.46](https://github.com/Perfare/Il2CppDumper/releases/tag/v6.7.46), and [Cpp2IL 2022.0.7](https://github.com/SamboyCoding/Cpp2IL/tree/844e286b3858b31966af0e01bd0a5e22c864140f). The runner records tool binary hashes.

## Reproduce

Install .NET 8 SDK, the .NET 6 runtime for the legacy decompilers, Python 3.12+, and the appropriate native AssetRipper release. Clone the exact AssetStudio and Cpp2IL revisions above. Cpp2IL's original CLI project targets x64 and includes obsolete runtime identifiers; for an arm64 host, build its CLI for `net6.0`/`AnyCPU`, override `RuntimeIdentifiers=linux-arm64` or `osx-arm64`, and disable single-file publishing/trimming. No analysis code was changed. AssetStudio's parser is built by the probe with a .NET 8 target override.

```sh
python3 research/tool-audit/run.py \
  --dotnet /path/to/dotnet \
  --assetripper /path/to/AssetRipper.GUI.Free \
  --assetstudio-project /path/to/AssetStudio/AssetStudio/AssetStudio.csproj \
  --il2cpp-dumper /path/to/Il2CppDumper/Il2CppDumper.dll \
  --cpp2il /path/to/Cpp2IL/Cpp2IL/bin/Release/net6.0/Cpp2IL.dll
```

The runner downloads pinned controls, creates fresh test keys, encrypts/decrypts the bundle, drives AssetRipper's own local HTTP interface, invokes the AssetStudio parser, and runs both IL2CPP tools before and after manifest generation. It preserves logs and JSON in a new ignored work directory. A successful audit means its expected observations were reproduced; IL2CPP restoration succeeding is a documented gap, not a protection pass.

## Remaining requested tools

| Tools | Current test status | Needed to evaluate |
| --- | --- | --- |
| BepInEx, MelonLoader | Live injection untested; no loader-blocking mechanism is implemented | An owned Unity Mono/IL2CPP game with GameShield integrated, compatible loader builds, and a supported native host |
| RE-UE4SS | Live injection untested; no loader-blocking mechanism is implemented | An owned packaged UE5 game with GameShield integrated on Windows |
| Reloaded-II | Live injection untested; no loader-blocking mechanism is implemented | An owned native Windows x64 target and compatible plugin |
| Archipelago, MultiworldGG | Adapter-based integration untested; no network/framework blocking exists | A specific game adapter and an explicit expected mod policy |
| ValveResourceFormat | Outside current engine scope | Source 2 implementation and owned test assets |
| open-goal/jak-project, N64Recomp | Outside current platform/format scope | New protection designs for their formats and owned/legal fixtures |
| godot-mod-loader | Outside current engine scope | A Godot implementation and owned test game |

The workspace and the macOS test host have no installed Unity/Unreal editors or owned integrated game builds. Windows debugger attach, live loader injection, engine playback of bundles, and Mac app signing/notarization remain separate tests. The Mac native helper builds for both architectures and passes its own API checks on the macOS test host; LLDB attach was attempted but timed out and is not counted as a passed detection test.
