#include "GameShieldSubsystem.h"
#include "GameShieldSettings.h"
#include "GameShieldCrypto.h"
#include "Async/Async.h"
#include "HAL/FileManager.h"
#include "HAL/PlatformMisc.h"
#include "HAL/PlatformProcess.h"
#include "HAL/PlatformTime.h"
#include "Misc/Base64.h"
#include "Misc/Paths.h"
#include "Dom/JsonObject.h"
#include "Dom/JsonValue.h"
#include "Serialization/JsonReader.h"
#include "Serialization/JsonSerializer.h"
#if PLATFORM_WINDOWS
#include "Windows/AllowWindowsPlatformTypes.h"
#include <windows.h>
#include "Windows/HideWindowsPlatformTypes.h"
#elif PLATFORM_MAC
#include "Platform/Mac/GameShieldMac.h"
#endif

namespace
{
    bool ValidIntervals(const UGameShieldSettings* Settings)
    {
        return FMath::IsFinite(Settings->CheckIntervalMinSeconds) && FMath::IsFinite(Settings->CheckIntervalMaxSeconds) &&
            Settings->CheckIntervalMinSeconds >= 5.f && Settings->CheckIntervalMaxSeconds >= Settings->CheckIntervalMinSeconds;
    }

    bool LoadManifest(const FString& Root, const UGameShieldSettings* Settings, TMap<FString, FString>& Out)
    {
        Out.Reset();
        FString Path;
        TArray<uint8> Json, Signature;
        if (!GameShieldCrypto::Resolve(Root, Settings->ManifestRelativePath, Path) ||
            !GameShieldCrypto::ReadBounded(Path, 1024 * 1024, Json) ||
            !GameShieldCrypto::ReadBounded(Path + TEXT(".sig"), 1024, Signature) ||
            !GameShieldCrypto::Verify(Json, Signature, Settings->ManifestModulusBase64, Settings->ManifestExponentBase64)) return false;
        FUTF8ToTCHAR Text(reinterpret_cast<const ANSICHAR*>(Json.GetData()), Json.Num());
        TSharedPtr<FJsonObject> Object;
        if (!FJsonSerializer::Deserialize(TJsonReaderFactory<>::Create(FString(Text.Length(), Text.Get())), Object) || !Object.IsValid()) return false;
        double Version = 0;
        const TArray<TSharedPtr<FJsonValue>>* Files = nullptr;
        if (!Object->TryGetNumberField(TEXT("version"), Version) || Version != 1 || !Object->TryGetArrayField(TEXT("files"), Files) || Files->Num() == 0) return false;
        TMap<FString, FString> Candidate;
        for (const TSharedPtr<FJsonValue>& Value : *Files)
        {
            const TSharedPtr<FJsonObject>* Entry = nullptr;
            FString Name, Hash, FullPath;
            TArray<uint8> Digest;
            if (!Value.IsValid() || !Value->TryGetObject(Entry) || !Entry->IsValid() ||
                !(*Entry)->TryGetStringField(TEXT("fileName"), Name) || !(*Entry)->TryGetStringField(TEXT("sha256Base64"), Hash) ||
                !GameShieldCrypto::Resolve(Root, Name, FullPath) || !FBase64::Decode(Hash, Digest) || Digest.Num() != 32 || Candidate.Contains(Name.ToLower())) return false;
            Candidate.Add(Name.ToLower(), Hash);
        }
        Out = MoveTemp(Candidate); return true;
    }

