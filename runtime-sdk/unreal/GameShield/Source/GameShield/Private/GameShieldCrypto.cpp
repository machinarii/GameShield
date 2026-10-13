#include "GameShieldCrypto.h"
#include "HAL/FileManager.h"
#include "HAL/PlatformFileManager.h"
#include "Misc/Base64.h"
#include "Misc/Guid.h"
#include "Misc/Paths.h"
#include "Serialization/Archive.h"
#if PLATFORM_WINDOWS
#include "Windows/AllowWindowsPlatformTypes.h"
#include <windows.h>
#include <bcrypt.h>
#include "Windows/HideWindowsPlatformTypes.h"
#elif PLATFORM_MAC
#include "Platform/Mac/GameShieldMac.h"
#include <CommonCrypto/CommonDigest.h>
#endif

namespace GameShieldCrypto
{
#if PLATFORM_WINDOWS
    struct FHash
    {
        BCRYPT_ALG_HANDLE Algorithm = nullptr;
        BCRYPT_HASH_HANDLE Handle = nullptr;
        FHash()
        {
            if (BCryptOpenAlgorithmProvider(&Algorithm, BCRYPT_SHA256_ALGORITHM, nullptr, 0) >= 0)
                BCryptCreateHash(Algorithm, &Handle, nullptr, 0, nullptr, 0, 0);
        }
        ~FHash() { if (Handle) BCryptDestroyHash(Handle); if (Algorithm) BCryptCloseAlgorithmProvider(Algorithm, 0); }
        bool Add(const uint8* Bytes, ULONG Count) { return Handle && BCryptHashData(Handle, const_cast<PUCHAR>(Bytes), Count, 0) >= 0; }
        bool Finish(TArray<uint8>& Out) { Out.SetNumUninitialized(32); return Handle && BCryptFinishHash(Handle, Out.GetData(), 32, 0) >= 0; }
    };
#elif PLATFORM_MAC
    struct FHash
    {
        CC_SHA256_CTX Context;
        bool bValid;
        FHash() : bValid(CC_SHA256_Init(&Context) != 0) {}
        bool Add(const uint8* Bytes, uint32 Count) { return bValid && CC_SHA256_Update(&Context, Bytes, Count) != 0; }
        bool Finish(TArray<uint8>& Out) { Out.SetNumUninitialized(32); return bValid && CC_SHA256_Final(Out.GetData(), &Context) != 0; }
    };
#endif

    bool Sha256(const TArray<uint8>& Bytes, TArray<uint8>& OutHash)
    {
#if PLATFORM_WINDOWS || PLATFORM_MAC
        FHash Hash;
        return Hash.Add(Bytes.GetData(), Bytes.Num()) && Hash.Finish(OutHash);
#else
        return false;
#endif
    }

    bool HashFile(const FString& Path, FString& OutBase64)
    {
#if PLATFORM_WINDOWS || PLATFORM_MAC
        TUniquePtr<FArchive> Reader(IFileManager::Get().CreateFileReader(*Path));
        if (!Reader) return false;
        FHash Hash;
        TArray<uint8> Buffer; Buffer.SetNumUninitialized(64 * 1024);
        int64 Remaining = Reader->TotalSize();
        while (Remaining > 0)
        {
            const int32 Count = static_cast<int32>(FMath::Min<int64>(Remaining, Buffer.Num()));
            Reader->Serialize(Buffer.GetData(), Count);
            if (Reader->IsError() || !Hash.Add(Buffer.GetData(), Count)) return false;
            Remaining -= Count;
        }
        TArray<uint8> Digest;
        if (!Hash.Finish(Digest)) return false;
        OutBase64 = FBase64::Encode(Digest);
        return true;
#else
        return false;
#endif
    }

