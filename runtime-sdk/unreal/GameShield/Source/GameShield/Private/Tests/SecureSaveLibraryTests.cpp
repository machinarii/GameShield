#include "SecureSaveLibrary.h"
#include "Misc/AutomationTest.h"
#include "Misc/FileHelper.h"
#include "HAL/PlatformFilemanager.h"
#include "Misc/Paths.h"
#include "Misc/Guid.h"

#if WITH_DEV_AUTOMATION_TESTS

// Same correctness bar as the Unity SecureSaveTests: round-trip must verify,
// any single-byte edit to the payload must fail, wrong key must fail. Run via
// Window > Developer Tools > Session Frontend > Automation, filter "GameShield".

namespace
{
    FString TempSavePath()
    {
        return FPaths::Combine(FPaths::ProjectIntermediateDir(), FString(TEXT("GameShieldTest-")) + FGuid::NewGuid().ToString(EGuidFormats::Digits) + TEXT(".sav"));
    }

    TArray<uint8> TestKey()
    {
        FString KeyStr = TEXT("test-key-not-for-production-use");
        TArray<uint8> Key;
        for (TCHAR C : KeyStr) Key.Add(static_cast<uint8>(C));
        return Key;
    }

    TArray<uint8> TestPayload()
    {
        FString PayloadStr = TEXT("{\"level\":12,\"gold\":450}");
        TArray<uint8> Payload;
        for (TCHAR C : PayloadStr) Payload.Add(static_cast<uint8>(C));
        return Payload;
    }

    void DeleteIfExists(const FString& Path)
    {
        if (FPaths::FileExists(Path))
        {
            IFileManager::Get().Delete(*Path);
        }
    }
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FGameShieldRoundTripTest, "GameShield.SecureSave.RoundTrip", EAutomationTestFlags::ApplicationContextMask | EAutomationTestFlags::ProductFilter)
bool FGameShieldRoundTripTest::RunTest(const FString& Parameters)
{
    const FString Path = TempSavePath();
    const TArray<uint8> Key = TestKey();
    const TArray<uint8> Payload = TestPayload();
    DeleteIfExists(Path);

    TestTrue("save succeeds", USecureSaveLibrary::SaveSignedBytes(Path, Payload, Key));

    TArray<uint8> Result;
    bool bVerified = USecureSaveLibrary::LoadVerifiedBytes(Path, Key, Result);

    TestTrue("an untouched signed file must verify", bVerified);
    TestEqual("payload round-trips unchanged", Result, Payload);

    DeleteIfExists(Path);
    return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FGameShieldTamperDetectionTest, "GameShield.SecureSave.TamperDetection", EAutomationTestFlags::ApplicationContextMask | EAutomationTestFlags::ProductFilter)
bool FGameShieldTamperDetectionTest::RunTest(const FString& Parameters)
{
    const FString Path = TempSavePath();
    const TArray<uint8> Key = TestKey();
    const TArray<uint8> Payload = TestPayload();
    DeleteIfExists(Path);

    USecureSaveLibrary::SaveSignedBytes(Path, Payload, Key);

    // Flip the last byte on disk, simulating a player editing the save file.
    TArray<uint8> Raw;
    FFileHelper::LoadFileToArray(Raw, *Path);
    Raw.Last() ^= 0xFF;
    FFileHelper::SaveArrayToFile(Raw, *Path);

    TArray<uint8> Result;
    bool bVerified = USecureSaveLibrary::LoadVerifiedBytes(Path, Key, Result);

    TestFalse("a single-byte edit to the payload must fail verification", bVerified);

    DeleteIfExists(Path);
    return true;
}

IMPLEMENT_SIMPLE_AUTOMATION_TEST(FGameShieldWrongKeyTest, "GameShield.SecureSave.WrongKeyFails", EAutomationTestFlags::ApplicationContextMask | EAutomationTestFlags::ProductFilter)
bool FGameShieldWrongKeyTest::RunTest(const FString& Parameters)
{
    const FString Path = TempSavePath();
    const TArray<uint8> Key = TestKey();
    const TArray<uint8> Payload = TestPayload();
    DeleteIfExists(Path);

    USecureSaveLibrary::SaveSignedBytes(Path, Payload, Key);

    TArray<uint8> WrongKey;
    FString WrongKeyStr = TEXT("a-completely-different-key-value");
    for (TCHAR C : WrongKeyStr) WrongKey.Add(static_cast<uint8>(C));

    TArray<uint8> Result;
    bool bVerified = USecureSaveLibrary::LoadVerifiedBytes(Path, WrongKey, Result);

    TestFalse("verifying with the wrong key must fail, not silently succeed", bVerified);

    DeleteIfExists(Path);
    return true;
}

#endif // WITH_DEV_AUTOMATION_TESTS
