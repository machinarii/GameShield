#pragma once

#include "CoreMinimal.h"
#include "Kismet/BlueprintFunctionLibrary.h"
#include "SecureSaveLibrary.generated.h"

/**
 * HMAC-SHA1-signed save files (RFC 2104 construction over Unreal's built-in
 * FSHA1). Protects local integrity -- a save edited outside the game fails
 * verification on load. Does not replace server-side validation for anything
 * touching an online economy or leaderboard. Key must come from your own
 * per-build secret, never a literal in this file -- see the matching note in
 * the Unity plugin's SecureSave.cs.
 */
UCLASS()
class GAMESHIELD_API USecureSaveLibrary : public UBlueprintFunctionLibrary
{
    GENERATED_BODY()

public:
    UFUNCTION(BlueprintCallable, Category = "GameShield|SecureSave")
    static bool SaveSignedBytes(const FString& FilePath, const TArray<uint8>& Payload, const TArray<uint8>& Key);

    UFUNCTION(BlueprintCallable, Category = "GameShield|SecureSave")
    static bool LoadVerifiedBytes(const FString& FilePath, const TArray<uint8>& Key, TArray<uint8>& OutPayload);

private:
    static void ComputeHmacSha1(const TArray<uint8>& Key, const TArray<uint8>& Message, uint8 OutMac[20]);
};
