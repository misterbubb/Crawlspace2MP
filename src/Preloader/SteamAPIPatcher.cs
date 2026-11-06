using System;
using System.Collections.Generic;
using System.IO;
using Mono.Cecil;

namespace Crawlspace2MP.Preloader
{
    /// <summary>
    /// BepInEx Patcher that runs BEFORE the game loads.
    /// Creates steam_appid.txt only when absent. The game's native Steam API is never replaced.
    /// 
    /// To use: Place the compiled DLL in BepInEx/patchers/ folder
    /// No game files are required in the patcher folder
    /// </summary>
    public static class SteamAPIPatcher
    {
        // Required by BepInEx patcher system
        public static IEnumerable<string> TargetDLLs { get; } = Array.Empty<string>();

        // Called before any assemblies are patched
        public static void Initialize()
        {
            try
            {
                string gameDir = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
                if (string.IsNullOrEmpty(gameDir))
                {
                    Log("Could not determine game directory; no files changed");
                    return;
                }

                // Facepunch.Steamworks loads this native runtime from the executable's
                // directory. Thunderstore installs mod files under BepInEx, so restore
                // the game-matched redistributable there only when the game copy is absent.
                string steamApiPath = Path.Combine(gameDir, "steam_api64.dll");
                if (!File.Exists(steamApiPath))
                {
                    string patcherDir = Path.GetDirectoryName(
                        System.Reflection.Assembly.GetExecutingAssembly().Location);
                    string bundledSteamApiPath = Path.Combine(patcherDir ?? string.Empty, "steam_api64.dll");
                    if (File.Exists(bundledSteamApiPath))
                    {
                        File.Copy(bundledSteamApiPath, steamApiPath, false);
                        Log("Restored missing steam_api64.dll from the mod's bundled Steamworks runtime");
                    }
                    else
                    {
                        Log("steam_api64.dll is missing from both the game folder and mod package");
                    }
                }

                string appIdPath = Path.Combine(gameDir, "steam_appid.txt");
                if (!File.Exists(appIdPath))
                {
                    File.WriteAllText(appIdPath, "2258670");
                    Log("Created steam_appid.txt for Crawlspace 2");
                }
            }
            catch (Exception ex)
            {
                Log($"SteamAPIPatcher error: {ex}");
            }
        }

        // Required by BepInEx patcher system - we don't actually patch anything
        public static void Patch(AssemblyDefinition assembly)
        {
            // No patching needed - we just use Initialize() to copy files
        }
        
        private static void Log(string message)
        {
            // Write to BepInEx preloader log
            Console.WriteLine($"[SteamAPIPatcher] {message}");
        }
    }
}