    FGameShieldIntegrityResult Evaluate(FString Root, TArray<FString> Paths, TMap<FString, FString> Baseline,
        bool bManifest, bool bDiagnostic, FString ManifestError)
    {
        FGameShieldIntegrityResult Result;
        Result.Baseline = MoveTemp(Baseline);
        auto Fail = [&Result](EGameShieldCheckStatus Status, FString Reason) { Result.Status = Status; Result.Reason = MoveTemp(Reason); return Result; };
        if (Paths.Num() == 0) return Fail(EGameShieldCheckStatus::Misconfigured, TEXT("integrity-empty-allow-list"));
        if (!bManifest && !bDiagnostic) return Fail(EGameShieldCheckStatus::Misconfigured, ManifestError);
        TSet<FString> Seen;
        for (const FString& Name : Paths)
        {
            FString FullPath, Hash;
            const FString Key = Name.ToLower();
            if (!GameShieldCrypto::Resolve(Root, Name, FullPath) || Seen.Contains(Key)) return Fail(EGameShieldCheckStatus::Misconfigured, TEXT("integrity-invalid-path:") + Name);
            Seen.Add(Key);
            if (bManifest && !Result.Baseline.Contains(Key)) return Fail(EGameShieldCheckStatus::Misconfigured, TEXT("integrity-manifest-missing-entry:") + Name);
            if (!IFileManager::Get().FileExists(*FullPath)) return Fail(EGameShieldCheckStatus::Missing, TEXT("integrity-file-missing:") + Name);
            if (!GameShieldCrypto::HashFile(FullPath, Hash)) return Fail(EGameShieldCheckStatus::Unreadable, TEXT("integrity-file-unreadable:") + Name);
            const FString* Expected = Result.Baseline.Find(Key);
            if (!Expected) Result.Baseline.Add(Key, Hash);
            else if (*Expected != Hash) return Fail(bManifest ? EGameShieldCheckStatus::TamperDetected : EGameShieldCheckStatus::Diagnostic, TEXT("integrity-mismatch:") + Name);
        }
        if (!bManifest) return Fail(EGameShieldCheckStatus::Diagnostic, TEXT("integrity-session-baseline-only"));
        return Result;
    }
}

void UGameShieldSubsystem::Initialize(FSubsystemCollectionBase& Collection)
{
    Super::Initialize(Collection);
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();
#if WITH_EDITOR
    if (!Settings->bRunInEditor) return;
#endif
    if (!ValidIntervals(Settings)) { Report(EGameShieldCheckStatus::Misconfigured, TEXT("invalid-check-intervals")); return; }
    FString DefaultRoot = FPaths::ProjectDir();
#if PLATFORM_MAC && !WITH_EDITOR
    DefaultRoot = FPlatformProcess::BaseDir();
    FPaths::NormalizeDirectoryName(DefaultRoot);
    for (int Index = 0; Index < 3; ++Index) DefaultRoot = FPaths::GetPath(DefaultRoot);
#endif
    Root = Settings->IntegrityRootDirectory.IsEmpty() ? FPaths::ConvertRelativePathToFull(DefaultRoot) : FPaths::ConvertRelativePathToFull(Settings->IntegrityRootDirectory);
    bManifestLoaded = Settings->bEnableIntegrityCheck && LoadManifest(Root, Settings, Baseline);
    ManifestError = TEXT("integrity-manifest-invalid-or-missing");
    // Let gameplay bind delegates before the first result is published.
    NextCheckTime = FPlatformTime::Seconds() + 1.0;
    TickerHandle = FTSTicker::GetCoreTicker().AddTicker(FTickerDelegate::CreateUObject(this, &UGameShieldSubsystem::Tick));
}

void UGameShieldSubsystem::Deinitialize()
{
    FTSTicker::GetCoreTicker().RemoveTicker(TickerHandle);
    // Workers only capture values, so destruction never leaves a dangling UObject reference.
    PendingCheck = TFuture<FGameShieldIntegrityResult>();
    Baseline.Reset();
    Super::Deinitialize();
}

bool UGameShieldSubsystem::Tick(float DeltaTime)
{
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();
    if (!ValidIntervals(Settings)) { Report(EGameShieldCheckStatus::Misconfigured, TEXT("invalid-check-intervals")); return false; }
    if (PendingCheck.IsValid())
    {
        if (!PendingCheck.IsReady()) return true;
        FGameShieldIntegrityResult Result = PendingCheck.Get();
        PendingCheck = TFuture<FGameShieldIntegrityResult>();
        Baseline = MoveTemp(Result.Baseline);
        LastIntegrityStatus = Result.Status; LastIntegrityReason = Result.Reason;
        Report(Result.Status, Result.Reason);
        NextCheckTime = FPlatformTime::Seconds() + FMath::FRandRange(Settings->CheckIntervalMinSeconds, Settings->CheckIntervalMaxSeconds);
        return true;
    }
    if (FPlatformTime::Seconds() < NextCheckTime) return true;
    if (Settings->bEnableAntiDebug) RunAntiDebug();
    if (Settings->bEnableIntegrityCheck)
    {
        const FString CapturedRoot = Root, Error = ManifestError;
        const TArray<FString> Paths = Settings->ProtectedModuleNames;
        const TMap<FString, FString> CapturedBaseline = Baseline;
        const bool bSigned = bManifestLoaded, bDiagnostic = Settings->bAllowDiagnosticSessionBaseline;
        PendingCheck = Async(EAsyncExecution::ThreadPool, [CapturedRoot, Paths, CapturedBaseline, bSigned, bDiagnostic, Error]() {
            return Evaluate(CapturedRoot, Paths, CapturedBaseline, bSigned, bDiagnostic, Error);
        });
    }
    else NextCheckTime = FPlatformTime::Seconds() + FMath::FRandRange(Settings->CheckIntervalMinSeconds, Settings->CheckIntervalMaxSeconds);
    return true;
}

