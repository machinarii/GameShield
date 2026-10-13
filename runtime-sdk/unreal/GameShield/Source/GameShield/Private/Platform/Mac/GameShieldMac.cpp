// Shared by the Unreal plugin and the Unity macOS native library.
#if defined(__APPLE__)
#include "GameShieldMac.h"
#include <CommonCrypto/CommonDigest.h>
#include <CoreFoundation/CoreFoundation.h>
#include <Security/Security.h>
#include <sys/types.h>
#include <sys/sysctl.h>
#include <sys/proc.h>
#include <sys/stat.h>
#include <unistd.h>
#include <errno.h>
#include <stdio.h>
#include <string.h>
#include <vector>

int gameshield_debugger_attached(void)
{
    struct kinfo_proc info;
    memset(&info, 0, sizeof(info));
    int query[4] = { CTL_KERN, KERN_PROC, KERN_PROC_PID, getpid() };
    size_t length = sizeof(info);
    if (sysctl(query, 4, &info, &length, nullptr, 0) != 0 || length != sizeof(info)) return -1;
    return (info.kp_proc.p_flag & P_TRACED) ? 1 : 0;
}

int gameshield_sha256(const uint8_t* data, size_t length, uint8_t output[32])
{
    if ((!data && length) || !output) return 0;
    CC_SHA256_CTX context;
    if (!CC_SHA256_Init(&context)) return 0;
    while (length)
    {
        const CC_LONG count = length > UINT32_MAX ? UINT32_MAX : static_cast<CC_LONG>(length);
        if (!CC_SHA256_Update(&context, data, count)) return 0;
        data += count; length -= count;
    }
    return CC_SHA256_Final(output, &context) ? 1 : 0;
}

static void DerLength(std::vector<uint8_t>& bytes, size_t length)
{
    if (length < 128) { bytes.push_back(static_cast<uint8_t>(length)); return; }
    uint8_t parts[sizeof(size_t)]; size_t count = 0;
    while (length) { parts[count++] = static_cast<uint8_t>(length); length >>= 8; }
    bytes.push_back(static_cast<uint8_t>(0x80 | count));
    while (count) bytes.push_back(parts[--count]);
}

static void DerInteger(std::vector<uint8_t>& bytes, const uint8_t* value, size_t length)
{
    bytes.push_back(0x02);
    const bool pad = (value[0] & 0x80) != 0;
    DerLength(bytes, length + (pad ? 1 : 0));
    if (pad) bytes.push_back(0);
    bytes.insert(bytes.end(), value, value + length);
}

int gameshield_verify_manifest(const uint8_t* data, size_t length,
    const uint8_t* signature, size_t signature_length, const uint8_t* modulus, size_t modulus_length,
    const uint8_t* exponent, size_t exponent_length)
{
    if (!data || !signature || !modulus || !exponent || length > 1024 * 1024 ||
        modulus_length < 256 || modulus_length > 512 || exponent_length < 1 || exponent_length > 4 ||
        signature_length != modulus_length) return 0;
    std::vector<uint8_t> integers, der;
    DerInteger(integers, modulus, modulus_length); DerInteger(integers, exponent, exponent_length);
    der.push_back(0x30); DerLength(der, integers.size()); der.insert(der.end(), integers.begin(), integers.end());
    CFDataRef encoded = CFDataCreate(kCFAllocatorDefault, der.data(), der.size());
    int bits = static_cast<int>(modulus_length * 8);
    CFNumberRef bitCount = CFNumberCreate(kCFAllocatorDefault, kCFNumberIntType, &bits);
    const void* names[] = { kSecAttrKeyType, kSecAttrKeyClass, kSecAttrKeySizeInBits };
    const void* values[] = { kSecAttrKeyTypeRSA, kSecAttrKeyClassPublic, bitCount };
    CFDictionaryRef attributes = CFDictionaryCreate(kCFAllocatorDefault, names, values, 3, &kCFTypeDictionaryKeyCallBacks, &kCFTypeDictionaryValueCallBacks);
    CFErrorRef error = nullptr;
    SecKeyRef key = SecKeyCreateWithData(encoded, attributes, &error);
    if (error) { CFRelease(error); error = nullptr; }
    int verified = 0;
    if (key)
    {
        CFDataRef message = CFDataCreate(kCFAllocatorDefault, data, length);
        CFDataRef sig = CFDataCreate(kCFAllocatorDefault, signature, signature_length);
        verified = SecKeyVerifySignature(key, kSecKeyAlgorithmRSASignatureMessagePKCS1v15SHA256, message, sig, &error) ? 1 : 0;
        if (error) CFRelease(error);
        CFRelease(sig); CFRelease(message); CFRelease(key);
    }
    CFRelease(attributes); CFRelease(bitCount); CFRelease(encoded);
    return verified;
}

int gameshield_atomic_replace(const char* temporary, const char* destination)
{
    return temporary && destination && rename(temporary, destination) == 0 ? 1 : 0;
}

int gameshield_path_is_link(const char* path)
{
    if (!path) return -1;
    struct stat info;
    if (lstat(path, &info) != 0) return errno == ENOENT ? 0 : -1;
    return S_ISLNK(info.st_mode) ? 1 : 0;
}
#endif
