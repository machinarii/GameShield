# Asset protection (mesh / UV / texture) -- Unreal

Unlike Unity, Unreal already ships a built-in mechanism for this: AES
pak-file encryption.

1. Project Settings > Packaging > "Use Pak File" (on), then set an encryption
   key under Project Settings > Packaging > Encryption (or via an
   `Encryption.ini` referenced with `-encryptionini` at cook time).
2. Cooked content (meshes, UVs, textures, everything in the pak) is then
   AES-encrypted at rest. A tool like UModel/UAssetGUI pointed at the `.pak`
   file sees ciphertext, not plaintext assets.
3. The `bPakEncryptionEnabledInProjectSettings` flag in `UGameShieldSettings`
   is a reminder checkbox only -- this plugin does not implement pak crypto
   itself (Unreal already does); the flag exists so a project lead can see at
   a glance, in one settings panel, whether this step was actually done.

Same caveat as the Unity side: this protects files on disk against static
extraction. It does not protect against dumping a running game's GPU/CPU
memory, where decrypted asset data exists while the game renders. Pair with
Unreal's additional options (e.g. encrypting only specific chunks, or using
the Pak signing feature to detect a modified pak) if you need more than the
baseline here.