FGameShieldIntegrityResult UGameShieldSubsystem::CheckSynchronously() const
{
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();
    return Evaluate(Root, Settings->ProtectedModuleNames, Baseline, bManifestLoaded, Settings->bAllowDiagnosticSessionBaseline, ManifestError);
}

bool UGameShieldSubsystem::RunIntegrityCheck(FString& OutReason)
{
    OutReason.Reset();
    if (!GetDefault<UGameShieldSettings>()->bEnableIntegrityCheck) return false;
    if (Root.IsEmpty())
    {
        OutReason = TEXT("integrity-runtime-not-initialized");
        LastIntegrityStatus = EGameShieldCheckStatus::Misconfigured; LastIntegrityReason = OutReason;
        Report(LastIntegrityStatus, OutReason); return false;
    }
    if (PendingCheck.IsValid()) { OutReason = TEXT("integrity-check-in-progress"); return false; }
    FGameShieldIntegrityResult Result = CheckSynchronously();
    Baseline = MoveTemp(Result.Baseline);
    LastIntegrityStatus = Result.Status; LastIntegrityReason = Result.Reason;
    OutReason = Result.Reason; Report(Result.Status, Result.Reason);
    return Result.Status == EGameShieldCheckStatus::TamperDetected;
}

void UGameShieldSubsystem::RunAntiDebug()
{
#if PLATFORM_WINDOWS
    BOOL Remote = FALSE;
    const bool bRemote = ::CheckRemoteDebuggerPresent(::GetCurrentProcess(), &Remote) && Remote;
    if (::IsDebuggerPresent() || bRemote) { Report(EGameShieldCheckStatus::TamperDetected, TEXT("native-debugger-present")); return; }
    if (GetDefault<UGameShieldSettings>()->bEnableWindowHint)
    {
        static const TCHAR* Titles[] = { TEXT("x64dbg"), TEXT("x32dbg"), TEXT("OLLYDBG"), TEXT("Cheat Engine"), TEXT("Process Hacker"), TEXT("ScyllaHide") };
        for (const TCHAR* Title : Titles)
            if (::FindWindowW(nullptr, Title)) { Report(EGameShieldCheckStatus::Diagnostic, FString(TEXT("known-tool-window:")) + Title); return; }
    }
#elif PLATFORM_MAC
    const int Attached = gameshield_debugger_attached();
    if (Attached < 0) Report(EGameShieldCheckStatus::Unreadable, TEXT("mac-debugger-query-failed"));
    else if (Attached != 0) Report(EGameShieldCheckStatus::TamperDetected, TEXT("mac-debugger-present"));
#else
    Report(EGameShieldCheckStatus::Unsupported, TEXT("anti-debug-windows-or-macos-only"));
#endif
}

void UGameShieldSubsystem::Report(EGameShieldCheckStatus Status, const FString& Reason)
{
    OnCheckReported.Broadcast(Status, Reason);
    if (Status == EGameShieldCheckStatus::Clean) return;
    UE_LOG(LogTemp, Warning, TEXT("[GameShield] %s"), *Reason);
    if (Status != EGameShieldCheckStatus::TamperDetected) return;
    const UGameShieldSettings* Settings = GetDefault<UGameShieldSettings>();
    if (Settings->Policy != EGameShieldTamperPolicy::LogOnly) OnTamperDetected.Broadcast(Reason);
    if (Settings->Policy == EGameShieldTamperPolicy::Terminate) FPlatformMisc::RequestExit(false);
    if (Settings->bEnableTelemetry) UE_LOG(LogTemp, Warning, TEXT("[GameShield] No telemetry transport is configured; no event sent."));
}
