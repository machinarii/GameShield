#include "GameShieldSubsystem.h"
#include "GameShieldSettings.h"
#include "Misc/SecureHash.h"
#include "HAL/PlatformProcess.h"
#include "Misc/Paths.h"
#include "Misc/FileHelper.h"

bool UGameShieldSubsystem::RunIntegrityCheck(FString& OutReason)
{
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();
    if (!Settings->bEnableIntegrityCheck) return false;

    for (const FString& ModuleBaseName : Settings->ProtectedModuleNames)
    {
        const FString ModulePath = FPlatformProcess::ExecutablePath(); // v1: check the main exe; extend to per-module paths as needed
        if (!FPaths::FileExists(ModulePath)) continue;

        TArray<uint8> Bytes;
        if (!FFileHelper::LoadFileToArray(Bytes, *ModulePath)) continue;

        FSHAHash Hash;
        FSHA1::HashBuffer(Bytes.GetData(), Bytes.Num(), Hash.Hash);
        const FString HashString = Hash.ToString();

        if (!Baseline.Contains(ModuleBaseName))
        {
            // TODO: read an expected hash from a build-time signed manifest
            // (written by the game-shield CLI packer) instead of trusting the
            // first hash seen this session.
            Baseline.Add(ModuleBaseName, HashString);
            continue;
        }

        if (Baseline[ModuleBaseName] != HashString)
        {
            OutReason = FString::Printf(TEXT("integrity-mismatch:%s"), *ModuleBaseName);
            OnTamperDetected.Broadcast(OutReason);
            return true;
        }
    }

    return false;
}
