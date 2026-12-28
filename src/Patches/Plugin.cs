#if !QUEST
using BepInEx;
using BepInEx.Logging;
#endif
using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
    // The Quest build starts from src/Quest/QuestMod.cs and shares everything below except Awake.
#if QUEST
    public static class Plugin
    {
        public static QuestLog Log { get; internal set; }
        internal static string SettingsFolder => QuestMod.DataFolder;
        internal static string SavedNetwork { get => QuestSettings.Network; set => QuestSettings.Network = value; }
        internal static string SavedColor { get => QuestSettings.Color; set => QuestSettings.Color = value; }
        internal static string SavedName { get => QuestSettings.Name; set => QuestSettings.Name = value; }
#else
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        public static ManualLogSource Log { get; private set; }
#endif
        public static GameObject HelmetPrefab { get; private set; }
        public static bool VerboseLogging { get; internal set; }

        /// <summary>
        /// Log verbose/diagnostic messages. Only outputs when VerboseLogging is enabled
        /// in the config (BepInEx/config/com.crawlspace2.multiplayer.cfg).
        /// </summary>
        public static void LogDebug(string message)
        {
            if (VerboseLogging) Log?.LogInfo(message);
        }

#if !QUEST
        internal static string SettingsFolder => BepInEx.Paths.ConfigPath;
        private static BepInEx.Configuration.ConfigEntry<string> _network, _playerName, _color;
        internal static string SavedNetwork { get => _network.Value; set => _network.Value = value; }
        internal static string SavedColor { get => _color.Value; set => _color.Value = value; }
        internal static string SavedName { get => _playerName.Value; set => _playerName.Value = value; }

        private void Awake()
        {
            Log = Logger;

            var verboseConfig = Config.Bind("Logging", "VerboseLogging", false,
                "Enable detailed diagnostic logging. Turn this on when reporting bugs, then send BepInEx/LogOutput.log");
            VerboseLogging = verboseConfig.Value;
            TestMode.Detect();
            if (TestMode.Any)
            {
                VerboseLogging = true;
                BepInEx.Logging.Logger.Listeners.Add(new TestErrorCounter());
            }
            _network = Config.Bind("Network", "Network", "",
                "How to connect: Online or Wifi. The menu changes this. Empty picks the best one available");
            _playerName = Config.Bind("Network", "PlayerName", "", "Name shown to other players. The menu changes this");
            _color = Config.Bind("Player", "Color", "", "The color of your headset. The menu changes this. Empty picks a free one");

            Log.LogInfo($"Crawlspace 2 Multiplayer v{PluginInfo.PLUGIN_VERSION} loading...");
            if (TestMode.Any) SoloTestHost.RunWithoutHeadset(new Harmony(PluginInfo.PLUGIN_GUID + ".solotest"));
            LogDebug("Verbose diagnostic logging enabled");

            CheckGameFields();

            LoadCustomAssets(System.IO.Path.GetDirectoryName(Info.Location));

            var harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            harmony.PatchAll();

            var manager = new GameObject("Crawlspace2MP_Manager");
            ModBehaviour.Attach<MPManager>(manager);
            DontDestroyOnLoad(manager);
            manager.hideFlags = HideFlags.HideAndDontSave;

            Log.LogInfo("Multiplayer mod loaded!");
        }
#endif

        // Fields the mod reads or writes by name. Checked at startup, so that a game update that renames one is
        // reported right away instead of quietly breaking a feature.
        private static readonly (System.Type Type, string[] Names)[] RequiredGameFields =
        {
            (typeof(henryBrain), new[] { "resetSwitch", "chaseSwitch" }),
            (typeof(sparkyBrain), new[] { "currentState" }),
            (typeof(jeffBrain), new[] { "currentState", "totalFlashes" }),
            (typeof(SmileBrain), new[] { "isChasing", "chaseTime" }),
            (typeof(clownRandom), new[] { "clownAttackingSwitch", "clownKillTimer" }),
            (typeof(PuzzleController), new[] { "puzzleHasCompleted", "puzzlePresetID", "timer2", "timer", "handColorID", "originCubeID" }),
            (typeof(paintingControl), new[] { "boolpaintingTall1", "boolpaintingTall2", "boolpaintingTall3", "boolpaintingSquare1", "boolpaintingSquare2", "boolpaintingSquare3" }),
            (typeof(PuzzleBlock), new[] { "blockIDValue" }),
            (typeof(BackpackControl), new[] { "batteryLocationID", "batteryCharge" }),
            (typeof(PuzzleMaster), new[] { "totalCompletedPuzzles" }),
            (typeof(calenderControl), new[] { "nightsCompleted" }),
            (typeof(sceneLeave), new[] { "scenename" }),
            (typeof(MinimapControl), new[] { "timer", "haroldTimer" }),
        };

        internal static void CheckGameFields()
        {
            var missing = new List<string>();
            foreach (var (type, names) in RequiredGameFields)
                foreach (string name in names)
                    if (type.GameField(name) == null) missing.Add($"{type.Name}.{name}");

            if (missing.Count == 0) { LogDebug("All required game fields were found"); return; }
            Log.LogError($"The game no longer has {string.Join(", ", missing)}. It may have been updated, and parts of multiplayer " +
                "will not work. Please report this to the mod developer.");
        }

#if QUEST
        internal static void UseHelmet(GameObject helmet) => HelmetPrefab = helmet;
#else
        internal static void LoadCustomAssets(string pluginPath)
        {
            string bundlePath = System.IO.Path.Combine(pluginPath, "mpassets");

            if (!System.IO.File.Exists(bundlePath)) return;

            try
            {
                var bundle = AssetBundle.LoadFromFile(bundlePath);
                if (bundle == null) return;

                var helmet = bundle.LoadAsset<GameObject>("assets/sm_kaska_lp.fbx");
                var visor = bundle.LoadAsset<GameObject>("assets/vr.dae");

                if (helmet != null && visor != null)
                {
                    HelmetPrefab = helmet;
                    var visorInstance = UnityEngine.Object.Instantiate(visor);
                    visorInstance.transform.SetParent(helmet.transform, false);
                    visorInstance.transform.localPosition = new Vector3(0f, -0.11f, 0.211f);
                    visorInstance.transform.localRotation = Quaternion.identity;
                    visorInstance.name = "VR_Visor";
                    Helmet.AddPaint(helmet);
                    LogDebug("Loaded helmet with visor (SM_Kaska_LP + VR)");
                }
                else if (helmet != null)
                {
                    HelmetPrefab = helmet;
                    Log.LogWarning("Loaded helmet only (visor missing from asset bundle)");
                }
                else if (visor != null)
                {
                    HelmetPrefab = visor;
                    Log.LogWarning("Loaded visor only (helmet missing from asset bundle)");
                }
                else
                {
                    Log.LogError("Failed to load helmet or visor from asset bundle - remote players will use fallback visuals");
                }
            }
            catch (System.Exception ex)
            {
                Log.LogError($"Error loading custom assets: {ex.Message}");
            }
        }
#endif
    }

    public static class PluginInfo
    {
        public const string PLUGIN_GUID = "com.crawlspace2.multiplayer";
        public const string PLUGIN_NAME = "Crawlspace2MP";
        public const string PLUGIN_VERSION = "2.3.0";
    }
}
