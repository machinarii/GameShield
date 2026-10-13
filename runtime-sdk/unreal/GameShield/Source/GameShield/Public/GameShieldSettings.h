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

    /** Paths relative to the packaged build root, using forward slashes. */
    UPROPERTY(EditAnywhere, config, Category = "Checks")
    TArray<FString> ProtectedModuleNames;

    /** Empty means the packaged project directory on Windows, or the app parent on macOS. Override for a different install layout. */
    UPROPERTY(EditAnywhere, config, Category = "Checks") FString IntegrityRootDirectory;
    UPROPERTY(EditAnywhere, config, Category = "Checks") FString ManifestRelativePath = TEXT("gameshield-manifest.json");
    UPROPERTY(EditAnywhere, config, Category = "Checks") FString ManifestModulusBase64;
    UPROPERTY(EditAnywhere, config, Category = "Checks") FString ManifestExponentBase64 = TEXT("AQAB");
    UPROPERTY(EditAnywhere, config, Category = "Checks") bool bAllowDiagnosticSessionBaseline = false;
    UPROPERTY(EditAnywhere, config, Category = "Checks") bool bRunInEditor = false;
    /** Exact title matching; tool presence is a diagnostic hint and never triggers gameplay responses. */
    UPROPERTY(EditAnywhere, config, Category = "Checks") bool bEnableWindowHint = false;

    /** Reserved opt-in flag. No telemetry transport is implemented and no events are sent. */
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
