#!/usr/bin/env python3
"""Audit actual extraction tools with valid controls, encrypted files, and recovered plaintext.

An audit completing successfully does not mean every extraction technique is blocked.
IL2CPP restoration is expected to succeed until a code-protection pipeline exists.
"""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import socket
import subprocess
import time
import urllib.parse
import urllib.request

REPOSITORY = Path(__file__).resolve().parents[2]
UNITYPY_COMMIT = "417d59522a998fdee9a9c2b29fe35f3063222457"
CPP_FIXTURE_COMMIT = "b5ad444b82267cb1e4b88b8b373c008105bdea52"
BUNDLE_URL = f"https://media.githubusercontent.com/media/K0lb3/UnityPy/{UNITYPY_COMMIT}/tests/samples/xinzexi_2_n_tex"
BUNDLE_SHA = "a9f6e6bba7110cce647ef752d66655d13ce5850b013a60d80d4e8b08953e02ea"


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def download(url, path, expected=None):
    with urllib.request.urlopen(url, timeout=120) as response:
        path.write_bytes(response.read())
    if expected and digest(path) != expected:
        raise RuntimeError("Fixture hash changed: " + url)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--assetripper", type=Path, required=True)
    parser.add_argument("--assetstudio-project", type=Path, required=True)
    parser.add_argument("--il2cpp-dumper", type=Path, required=True, help="Il2CppDumper.dll from v6.7.46")
    parser.add_argument("--cpp2il", type=Path, required=True, help="Cpp2IL.dll from 2022.0.7 (requires .NET 6 runtime)")
    parser.add_argument("--work", type=Path, default=Path(__file__).parent / "work" / datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ"))
    args = parser.parse_args()
    work = args.work.resolve()
    work.mkdir(parents=True, exist_ok=False)
    environment = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1")

    def execute(command, name, timeout=180, env=None):
        result = subprocess.run(list(map(str, command)), capture_output=True, text=True, timeout=timeout, env=env or environment)
        (work / (name + ".log")).write_text(result.stdout + result.stderr)
        if result.returncode:
            raise RuntimeError(f"{name} exited {result.returncode}; inspect its log")
        return result.stdout

    execute([args.dotnet, "build", REPOSITORY / "tools/GameShield.Tool", "-c", "Release", "--nologo"], "build-cli")
    execute([args.dotnet, "build", REPOSITORY / "research/tool-audit/AssetStudioProbe", "-c", "Release",
             "-p:AssetStudioProject=" + str(args.assetstudio_project.resolve()), "-p:TargetFrameworks=net8.0", "--nologo"], "build-assetstudio")
    tool = [args.dotnet, REPOSITORY / "tools/GameShield.Tool/bin/Release/net8.0/GameShield.Tool.dll"]
    probe = [args.dotnet, REPOSITORY / "research/tool-audit/AssetStudioProbe/bin/Release/net8.0/AssetStudioProbe.dll"]
    control, encrypted, recovered = (work / name for name in ("control.bundle", "protected.bundle", "recovered.bundle"))
    download(BUNDLE_URL, control, BUNDLE_SHA)
    execute(tool + ["keygen", "--out", work / "keys"], "keygen")
    execute(tool + ["bundle", "--input", control, "--output", encrypted, "--keys", work / "keys/bundle-keys.json"], "encrypt")
    execute(probe + ["decrypt", encrypted, work / "keys/bundle-keys.json", recovered], "decrypt")
    assert digest(recovered) == digest(control), "Runtime decryption changed fixture bytes"
    assetstudio = {}
    for name, path in (("control", control), ("protected", encrypted), ("recovered", recovered)):
        output = execute(probe + [path, work / ("assetstudio-" + name)], "assetstudio-" + name)
        assetstudio[name] = json.loads(output.strip().splitlines()[-1])
    assert assetstudio["control"]["meshes"] == 1 and assetstudio["control"]["textures"] == 1
    assert assetstudio["protected"]["meshes"] == 0 and assetstudio["protected"]["textures"] == 0
    assert assetstudio["recovered"] == assetstudio["control"]

    with socket.socket() as listener:
        listener.bind(("127.0.0.1", 0)); port = listener.getsockname()[1]
    log = (work / "assetripper.log").open("w")
    server = subprocess.Popen([str(args.assetripper.resolve()), "--headless", "--port", str(port), "--log-path", str(work / "assetripper-engine.log")],
                              stdout=log, stderr=subprocess.STDOUT, cwd=work)
    base = f"http://127.0.0.1:{port}"
    assetripper = {}
    try:
        deadline = time.monotonic() + 45
        while True:
            if server.poll() is not None: raise RuntimeError("AssetRipper failed to start; inspect log")
            try:
                urllib.request.urlopen(base, timeout=2).close(); break
            except OSError:
                if time.monotonic() > deadline: raise RuntimeError("AssetRipper startup timed out")
                time.sleep(0.2)

        def command(route, path=None):
            values = {} if path is None else {"Path": str(path)}
            request = urllib.request.Request(base + route, data=urllib.parse.urlencode(values).encode())
            with urllib.request.urlopen(request, timeout=180) as response: response.read()

        for name, path in (("control", control), ("protected", encrypted), ("recovered", recovered)):
            command("/Reset"); command("/LoadFile", path)
            output = work / ("assetripper-" + name)
            command("/Export/UnityProject", output)
            textures = list(output.rglob("*.png"))
            meshes = [item for item in output.rglob("*.asset") if "\nMesh:" in item.read_text()]
            assetripper[name] = {"meshes": len(meshes), "textures": len(textures)}
        assert assetripper["control"] == {"meshes": 1, "textures": 1}
        assert assetripper["protected"] == {"meshes": 0, "textures": 0}
        assert assetripper["recovered"] == assetripper["control"]
    finally:
        server.terminate()
        try: server.wait(timeout=10)
        except subprocess.TimeoutExpired: server.kill(); server.wait()
        log.close()

    binary_root = work / "il2cpp"
    binary_root.mkdir()
    download(f"https://raw.githubusercontent.com/SamboyCoding/Cpp2IL/{CPP_FIXTURE_COMMIT}/TestFiles/Simple_2019_4_34/GameAssembly.dll", binary_root / "GameAssembly.dll")
    download(f"https://raw.githubusercontent.com/SamboyCoding/Cpp2IL/{CPP_FIXTURE_COMMIT}/TestFiles/Simple_2019_4_34/Simple_2019_4_34_Data/il2cpp_data/Metadata/global-metadata.dat", binary_root / "global-metadata.dat")
    assert (binary_root / "GameAssembly.dll").read_bytes()[:2] == b"MZ"
    assert (binary_root / "global-metadata.dat").read_bytes()[:4] == b"\xaf\x1b\xb1\xfa"
    # Copy the tool to avoid changing the caller's RequireAnyKey setting.
    dumper = work / "dumper"
    shutil.copytree(args.il2cpp_dumper.resolve().parent, dumper)
    config = dumper / "config.json"
    settings = json.loads(config.read_text()); settings["RequireAnyKey"] = False; config.write_text(json.dumps(settings))
    il2cpp_results = {}
    for label in ("control", "signed"):
        if label == "signed":
            allow = work / "allow-list.json"; allow.write_text(json.dumps(["GameAssembly.dll", "global-metadata.dat"]))
            execute(tool + ["manifest", "--root", binary_root, "--key", work / "keys/signing-private.pem", "--allow-list", allow], "sign-manifest")
        dump_root = work / ("il2cppdumper-" + label); dump_root.mkdir()
        execute([args.dotnet, dumper / args.il2cpp_dumper.name, binary_root / "GameAssembly.dll", binary_root / "global-metadata.dat", dump_root], "il2cppdumper-" + label)
        cpp_root = work / ("cpp2il-" + label)
        execute([args.dotnet, args.cpp2il.resolve(), "--game-path", binary_root, "--force-binary-path", binary_root / "GameAssembly.dll",
                 "--force-metadata-path", binary_root / "global-metadata.dat", "--force-unity-version", "2019.4.34", "--skip-analysis",
                 "--disable-registration-prompts", "--output-root", cpp_root], "cpp2il-" + label)
        il2cpp_results[label] = {
            "dumper_dump_bytes": (dump_root / "dump.cs").stat().st_size,
            "dumper_dump_sha256": digest(dump_root / "dump.cs"),
            "dumper_assemblies": len(list((dump_root / "DummyDll").glob("*.dll"))),
            "cpp2il_assemblies": len(list(cpp_root.rglob("*.dll"))),
            "cpp2il_metadata_files": len(list(cpp_root.rglob("*_metadata.txt"))),
        }
    assert il2cpp_results["control"]["dumper_dump_bytes"] > 0
    assert il2cpp_results["control"]["cpp2il_assemblies"] > 0
    assert il2cpp_results["control"] == il2cpp_results["signed"], "Signing unexpectedly changed static analysis results"
    results = {
        "run_at_utc": datetime.now(timezone.utc).isoformat(), "platform": platform.platform(),
        "bundle_fixture": {"url": BUNDLE_URL, "sha256": digest(control), "bytes": control.stat().st_size, "unity_version": "2017.4.37f1"},
        "il2cpp_fixture": {"commit": CPP_FIXTURE_COMMIT, "unity_version": "2019.4.34f1", "binary_sha256": digest(binary_root / "GameAssembly.dll"), "metadata_sha256": digest(binary_root / "global-metadata.dat")},
        "tools": {"assetripper_sha256": digest(args.assetripper), "il2cppdumper_sha256": digest(args.il2cpp_dumper), "cpp2il_sha256": digest(args.cpp2il)},
        "assetripper": assetripper, "assetstudio": assetstudio, "il2cpp_restoration": il2cpp_results,
        "conclusion": {"encrypted_disk_assets": "no mesh or texture recovered in this fixture", "decrypted_assets": "recoverable", "signed_il2cpp_files": "metadata and assemblies remain recoverable", "live_injection": "not tested: requires an integrated running game"},
    }
    (work / "results.json").write_text(json.dumps(results, indent=2) + "\n")
    print(json.dumps(results, indent=2))
    print("Audit completed. This is a measured coverage report, not a universal protection pass.")
    print("Artifacts:", work)


if __name__ == "__main__":
    main()
