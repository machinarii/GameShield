#pragma once
#include "CoreMinimal.h"

namespace GameShieldCrypto
{
    bool Sha256(const TArray<uint8>& Bytes, TArray<uint8>& OutHash);
    bool HashFile(const FString& Path, FString& OutBase64);
    bool Verify(const TArray<uint8>& Bytes, const TArray<uint8>& Signature, const FString& Modulus, const FString& Exponent);
    bool ReadBounded(const FString& Path, int64 Maximum, TArray<uint8>& Out);
    bool WriteAtomic(const FString& Path, const TArray<uint8>& Bytes);
    bool Resolve(const FString& Root, const FString& Relative, FString& OutPath);
}
