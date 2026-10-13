#include "SecureSaveLibrary.h"
#include "GameShieldCrypto.h"
#include "Misc/AutomationTest.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "Misc/Guid.h"
#include "HAL/FileManager.h"
#if WITH_DEV_AUTOMATION_TESTS && (PLATFORM_WINDOWS || PLATFORM_MAC)
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FGameShieldSaveFailureTest, "GameShield.SecureSave.FailureClearsOutput", EAutomationTestFlags::ApplicationContextMask | EAutomationTestFlags::ProductFilter)
bool FGameShieldSaveFailureTest::RunTest(const FString& Parameters)
{
    const FString Path = FPaths::Combine(FPaths::ProjectIntermediateDir(), FGuid::NewGuid().ToString() + TEXT(".sav"));
    TArray<uint8> Key; Key.Init(0x0b, 20);
    TArray<uint8> Payload; Payload.Add(7);
    TestTrue(TEXT("save succeeds"), USecureSaveLibrary::SaveSignedBytes(Path, Payload, Key));
    TArray<uint8> Result;
    TestTrue(TEXT("load succeeds"), USecureSaveLibrary::LoadVerifiedBytes(Path, Key, Result));
    TArray<uint8> Raw; Raw.Add(1); FFileHelper::SaveArrayToFile(Raw, *Path);
    TestFalse(TEXT("truncated save rejected"), USecureSaveLibrary::LoadVerifiedBytes(Path, Key, Result));
    TestEqual(TEXT("output cleared on failure"), Result.Num(), 0);
    Result.Add(9); IFileManager::Get().Delete(*Path);
    TestFalse(TEXT("missing save rejected"), USecureSaveLibrary::LoadVerifiedBytes(Path, Key, Result));
    TestEqual(TEXT("missing file clears old output"), Result.Num(), 0);
    TestFalse(TEXT("empty key rejected"), USecureSaveLibrary::SaveSignedBytes(Path, Payload, TArray<uint8>()));
    return true;
}
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FGameShieldHmacVectorTest, "GameShield.SecureSave.KnownAnswerAndReplacement", EAutomationTestFlags::ApplicationContextMask | EAutomationTestFlags::ProductFilter)
bool FGameShieldHmacVectorTest::RunTest(const FString& Parameters)
{
    const FString Path = FPaths::Combine(FPaths::ProjectIntermediateDir(), FGuid::NewGuid().ToString() + TEXT(".sav"));
    TArray<uint8> Key; Key.Init(0x0b, 20);
    const ANSICHAR* Message = "Hi There";
    TArray<uint8> Payload; Payload.Append(reinterpret_cast<const uint8*>(Message), 8);
    TestTrue(TEXT("save succeeds"), USecureSaveLibrary::SaveSignedBytes(Path, Payload, Key));
    TArray<uint8> Raw; FFileHelper::LoadFileToArray(Raw, *Path);
    FString Hex;
    for (int32 Index = 0; Index < FMath::Min(20, Raw.Num()); ++Index) Hex += FString::Printf(TEXT("%02x"), Raw[Index]);
    TestEqual(TEXT("RFC 2202 HMAC-SHA1 vector"), Hex, FString(TEXT("b617318655057264e28bc0b6fb378c8ef146be00")));
    Payload.Reset();
    TestTrue(TEXT("replace with empty payload"), USecureSaveLibrary::SaveSignedBytes(Path, Payload, Key));
    TArray<uint8> Result;
    TestTrue(TEXT("empty payload verifies"), USecureSaveLibrary::LoadVerifiedBytes(Path, Key, Result));
    TestEqual(TEXT("empty payload length"), Result.Num(), 0);
    IFileManager::Get().Delete(*Path); return true;
}
IMPLEMENT_SIMPLE_AUTOMATION_TEST(FGameShieldArtifactPathTest, "GameShield.Integrity.PathValidation", EAutomationTestFlags::ApplicationContextMask | EAutomationTestFlags::ProductFilter)
bool FGameShieldArtifactPathTest::RunTest(const FString& Parameters)
{
    FString Path;
    TestFalse(TEXT("traversal rejected"), GameShieldCrypto::Resolve(FPaths::ProjectDir(), TEXT("../escape"), Path));
    TestFalse(TEXT("drive path rejected"), GameShieldCrypto::Resolve(FPaths::ProjectDir(), TEXT("C:/escape"), Path));
    TestFalse(TEXT("backslashes rejected"), GameShieldCrypto::Resolve(FPaths::ProjectDir(), TEXT("a\\b"), Path));
    TestTrue(TEXT("explicit relative path accepted"), GameShieldCrypto::Resolve(FPaths::ProjectDir(), TEXT("Binaries/Win64/Game.exe"), Path));
    return true;
}
#endif
