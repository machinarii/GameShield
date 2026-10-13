# Protection formats and migration

## Signed manifests

`gameshield-manifest.json` is UTF-8 JSON without a byte-order mark:

```json
{"version":1,"files":[{"fileName":"Game_Data/Managed/Assembly-CSharp.dll","sha256Base64":"BASE64_SHA256_DIGEST"}]}
```

The adjacent `.sig` file contains an RSA PKCS#1 v1.5 SHA-256 signature of the exact JSON bytes. Reformatting the JSON invalidates its signature. Supported RSA modulus sizes are 2048–4096 bits; the CLI generates 3072-bit keys. Runtime configuration holds base64 unsigned big-endian modulus and exponent values from `signing-public.json`. Keep the private signing key outside the packaged build. Do not load the trusted public key from an unverified file beside the manifest.

Paths are relative to the chosen build root and use forward slashes. Absolute paths, drive paths, empty components, `.`/`..`, duplicate case-insensitive paths, and linked artifacts are rejected. Each configured protected path must appear in the signed manifest. Missing or unreadable artifacts report an explicit status without automatic gameplay punishment. A verified hash mismatch is eligible for the configured response.

Unity automatically loads the manifest at startup; its build root is the parent of `Application.dataPath` on Windows and the directory containing the `.app` on macOS. Unreal uses `FPaths::ProjectDir()` on Windows and the app parent on macOS by default; set `IntegrityRootDirectory` to match the root used when generating the manifest if the package layout differs. Hashes describe on-disk files. Reading or patching process memory is a separate threat.

Manifest absence never silently enables a trusted baseline. `allowDiagnosticSessionBaseline` / `bAllowDiagnosticSessionBaseline` explicitly enable a first-seen diagnostic baseline; its detections do not invoke gameplay responses.

## Saves

The existing save formats remain compatible: Unity stores a 32-byte HMAC-SHA256 followed by payload; Unreal stores a 20-byte HMAC-SHA1 followed by payload. Both now require keys of at least 16 bytes and default to a 64 MiB payload limit. Reads clear output on failure. Writes flush a sibling temporary file before replacing the destination, preserving the original if writing the temporary file fails. Filesystem and hardware failures during replacement still require recovery planning.

Use a persistent key across game updates unless you implement migration. There is no version/key identifier in the legacy format, so changing the key makes existing saves fail verification. Use a dedicated save key, distinct from manifest and bundle keys. HMAC does not encrypt payloads, prevent replay of an older valid save, or prevent forging after extraction of a client-held key. A future versioned save envelope needs an explicit migration policy.

## Authenticated Unity bundles

The `GSB1` envelope is:

| Offset | Length | Field |
| --- | --- | --- |
| 0 | 4 | ASCII `GSB1` |
| 4 | 16 | Random AES-CTR initial counter |
| 20 | 8 | Unsigned little-endian ciphertext length |
| 28 | Variable | AES-256-CTR ciphertext |
| End − 32 | 32 | HMAC-SHA256 of every preceding byte |

CTR increments the full 128-bit counter in big-endian order. The encryption key is 32 bytes; the independent authentication key must be at least 16 bytes. The CLI generates both as independent random 32-byte keys and uses a fresh random counter for each bundle. The loader checks bounds, envelope lengths, and authentication before decrypting or passing bytes to Unity. The default plaintext limit is 256 MiB. Loading still allocates ciphertext and plaintext buffers; measure peak memory for large bundles.

Raw AES-CTR files from the old loader require re-encryption into `GSB1`. `LoadEncrypted(path, key, iv)` is obsolete and rejects the unauthenticated format. Use `LoadAuthenticated` or `LoadAuthenticatedAsync`. Call the async method on Unity's main thread so the engine load resumes there. The Addressables integration is not automatic; provide an appropriate custom provider if using Addressables.

## Configuration changes from 0.1

`protectedAssemblyNames` and `ProtectedModuleNames` retain their field names but now contain full build-relative paths, rather than assembly/module base names. Update existing config assets and INI files. Timing and exact window-title hints are optional diagnostics and cannot cause degradation or termination. Editor checks are off by default. The telemetry flags remain reserved; no telemetry is sent.
