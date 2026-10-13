# Threat model

GameShield protects developers' own Windows x64 and macOS builds. It targets casual static inspection, disk modification, save editing without possession of a key, and ordinary debugger attachment. The runtime components apply configurable responses to confirmed signals; diagnostic hints and configuration failures are reported for developers to handle conservatively.

Signed manifests authenticate expected artifact hashes using a build-system private key and a client public key. Authenticated bundles reject ciphertext modification before parsing. Saves authenticate bytes using a game-supplied symmetric key. These controls depend on the game invoking unmodified verification code with trusted configuration.

An attacker with the same OS privileges as the game can patch its checks, replace its trusted configuration, extract client-held keys, and read decrypted assets from memory. Anti-debug API checks are known techniques and can be evaded. On-disk checks cannot establish memory integrity. Valid signed saves can be replayed. Measure deterrence against packaged builds rather than inferring it from cryptographic unit tests.

The planned build pipeline adds obfuscation and packing, subject to the existing milestone gates and a sensitive-function allow-list. Those passes are not implemented. Kernel drivers, covert telemetry, server-side protocol protection, console/mobile support, and native Linux runtime support are outside the current scope. The .NET tools and host validation can run on other operating systems; the game runtime targets are Windows x64 and macOS arm64/x86_64.

Beta readiness requires the project's recorded native Windows red-team baseline, less than 2% FPS regression, and less than 0.1% false-positive integrity failures. None of those measurements has been established by the current source harness.
