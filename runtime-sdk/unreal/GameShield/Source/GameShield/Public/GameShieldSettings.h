#pragma once

#include "CoreMinimal.h"
#include "Engine/DeveloperSettings.h"
#include "GameShieldSettings.generated.h"

UENUM(BlueprintType)
enum class EGameShieldTamperPolicy : uint8
{
    LogOnly,
    SoftDegrade,
    Terminate
};

/**
 * Project Settings > Plugins > GameShield.
 * Default policy is SoftDegrade: a false positive should cost the player a
 * degraded experience, never a hard lockout, unless you've measured your
 * false-positive rate (PRD requirement N3: under 0.1%).
 */
UCLASS(config = Game, defaultconfig, meta = (DisplayName = "GameShield"))
class GAMESHIELD_API UGameShieldSettings : public UDeveloperSettings
{
    GENERATED_BODY()

public:
    UPROPERTY(EditAnywhere, config, Category = "Checks")
    bool bEnableAntiDebug = true;

    UPROPERTY(EditAnywhere, config, Category = "Checks")
    bool bEnableIntegrityCheck = true;

    UPROPERTY(EditAnywhere, config, Category = "Response")
    EGameShieldTamperPolicy Policy = EGameShieldTamperPolicy::SoftDegrade;

    UPROPERTY(EditAnywhere, config, Category = "Checks", meta = (ClampMin = "5.0"))
    float CheckIntervalMinSeconds = 20.f;

    UPROPERTY(EditAnywhere, config, Category = "Checks", meta = (ClampMin = "5.0"))
    float CheckIntervalMaxSeconds = 45.f;

    /** Module base names (no extension) to hash-check at runtime, e.g. "MyGame-Win64-Shipping". Keep this short -- an allow-list, not a blanket scan. */
    UPROPERTY(EditAnywhere, config, Category = "Checks")
    TArray<FString> ProtectedModuleNames;

    /** Opt-in only. Reason string + timestamp, no player-identifying data, sent on a tamper signal. Disclose this in your privacy policy if enabled (PRD requirement F8). */
    UPROPERTY(EditAnywhere, config, Category = "Telemetry (opt-in)")
    bool bEnableTelemetry = false;

    UPROPERTY(EditAnywhere, config, Category = "Telemetry (opt-in)")
    FString TelemetryEndpointUrl;

    /**
     * Reminder flag only -- this plugin does not implement pak encryption itself.
     * Unreal already ships AES pak-file encryption (Project Settings > Packaging
     * > Encryption, cooked with -encryptionini). Turn that on for mesh/texture/UV
     * protection; this flag just tracks in one place whether you've done it.
     */
    UPROPERTY(EditAnywhere, config, Category = "Asset protection")
    bool bPakEncryptionEnabledInProjectSettings = false;
};
