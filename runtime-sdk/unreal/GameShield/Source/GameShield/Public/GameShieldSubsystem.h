#pragma once

#include "CoreMinimal.h"
#include "Subsystems/GameInstanceSubsystem.h"
#include "GameShieldSubsystem.generated.h"

DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnGameShieldTamperDetected, const FString&, Reason);

/**
 * Game-code-facing half of GameShield: bind OnTamperDetected to your own
 * soft-degrade response (disable online play, flag a save, etc.) and run the
 * module-integrity check against the allow-list in UGameShieldSettings.
 */
UCLASS()
class GAMESHIELD_API UGameShieldSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()

public:
    UPROPERTY(BlueprintAssignable, Category = "GameShield")
    FOnGameShieldTamperDetected OnTamperDetected;

    /** Hashes the configured modules and compares against the baseline recorded on first call. See the integrity-check caveat in the Unity plugin's IntegrityCheck.cs -- the same limitation applies: this is not a substitute for a build-time signed manifest. */
    UFUNCTION(BlueprintCallable, Category = "GameShield")
    bool RunIntegrityCheck(FString& OutReason);

private:
    TMap<FString, FString> Baseline;
};
