# Build and validation

The default GitHub workflow runs on Ubuntu, Windows, and macOS with .NET 8 and Python 3.12. It compiles the Unity runtime sources against a small host facade, executes failure and crypto checks, tests the build-support CLI, and compiles the Windows P/Invoke branch. OpenSSL independently verifies the CLI's RSA signatures and AES-CTR ciphertext.

```sh
dotnet run --project ci/standalone/GameShield.Checks.csproj -c Release
python ci/test_tool.py
```

The macOS job also builds a universal native library, checks Apple Security verification and debugger/file APIs, and uploads the library as an artifact.

The source harness covers known-answer HMAC vectors, interrupted writes, save limits, signed-manifest failures, path validation, bundle authentication, response policy, and the coroutine's real-time wait. Its Unity facade substitutes engine APIs only. It does not establish engine serialization, actual coroutine scheduling, native Windows debugger behavior, or IL2CPP compatibility.

## Engine checks

On a Windows machine with Unity and Unreal installed:

```powershell
./ci/build-engines.ps1 -UnityEditor 'C:/Unity/Editor/Unity.exe' -UnrealRoot 'C:/Unreal/UE_5.4'
```

The script creates a temporary Unity test project, installs the local package and Unity Test Framework, runs EditMode tests, and builds the Unreal plugin through RunUAT. It fails if Unity produces no test results or the Unreal build fails. Test output stays in the temporary directory printed by the script.

To run Unreal automation too, supply `-UnrealTestProject C:/Tests/GameShieldHost.uproject`. That host must already contain and compile the current plugin. The script checks the exported automation report and fails if no tests ran. The script does not overwrite an existing host project.

The optional GitHub engine job requires repository variable `GAMESHIELD_ENGINE_CI=true` and a self-hosted Windows runner labelled `gameshield-engines`. Configure `UNITY_EDITOR_PATH`, `UNREAL_ENGINE_ROOT`, and optionally `GAMESHIELD_UNREAL_TEST_PROJECT` on that runner. Engine jobs remain skipped until this licensed runner is configured.

## Release evidence

Use [the red-team protocol](../research/red-team-checklist.md) against packaged builds on native Windows. Measure false positives and frame-time spikes as well as average FPS. Model fuzz results and host-facade checks do not satisfy the milestone performance or false-positive exit criteria.

The Python fuzz script is a separate algorithm-model check. It uses stable profile seeds; it does not execute the plugin implementations. Running it replaces `research/simulated-binaries/results.json`, so preserve dated results separately for regression history.

## Mac builds

```sh
./ci/build-native-macos.sh
GAMESHIELD_NATIVE_LIBRARY="$PWD/runtime-sdk/unity/com.gameshield.runtime/Runtime/Plugins/macOS/libgameshield_native.dylib" \
  dotnet run --project ci/macos-native/Checks.csproj -c Release
./ci/build-engines-macos.sh --unity /path/to/Unity.app/Contents/MacOS/Unity --unreal /path/to/UE_5.x
```

The native library builds with Xcode Command Line Tools for arm64 and x86_64. Native checks exercise the same C++ implementation used by Unreal plus Unity's P/Invoke bridge. The detached debugger control is covered; a successful real debugger attach must still be recorded separately. Mac engine builds need installed editors, and notarization needs a validated release signing workflow.
