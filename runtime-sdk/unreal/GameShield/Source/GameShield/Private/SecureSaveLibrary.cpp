#include "SecureSaveLibrary.h"
#include "Misc/FileHelper.h"
#include "Misc/SecureHash.h"
#include "GameShieldCrypto.h"

static constexpr int32 ShaBlockSize = 64;
static constexpr int32 MacLength = 20; // SHA-1 output size

void USecureSaveLibrary::ComputeHmacSha1(const TArray<uint8>& Key, const TArray<uint8>& Message, uint8 OutMac[20])
{
    // Standard RFC 2104 HMAC construction over FSHA1, since Unreal doesn't ship
    // an HMAC helper directly. For new projects, prefer HMAC-SHA256 via your
    // platform's crypto library if available; SHA-1-based HMAC is still a sound
    // integrity check here (not used for anything requiring collision resistance).
    uint8 KeyBlock[ShaBlockSize] = {};
    if (Key.Num() > ShaBlockSize)
    {
        FSHAHash KeyHash;
        FSHA1::HashBuffer(Key.GetData(), Key.Num(), KeyHash.Hash);
        FMemory::Memcpy(KeyBlock, KeyHash.Hash, 20);
    }
    else
    {
        FMemory::Memcpy(KeyBlock, Key.GetData(), Key.Num());
    }

    uint8 InnerPad[ShaBlockSize], OuterPad[ShaBlockSize];
    for (int32 i = 0; i < ShaBlockSize; ++i)
    {
        InnerPad[i] = KeyBlock[i] ^ 0x36;
        OuterPad[i] = KeyBlock[i] ^ 0x5c;
    }

    TArray<uint8> InnerInput;
    InnerInput.Append(InnerPad, ShaBlockSize);
    InnerInput.Append(Message);

    FSHAHash InnerHash;
    FSHA1::HashBuffer(InnerInput.GetData(), InnerInput.Num(), InnerHash.Hash);

    TArray<uint8> OuterInput;
    OuterInput.Append(OuterPad, ShaBlockSize);
    OuterInput.Append(InnerHash.Hash, 20);

    FSHAHash FinalHash;
    FSHA1::HashBuffer(OuterInput.GetData(), OuterInput.Num(), FinalHash.Hash);
    FMemory::Memcpy(OutMac, FinalHash.Hash, MacLength);
}

bool USecureSaveLibrary::SaveSignedBytes(const FString& FilePath, const TArray<uint8>& Payload, const TArray<uint8>& Key)
{
    if (Key.Num() < 16 || Payload.Num() > 64 * 1024 * 1024) return false;
    uint8 Mac[MacLength];
    ComputeHmacSha1(Key, Payload, Mac);

    TArray<uint8> Out;
    Out.Append(Mac, MacLength);
    Out.Append(Payload);
    return GameShieldCrypto::WriteAtomic(FilePath, Out);
}

bool USecureSaveLibrary::LoadVerifiedBytes(const FString& FilePath, const TArray<uint8>& Key, TArray<uint8>& OutPayload)
{
    OutPayload.Reset();
    if (Key.Num() < 16) return false;
    TArray<uint8> Raw;
    if (!GameShieldCrypto::ReadBounded(FilePath, 64 * 1024 * 1024 + MacLength, Raw)) return false;
    if (Raw.Num() < MacLength) return false;

    TArray<uint8> StoredMac(Raw.GetData(), MacLength);
    TArray<uint8> Body(Raw.GetData() + MacLength, Raw.Num() - MacLength);

    uint8 ComputedMac[MacLength];
    ComputeHmacSha1(Key, Body, ComputedMac);

    uint8 Diff = 0;
    for (int32 i = 0; i < MacLength; ++i) Diff |= StoredMac[i] ^ ComputedMac[i];
    if (Diff != 0) return false;

    OutPayload = Body;
    return true;
}