    bool Verify(const TArray<uint8>& Bytes, const TArray<uint8>& Signature, const FString& Modulus, const FString& Exponent)
    {
#if PLATFORM_WINDOWS
        TArray<uint8> N, E, Digest;
        if (!FBase64::Decode(Modulus, N) || !FBase64::Decode(Exponent, E) || N.Num() < 256 || N.Num() > 512 || E.Num() < 1 || E.Num() > 4 || Signature.Num() != N.Num() || !Sha256(Bytes, Digest)) return false;
        BCRYPT_RSAKEY_BLOB Header = {};
        Header.Magic = BCRYPT_RSAPUBLIC_MAGIC; Header.BitLength = N.Num() * 8;
        Header.cbPublicExp = E.Num(); Header.cbModulus = N.Num();
        TArray<uint8> Blob;
        Blob.Append(reinterpret_cast<const uint8*>(&Header), sizeof(Header)); Blob.Append(E); Blob.Append(N);
        BCRYPT_ALG_HANDLE Algorithm = nullptr; BCRYPT_KEY_HANDLE Key = nullptr;
        bool Verified = false;
        if (BCryptOpenAlgorithmProvider(&Algorithm, BCRYPT_RSA_ALGORITHM, nullptr, 0) >= 0 &&
            BCryptImportKeyPair(Algorithm, nullptr, BCRYPT_RSAPUBLIC_BLOB, &Key, Blob.GetData(), Blob.Num(), 0) >= 0)
        {
            BCRYPT_PKCS1_PADDING_INFO Padding = { BCRYPT_SHA256_ALGORITHM };
            Verified = BCryptVerifySignature(Key, &Padding, Digest.GetData(), Digest.Num(), const_cast<PUCHAR>(Signature.GetData()), Signature.Num(), BCRYPT_PAD_PKCS1) >= 0;
        }
        if (Key) BCryptDestroyKey(Key);
        if (Algorithm) BCryptCloseAlgorithmProvider(Algorithm, 0);
        return Verified;
#elif PLATFORM_MAC
        TArray<uint8> N, E;
        if (!FBase64::Decode(Modulus, N) || !FBase64::Decode(Exponent, E)) return false;
        return gameshield_verify_manifest(Bytes.GetData(), Bytes.Num(), Signature.GetData(), Signature.Num(),
            N.GetData(), N.Num(), E.GetData(), E.Num()) == 1;
#else
        return false;
#endif
    }

    bool ReadBounded(const FString& Path, int64 Maximum, TArray<uint8>& Out)
    {
        Out.Reset();
        TUniquePtr<FArchive> Reader(IFileManager::Get().CreateFileReader(*Path));
        if (!Reader || Reader->TotalSize() < 0 || Reader->TotalSize() > Maximum || Reader->TotalSize() > MAX_int32) return false;
        Out.SetNumUninitialized(static_cast<int32>(Reader->TotalSize()));
        Reader->Serialize(Out.GetData(), Out.Num());
        if (Reader->IsError()) { Out.Reset(); return false; }
        return true;
    }

    bool WriteAtomic(const FString& Path, const TArray<uint8>& Bytes)
    {
#if PLATFORM_WINDOWS || PLATFORM_MAC
        const FString Destination = FPaths::ConvertRelativePathToFull(Path);
        const FString Temporary = Destination + TEXT(".") + FGuid::NewGuid().ToString(EGuidFormats::Digits) + TEXT(".tmp");
        IPlatformFile& Files = FPlatformFileManager::Get().GetPlatformFile();
        bool Written = false;
        {
            TUniquePtr<IFileHandle> Writer(Files.OpenWrite(*Temporary));
            Written = Writer && Writer->Write(Bytes.GetData(), Bytes.Num()) && Writer->Flush(true);
        }
        bool Replaced = false;
        if (Written)
        {
#if PLATFORM_WINDOWS
            if (Files.FileExists(*Destination)) Replaced = ::ReplaceFileW(*Destination, *Temporary, nullptr, 0, nullptr, nullptr) != 0;
            else Replaced = ::MoveFileExW(*Temporary, *Destination, MOVEFILE_WRITE_THROUGH) != 0;
#else
            Replaced = gameshield_atomic_replace(TCHAR_TO_UTF8(*Temporary), TCHAR_TO_UTF8(*Destination)) == 1;
#endif
        }
        Files.DeleteFile(*Temporary);
        return Replaced;
#else
        return false;
#endif
    }

    bool Resolve(const FString& Root, const FString& Relative, FString& OutPath)
    {
        if (Relative.IsEmpty() || !FPaths::IsRelative(Relative) || Relative.Contains(TEXT("\\")) || Relative.Contains(TEXT(":"))) return false;
        TArray<FString> Parts; Relative.ParseIntoArray(Parts, TEXT("/"), false);
        FString Path = FPaths::ConvertRelativePathToFull(Root);
#if PLATFORM_WINDOWS
        const DWORD RootAttributes = ::GetFileAttributesW(*Path);
        if (RootAttributes != INVALID_FILE_ATTRIBUTES && (RootAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) return false;
#elif PLATFORM_MAC
        if (gameshield_path_is_link(TCHAR_TO_UTF8(*Path)) != 0) return false;
#endif
        for (const FString& Part : Parts)
        {
            if (Part.IsEmpty() || Part == TEXT(".") || Part == TEXT("..") || Part.TrimStartAndEnd().IsEmpty()) return false;
            Path = FPaths::Combine(Path, Part);
#if PLATFORM_WINDOWS
            const DWORD Attributes = ::GetFileAttributesW(*Path);
            if (Attributes != INVALID_FILE_ATTRIBUTES && (Attributes & FILE_ATTRIBUTE_REPARSE_POINT)) return false;
#elif PLATFORM_MAC
            if (gameshield_path_is_link(TCHAR_TO_UTF8(*Path)) != 0) return false;
#endif
        }
        OutPath = Path; return true;
    }
}
