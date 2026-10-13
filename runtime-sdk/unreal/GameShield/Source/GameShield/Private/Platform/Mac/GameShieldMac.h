#pragma once
#if defined(__APPLE__)
#include <stddef.h>
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif
#define GAMESHIELD_NATIVE_API __attribute__((visibility("default")))
GAMESHIELD_NATIVE_API int gameshield_debugger_attached(void);
GAMESHIELD_NATIVE_API int gameshield_sha256(const uint8_t* data, size_t length, uint8_t output[32]);
GAMESHIELD_NATIVE_API int gameshield_verify_manifest(const uint8_t* data, size_t length,
    const uint8_t* signature, size_t signature_length, const uint8_t* modulus, size_t modulus_length,
    const uint8_t* exponent, size_t exponent_length);
GAMESHIELD_NATIVE_API int gameshield_atomic_replace(const char* temporary, const char* destination);
GAMESHIELD_NATIVE_API int gameshield_path_is_link(const char* path);
#ifdef __cplusplus
}
#endif
#endif
