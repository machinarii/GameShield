#pragma once
#include "CoreMinimal.h"
#include "Containers/Ticker.h"
#include "Async/Future.h"
#include "Subsystems/GameInstanceSubsystem.h"
#include "GameShieldSubsystem.generated.h"

UENUM(BlueprintType)
enum class EGameShieldCheckStatus : uint8 { Clean, TamperDetected, Diagnostic, Misconfigured, Missing, Unreadable, Unsupported };
DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnGameShieldTamperDetected, const FString&, Reason);
DECLARE_DYNAMIC_MULTICAST_DELEGATE_TwoParams(FOnGameShieldCheckReported, EGameShieldCheckStatus, Status, const FString&, Reason);

struct FGameShieldIntegrityResult
{
    EGameShieldCheckStatus Status = EGameShieldCheckStatus::Clean;
    FString Reason;
    TMap<FString, FString> Baseline;
};

/** Owns recurring checks, background hashing, and the shared response policy. */
UCLASS()
class GAMESHIELD_API UGameShieldSubsystem : public UGameInstanceSubsystem
{
    GENERATED_BODY()
public:
    virtual void Initialize(FSubsystemCollectionBase& Collection) override;
    virtual void Deinitialize() override;
    UPROPERTY(BlueprintAssignable, Category = "GameShield") FOnGameShieldTamperDetected OnTamperDetected;
    UPROPERTY(BlueprintAssignable, Category = "GameShield") FOnGameShieldCheckReported OnCheckReported;
    UPROPERTY(BlueprintReadOnly, Category = "GameShield") EGameShieldCheckStatus LastIntegrityStatus = EGameShieldCheckStatus::Misconfigured;
    UPROPERTY(BlueprintReadOnly, Category = "GameShield") FString LastIntegrityReason;
    /** Manual synchronous check. Recurring checks run automatically on a worker. */
    UFUNCTION(BlueprintCallable, Category = "GameShield") bool RunIntegrityCheck(FString& OutReason);
private:
    FTSTicker::FDelegateHandle TickerHandle;
    TFuture<FGameShieldIntegrityResult> PendingCheck;
    TMap<FString, FString> Baseline;
    FString Root;
    FString ManifestError;
    bool bManifestLoaded = false;
    double NextCheckTime = 0;
    bool Tick(float DeltaTime);
    void RunAntiDebug();
    void Report(EGameShieldCheckStatus Status, const FString& Reason);
    FGameShieldIntegrityResult CheckSynchronously() const;
};
