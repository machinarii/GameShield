using UnrealBuildTool;

public class GameShield : ModuleRules
{
    public GameShield(ReadOnlyTargetRules Target) : base(Target)
    {
        PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;

        PublicDependencyModuleNames.AddRange(new string[] {
            "Core",
            "CoreUObject",
            "Engine",
            "DeveloperSettings"
        });

        PrivateDependencyModuleNames.AddRange(new string[] { "Json" });
        if (Target.Platform == UnrealTargetPlatform.Win64)
            PublicSystemLibraries.AddRange(new string[] { "bcrypt.lib", "user32.lib" });
        else if (Target.Platform == UnrealTargetPlatform.Mac)
            PublicFrameworks.AddRange(new string[] { "Security", "CoreFoundation" });
    }
}
