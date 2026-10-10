#include "GameShieldModule.h"
#include "GameShieldSettings.h"
#include "Misc/App.h"
#include "HAL/PlatformMisc.h"
#include "Misc/DateTime.h"
#include "Math/UnrealMathUtility.h"

#if PLATFORM_WINDOWS
#include "Windows/AllowWindowsPlatformTypes.h"
#include <windows.h>
#include "Windows/HideWindowsPlatformTypes.h"
#endif

IMPLEMENT_MODULE(FGameShieldModule, GameShield)

static float NextIntervalSeconds()
{
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();
    return FMath::FRandRange(Settings->CheckIntervalMinSeconds, Settings->CheckIntervalMaxSeconds);
}

void FGameShieldModule::StartupModule()
{
    TickerHandle = FTSTicker::GetCoreTicker().AddTicker(
        FTickerDelegate::CreateRaw(this, &FGameShieldModule::Tick), NextIntervalSeconds());
}

void FGameShieldModule::ShutdownModule()
{
    FTSTicker::GetCoreTicker().RemoveTicker(TickerHandle);
}

bool FGameShieldModule::Tick(float DeltaTime)
{
    RunChecksOnce();
    // Re-arm with a fresh randomized interval rather than a fixed repeat, so the
    // schedule itself isn't a predictable hook point.
    TickerHandle = FTSTicker::GetCoreTicker().AddTicker(
        FTickerDelegate::CreateRaw(this, &FGameShieldModule::Tick), NextIntervalSeconds());
    return false; // false = don't auto-repeat this handle; we re-add above instead
}

void FGameShieldModule::RunChecksOnce()
{
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();

#if PLATFORM_WINDOWS
    if (Settings->bEnableAntiDebug)
    {
        if (::IsDebuggerPresent())
        {
            HandleTamper(TEXT("native-debugger-present"));
            return;
        }
        BOOL bRemoteDebugger = FALSE;
        ::CheckRemoteDebuggerPresent(::GetCurrentProcess(), &bRemoteDebugger);
        if (bRemoteDebugger)
        {
            HandleTamper(TEXT("remote-debugger-present"));
            return;
        }

        // Second, independent signal (parity with the Unity plugin): scan for
        // common RE-tool windows so patching the IsDebuggerPresent call alone
        // doesn't fully blind this check. Easy to evade by renaming the tool's
        // window -- one signal among several, not a strong guarantee on its own.
        static const TCHAR* KnownToolWindowTitles[] = {
            TEXT("x64dbg"), TEXT("x32dbg"), TEXT("OLLYDBG"), TEXT("IDA:"),
            TEXT("IDA -"), TEXT("Cheat Engine"), TEXT("Process Hacker"), TEXT("ScyllaHide")
        };
        for (const TCHAR* Title : KnownToolWindowTitles)
        {
            if (::FindWindowW(nullptr, Title) != nullptr)
            {
                HandleTamper(FString::Printf(TEXT("known-tool-window:%s"), Title));
                return;
            }
        }
    }
#endif

    // Integrity check (module hash against a session baseline) lives in a
    // separate subsystem (GameShieldSubsystem) so it can use FSHA1 and iterate
    // the protected-module allow-list without bloating module startup.
}

void FGameShieldModule::HandleTamper(const FString& Reason)
{
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();

    switch (Settings->Policy)
    {
        case EGameShieldTamperPolicy::LogOnly:
            UE_LOG(LogTemp, Warning, TEXT("[GameShield] tamper signal: %s"), *Reason);
            break;
        case EGameShieldTamperPolicy::SoftDegrade:
            UE_LOG(LogTemp, Warning, TEXT("[GameShield] tamper signal: %s (soft-degrade)"), *Reason);
            // Game code should bind to a delegate here (see GameShieldSubsystem)
            // rather than this module deciding gameplay behavior directly.
            break;
        case EGameShieldTamperPolicy::Terminate:
            UE_LOG(LogTemp, Error, TEXT("[GameShield] tamper signal: %s (terminating)"), *Reason);
            FPlatformMisc::RequestExit(false);
            break;
    }

    if (Settings->bEnableTelemetry && !Settings->TelemetryEndpointUrl.IsEmpty())
    {
        // Intentionally unimplemented in this reference plugin: wire up your own
        // HTTP module call here. Reason string + timestamp only, no
        // player-identifying data, matching the opt-in disclosure above.
        UE_LOG(LogTemp, Log, TEXT("[GameShield] telemetry (not sent -- implement transport): %s"), *Reason);
    }
}
