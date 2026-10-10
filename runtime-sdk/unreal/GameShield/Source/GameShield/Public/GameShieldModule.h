#pragma once

#include "CoreMinimal.h"
#include "Modules/ModuleManager.h"

class FGameShieldModule : public IModuleInterface
{
public:
    virtual void StartupModule() override;
    virtual void ShutdownModule() override;

private:
    FTSTicker::FDelegateHandle TickerHandle;
    bool Tick(float DeltaTime);
    void RunChecksOnce();
    void HandleTamper(const FString& Reason);
};
