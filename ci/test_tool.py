#!/usr/bin/env python3
"""Exercise the compiled CLI and independently verify output with OpenSSL/Python."""
import argparse
import base64
import hashlib
import hmac
import json
from pathlib import Path
import subprocess
import tempfile


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    repository = Path(__file__).resolve().parents[1]
    tool = repository / "tools/GameShield.Tool/bin/Release/net8.0/GameShield.Tool.dll"
    subprocess.run([args.dotnet, "build", str(repository / "tools/GameShield.Tool"), "-c", "Release", "--nologo"], check=True)
    count = 0

    def run(*arguments, success=True):
        result = subprocess.run([args.dotnet, str(tool), *map(str, arguments)], capture_output=True, text=True)
        assert (result.returncode == 0) == success, result.stderr
        return result

    with tempfile.TemporaryDirectory(prefix="gameshield-tool-") as directory:
        root = Path(directory)
        keys = root / "keys"
        build = root / "build"
        build.mkdir()
        run("keygen", "--out", keys)
        run("keygen", "--out", keys, success=False)
        count += 1
        public = json.loads((keys / "signing-public.json").read_text())
        assert len(base64.b64decode(public["modulusBase64"])) == 384
        artifact = build / "Game_Data" / "Managed" / "Assembly-CSharp.dll"
        artifact.parent.mkdir(parents=True)
        artifact.write_bytes(b"sample artifact for manifest validation")
        allow_list = root / "allow-list.json"
        allow_list.write_text(json.dumps(["Game_Data/Managed/Assembly-CSharp.dll"]))
        run("manifest", "--root", build, "--key", keys / "signing-private.pem", "--allow-list", allow_list)
        manifest = build / "gameshield-manifest.json"
        entry = json.loads(manifest.read_text())["files"][0]
        assert entry["sha256Base64"] == base64.b64encode(hashlib.sha256(artifact.read_bytes()).digest()).decode()
        public_pem = root / "public.pem"
        subprocess.run(["openssl", "rsa", "-in", str(keys / "signing-private.pem"), "-pubout", "-out", str(public_pem)], check=True, capture_output=True)
        verification = ["openssl", "dgst", "-sha256", "-verify", str(public_pem), "-signature", str(manifest) + ".sig", str(manifest)]
        subprocess.run(verification, check=True, capture_output=True)
        count += 1
        manifest.write_bytes(manifest.read_bytes() + b" ")
        assert subprocess.run(verification, capture_output=True).returncode != 0
        count += 1
        for paths in ([], ["../outside.dll"], ["Game_Data/Managed/Assembly-CSharp.dll"] * 2, ["missing.dll"]):
            allow_list.write_text(json.dumps(paths))
            run("manifest", "--root", build, "--key", keys / "signing-private.pem", "--allow-list", allow_list, success=False)
        count += 1
        plain = root / "plain.bundle"
        plain.write_bytes(bytes(range(256)) * 4 + b"partial block")
        encrypted = root / "encrypted.bundle"
        run("bundle", "--input", plain, "--output", encrypted, "--keys", keys / "bundle-keys.json")
        envelope = encrypted.read_bytes()
        bundle_keys = json.loads((keys / "bundle-keys.json").read_text())
        enc_key = base64.b64decode(bundle_keys["encryptionKeyBase64"])
        mac_key = base64.b64decode(bundle_keys["authenticationKeyBase64"])
        assert envelope[:4] == b"GSB1"
        assert int.from_bytes(envelope[20:28], "little") == len(plain.read_bytes())
        assert hmac.compare_digest(envelope[-32:], hmac.new(mac_key, envelope[:-32], hashlib.sha256).digest())
        decrypted = subprocess.run(["openssl", "enc", "-d", "-aes-256-ctr", "-K", enc_key.hex(), "-iv", envelope[4:20].hex()], input=envelope[28:-32], check=True, capture_output=True).stdout
        assert decrypted == plain.read_bytes()
        count += 1
        run("bundle", "--input", plain, "--output", encrypted, "--keys", keys / "bundle-keys.json")
        assert encrypted.read_bytes()[4:20] != envelope[4:20]
        run("bundle", "--input", plain, "--output", plain, "--keys", keys / "bundle-keys.json", success=False)
        count += 1
        run("unknown", success=False)
        run("keygen", "--out", root / "other", "--typo", "value", success=False)
        count += 1
    print(f"{count} CLI integration checks passed; manifest signatures and bundle ciphertext verified independently.")


if __name__ == "__main__":
    main()
