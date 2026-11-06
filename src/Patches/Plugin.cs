using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using Steamworks;
using Steamworks.Data;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Crawlspace2MP
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        public static ManualLogSource Log { get; private set; }
        public static GameObject HelmetPrefab { get; private set; }
        public static bool VerboseLogging { get; private set; }
        
        /// <summary>
        /// Log verbose/diagnostic messages. Only outputs when VerboseLogging is enabled
        /// in the config (BepInEx/config/com.crawlspace2.multiplayer.cfg).
        /// </summary>
        public static void LogDebug(string message)
        {
            if (VerboseLogging) Log?.LogInfo(message);
        }

        private void Awake()
        {
            Log = Logger;
            
            // Config
            var verboseConfig = Config.Bind("Logging", "VerboseLogging", false,
                "Enable detailed diagnostic logging. Turn this on when reporting bugs, then send BepInEx/LogOutput.log");
            VerboseLogging = verboseConfig.Value;
            
            Log.LogInfo($"Crawlspace 2 Multiplayer v{PluginInfo.PLUGIN_VERSION} loading...");
            LogDebug("Verbose diagnostic logging enabled");
            
            // CRITICAL: Validate reflection before doing anything else
            ValidateReflection();
            
            LoadCustomAssets();
            
            var harmony = new Harmony(PluginInfo.PLUGIN_GUID);
            harmony.PatchAll();
            
            var manager = new GameObject("Crawlspace2MP_Manager");
            manager.AddComponent<MPManager>();
            DontDestroyOnLoad(manager);
            manager.hideFlags = HideFlags.HideAndDontSave;
            
            Log.LogInfo("Multiplayer mod loaded!");
        }
        
        private void ValidateReflection()
        {
            var failures = new List<string>();
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            
            // Enemy AI fields
            if (typeof(henryBrain).GetField("resetSwitch", flags) == null)
                failures.Add("henryBrain.resetSwitch");
            if (typeof(henryBrain).GetField("chaseSwitch", flags) == null)
                failures.Add("henryBrain.chaseSwitch");
            if (typeof(sparkyBrain).GetField("currentState", flags) == null)
                failures.Add("sparkyBrain.currentState");
            if (typeof(jeffBrain).GetField("currentState", flags) == null)
                failures.Add("jeffBrain.currentState");
            if (typeof(jeffBrain).GetField("totalFlashes", flags) == null)
                failures.Add("jeffBrain.totalFlashes");
            if (typeof(SmileBrain).GetField("isChasing", flags) == null)
                failures.Add("SmileBrain.isChasing");
            if (typeof(SmileBrain).GetField("chaseTime", flags) == null)
                failures.Add("SmileBrain.chaseTime");
            if (typeof(clownRandom).GetField("clownAttackingSwitch", flags) == null)
                failures.Add("clownRandom.clownAttackingSwitch");
            if (typeof(clownRandom).GetField("clownKillTimer", flags) == null)
                failures.Add("clownRandom.clownKillTimer");
            
            // Puzzle fields
            if (typeof(PuzzleController).GetField("puzzleHasCompleted", flags) == null)
                failures.Add("PuzzleController.puzzleHasCompleted");
            if (typeof(PuzzleController).GetField("puzzlePresetID", flags) == null)
                failures.Add("PuzzleController.puzzlePresetID");
            if (typeof(PuzzleController).GetField("timer2", flags) == null)
                failures.Add("PuzzleController.timer2");
            if (typeof(PuzzleController).GetField("timer", flags) == null)
                failures.Add("PuzzleController.timer");
            if (typeof(PuzzleController).GetField("handColorID", flags) == null)
                failures.Add("PuzzleController.handColorID");
            if (typeof(PuzzleController).GetField("originCubeID", flags) == null)
                failures.Add("PuzzleController.originCubeID");
            
            // Painting fields
            if (typeof(paintingControl).GetField("boolpaintingTall1", flags) == null)
                failures.Add("paintingControl.boolpaintingTall1");
            if (typeof(paintingControl).GetField("boolpaintingTall2", flags) == null)
                failures.Add("paintingControl.boolpaintingTall2");
            if (typeof(paintingControl).GetField("boolpaintingTall3", flags) == null)
                failures.Add("paintingControl.boolpaintingTall3");
            if (typeof(paintingControl).GetField("boolpaintingSquare1", flags) == null)
                failures.Add("paintingControl.boolpaintingSquare1");
            if (typeof(paintingControl).GetField("boolpaintingSquare2", flags) == null)
                failures.Add("paintingControl.boolpaintingSquare2");
            if (typeof(paintingControl).GetField("boolpaintingSquare3", flags) == null)
                failures.Add("paintingControl.boolpaintingSquare3");
            
            // Public fields that should exist
            if (typeof(PuzzleBlock).GetField("blockIDValue") == null)
                failures.Add("PuzzleBlock.blockIDValue");
            if (typeof(BackpackControl).GetField("batteryLocationID") == null)
                failures.Add("BackpackControl.batteryLocationID (static)");
            if (typeof(BackpackControl).GetField("batteryCharge") == null)
                failures.Add("BackpackControl.batteryCharge (static)");
            if (typeof(PuzzleMaster).GetField("totalCompletedPuzzles") == null)
                failures.Add("PuzzleMaster.totalCompletedPuzzles (static)");
            if (typeof(earMaster).GetField("isCoveringEars") == null)
                failures.Add("earMaster.isCoveringEars (static)");
            if (typeof(calenderControl).GetField("nightsCompleted", flags) == null)
                failures.Add("calenderControl.nightsCompleted");
            if (typeof(sceneLeave).GetField("scenename", flags) == null)
                failures.Add("sceneLeave.scenename");
            
            // Minimap fields (ghost minimap)
            if (typeof(MinimapControl).GetField("timer", flags) == null)
                failures.Add("MinimapControl.timer");
            if (typeof(MinimapControl).GetField("haroldTimer", flags) == null)
                failures.Add("MinimapControl.haroldTimer");
            
            if (failures.Count > 0)
            {
                Log.LogError($"╔═══════════════════════════════════════════════════════════════╗");
                Log.LogError($"║ CRITICAL: Reflection validation failed for {failures.Count,2} field(s)          ║");
                Log.LogError($"╠═══════════════════════════════════════════════════════════════╣");
                foreach (var f in failures)
                    Log.LogError($"║   ✗ {f,-57} ║");
                Log.LogError($"╠═══════════════════════════════════════════════════════════════╣");
                Log.LogError($"║ The game may have updated. Multiplayer features WILL break.  ║");
                Log.LogError($"║ Please report this to the mod developer.                      ║");
                Log.LogError($"╚═══════════════════════════════════════════════════════════════╝");
            }
            else
            {
                LogDebug("Reflection validation passed - all fields found");
            }
        }
        
        private void LoadCustomAssets()
        {
            string pluginPath = System.IO.Path.GetDirectoryName(Info.Location);
            string bundlePath = System.IO.Path.Combine(pluginPath, "mpassets");
            
            if (!System.IO.File.Exists(bundlePath)) return;
            
            try
            {
                var bundle = AssetBundle.LoadFromFile(bundlePath);
                if (bundle == null) return;
                
                // Load the helmet and visor by name
                var helmet = bundle.LoadAsset<GameObject>("assets/sm_kaska_lp.fbx");
                var visor = bundle.LoadAsset<GameObject>("assets/vr.dae");
                
                if (helmet != null && visor != null)
                {
                    // Both assets loaded successfully - create combined prefab
                    HelmetPrefab = helmet;
                    var visorInstance = Instantiate(visor);
                    visorInstance.transform.SetParent(helmet.transform, false);
                    visorInstance.transform.localPosition = new Vector3(0f, -0.11f, 0.211f);
                    visorInstance.transform.localRotation = Quaternion.identity;
                    visorInstance.name = "VR_Visor";
                    LogDebug("Loaded helmet with visor (SM_Kaska_LP + VR)");
                }
                else if (helmet != null)
                {
                    // Only helmet loaded
                    HelmetPrefab = helmet;
                    Log.LogWarning("Loaded helmet only (visor missing from asset bundle)");
                }
                else if (visor != null)
                {
                    // Only visor loaded
                    HelmetPrefab = visor;
                    Log.LogWarning("Loaded visor only (helmet missing from asset bundle)");
                }
                else
                {
                    // Neither loaded
                    Log.LogError("Failed to load helmet or visor from asset bundle - remote players will use fallback visuals");
                }
            }
            catch (System.Exception ex)
            {
                Log.LogError($"Error loading custom assets: {ex.Message}");
            }
        }
    }

    public class MPManager : MonoBehaviour
    {
        public static MPManager Instance { get; private set; }
        
        public PlayerSync PlayerSync { get; private set; }
        public SteamTransport Steam { get; private set; }
        public VoiceChat VoiceChat { get; private set; }
        public SpectateSystem Spectate { get; private set; }
        public MultiplayerUI WorldUI { get; private set; }
        
        // State shortcuts
        public bool IsHost => Steam?.IsHost ?? false;
        public bool IsConnected => Steam?.IsConnected ?? false;
        public bool IsRunning => Steam?.IsRunning ?? false;
        public bool IsJoining => Steam?.IsJoining ?? false;
        public string LastLobbyId => _lastLobbyId;
        
        // Public status message for world UI access
        public string StatusMessage
        {
            get => _statusMessage;
            set => _statusMessage = value;
        }
        
        private string _statusMessage = "Initializing Steam...";
        private string _connectedPlayerName = "";
        private bool _steamInitialized = false;
        private float _copiedTime = -10f;
        private bool _uiHidden = false;  // Toggle with Insert key for streamers
        
        private void Awake()
        {
            Instance = this;
            
            // Create Steam networking
            Steam = new SteamTransport();
            
            PlayerSync = new PlayerSync();
            PlayerSync.Initialize(Steam);
            
            VoiceChat = new VoiceChat();
            VoiceChat.Initialize(Steam);
            
            // Create spectate system
            Spectate = new SpectateSystem();
            Spectate.Initialize(Steam);
            
            // Subscribe to Steam events for UI updates
            Steam.OnLobbyCreated += OnSteamLobbyCreated;
            Steam.OnLobbyJoined += OnSteamLobbyJoined;
            Steam.OnJoinFailed += OnJoinFailed;
            Steam.OnPeerConnected += OnPeerConnected;
            Steam.OnPeerDisconnected += OnPeerDisconnected;
            Steam.OnPlayerJoined += OnPlayerJoined;
            Steam.OnPlayerLeft += OnPlayerLeft;
            Steam.OnVersionMismatch += OnVersionMismatch;
            Steam.OnBecameHost += OnBecameHost;
            
            // Subscribe to scene changes for lobby locking and world UI
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoadedForLobby;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoadedForUI;
            
            // Initialize Steam
            if (Steam.Initialize())
            {
                _steamInitialized = true;
                _statusMessage = $"Welcome, {SteamClient.Name}!";
            }
            else
            {
                _statusMessage = "Steam init failed! Is Steam running?";
                Plugin.Log.LogError("Failed to initialize Steam");
            }
        }
        
        private void OnSteamLobbyCreated(Steamworks.Data.Lobby lobby)
        {
            PlayerSync?.ResetDoorReadyState();
            string lobbyId = lobby.Id.Value.ToString();
            _statusMessage = "Lobby created! Code auto-copied";
            
            // Auto-copy lobby ID to clipboard
            GUIUtility.systemCopyBuffer = lobbyId;
            _copiedTime = Time.realtimeSinceStartup;
        }
        
        private void OnSteamLobbyJoined(Steamworks.Data.Lobby lobby)
        {
            PlayerSync?.ResetDoorReadyState();
            _connectedPlayerName = lobby.Owner.Name;
            _statusMessage = $"Joined {lobby.Owner.Name}'s game!";
        }
        
        private void OnJoinFailed(string reason)
        {
            _statusMessage = reason;
        }
        
        private void OnPlayerJoined(Friend friend)
        {
            _connectedPlayerName = friend.Name;
            _statusMessage = $"{friend.Name} joined!";
        }
        
        private void OnPlayerLeft(Friend friend)
        {
            _statusMessage = $"{friend.Name} left";
            if (Steam.ConnectedPeerCount == 0)
            {
                _connectedPlayerName = "";
                _statusMessage = IsHost ? "Waiting for players..." : "Disconnected";
            }
        }
        
        private void OnPeerConnected(int peerId)
        {
        }
        
        private void OnPeerDisconnected(int peerId)
        {
            if (Steam.ConnectedPeerCount == 0)
            {
                _connectedPlayerName = "";
                _statusMessage = IsHost ? "Waiting for players..." : "Partner disconnected";
            }
        }
        
        private void OnVersionMismatch(string message)
        {
            _statusMessage = $"⚠️ {message}";
            Plugin.Log.LogWarning($"Version mismatch: {message}");
        }
        
        private void OnBecameHost()
        {
            _statusMessage = "You are now the host!";
        }
        
        private void OnSceneLoadedForLobby(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (Steam == null || !Steam.IsInLobby) return;
            
            // Lock lobby when entering a night level, unlock when in Home
            bool isLobbyScene = scene.name.Equals("Home", System.StringComparison.OrdinalIgnoreCase);
            
            if (isLobbyScene)
            {
                Steam.UnlockLobby();
            }
            else if (scene.name.Contains("Night"))
            {
                Steam.LockLobby();
            }
        }
        
        private GameObject _tutorialSign;
        
        private void OnSceneLoadedForUI(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            bool isHome = scene.name.Equals("Home", System.StringComparison.OrdinalIgnoreCase);
            bool isPreHome = scene.name.Equals("PreHome", System.StringComparison.OrdinalIgnoreCase);
            
            // Tutorial sign — only in PreHome, positioned where the MP UI normally goes
            if (_tutorialSign != null) { Destroy(_tutorialSign); _tutorialSign = null; }
            if (isPreHome)
            {
                _tutorialSign = CreateTutorialSign();
            }
            
            // Multiplayer UI — only in Home (not PreHome)
            if (isHome)
            {
                if (WorldUI == null)
                {
                    WorldUI = gameObject.AddComponent<MultiplayerUI>();
                }
                WorldUI.Initialize(this);
            }
            else
            {
                WorldUI?.Hide();
            }
        }
        
        private GameObject CreateTutorialSign()
        {
            var sign = new GameObject("MP_TutorialSign");
            sign.transform.position = new Vector3(-0.2434f, 1.782f, -3.8182f);
            sign.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            
            var canvas = sign.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 90;
            
            var crt = canvas.GetComponent<RectTransform>();
            crt.sizeDelta = new Vector2(400f, 120f);
            crt.localScale = Vector3.one * 0.001f;
            
            // Background
            var bg = new GameObject("BG", typeof(RectTransform));
            bg.transform.SetParent(crt, false);
            var bgImg = bg.AddComponent<UnityEngine.UI.Image>();
            bgImg.color = new UnityEngine.Color(0.07f, 0.07f, 0.12f, 0.9f);
            var bgR = bg.GetComponent<RectTransform>();
            bgR.anchorMin = Vector2.zero; bgR.anchorMax = Vector2.one;
            bgR.offsetMin = bgR.offsetMax = Vector2.zero;
            var ol = bg.AddComponent<UnityEngine.UI.Outline>();
            ol.effectColor = new UnityEngine.Color(1f, 0.85f, 0.45f, 0.5f);
            ol.effectDistance = new Vector2(2, 2);
            
            // Text
            var textObj = new GameObject("Text", typeof(RectTransform));
            textObj.transform.SetParent(crt, false);
            var textR = textObj.GetComponent<RectTransform>();
            textR.anchorMin = Vector2.zero; textR.anchorMax = Vector2.one;
            textR.offsetMin = new Vector2(12, 8); textR.offsetMax = new Vector2(-12, -8);
            
            var text = textObj.AddComponent<UnityEngine.UI.Text>();
            var font = UnityEngine.Font.CreateDynamicFontFromOSFont("Arial", 16);
            if (font == null) font = Resources.GetBuiltinResource<UnityEngine.Font>("Arial.ttf");
            text.font = font;
            text.fontSize = 22;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new UnityEngine.Color(1f, 0.85f, 0.45f, 1f);
            text.text = "You must complete Night 0\nbefore you can play multiplayer!";
            
            return sign;
        }

        private void Update()
        {
            // Insert key toggles UI visibility (for streamers/recording)
            // Check both new and old Input System for desktop compatibility
            var keyboard = Keyboard.current;
            bool insertPressed = keyboard != null && keyboard.insertKey.wasPressedThisFrame;
            if (!insertPressed)
            {
                try { insertPressed = Input.GetKeyDown(KeyCode.Insert); } catch { }
            }
            if (insertPressed)
            {
                _uiHidden = !_uiHidden;
            }
            
            // G key — flag next death to become ghost instead of going Home (testing)
            if (Plugin.VerboseLogging && keyboard != null && keyboard.gKey.wasPressedThisFrame)
            {
                string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
                if (scene.Contains("Night") && PlayerSync != null && !PlayerSync.IsLocalGhost)
                {
                    PlayerSync.DebugForceGhostOnDeath = !PlayerSync.DebugForceGhostOnDeath;
                    Plugin.LogDebug($"[Debug] Ghost on next death: {PlayerSync.DebugForceGhostOnDeath}");
                }
            }
            
            // Poll Steam events
            Steam?.Update();
            PlayerSync?.Update();
            VoiceChat?.Update();
            Spectate?.Update();
            
        }
        
        private void OnGUI()
        {
            if (_uiHidden) return;
            
#if DEBUG
            // HUD connection indicator (top-right corner) — debug only
            if (IsRunning && IsConnected)
            {
                int peerCount = Steam.ConnectedPeerCount;
                string role = IsHost ? "Host" : "Client";
                int ping = Steam.Ping;
                bool isGhost = PlayerSync?.IsLocalGhost ?? false;
                float boxHeight = isGhost ? 85f : 65f;
                
                GUI.backgroundColor = isGhost ? new UnityEngine.Color(0.3f, 0.3f, 0.5f, 0.8f) : new UnityEngine.Color(0f, 0.5f, 0f, 0.8f);
                GUI.contentColor = UnityEngine.Color.white;
                GUI.Box(new Rect(Screen.width - 160, 10, 150, boxHeight), "");
                GUI.Label(new Rect(Screen.width - 155, 15, 140, 20), $"MP: {role} ({peerCount + 1}P)");
                
                if (ping < 50)
                    GUI.contentColor = new UnityEngine.Color(0.5f, 1f, 0.5f);
                else if (ping < 100)
                    GUI.contentColor = new UnityEngine.Color(1f, 1f, 0.5f);
                else
                    GUI.contentColor = new UnityEngine.Color(1f, 0.5f, 0.5f);
                GUI.Label(new Rect(Screen.width - 155, 32, 140, 20), $"Ping: {ping}ms");
                GUI.contentColor = UnityEngine.Color.white;
                
                float remoteBattery = PlayerSync.GetRemoteBatteryCharge();
                if (remoteBattery >= 0)
                    GUI.Label(new Rect(Screen.width - 155, 49, 140, 20), $"Partner: {remoteBattery:F0}%");
                
                if (isGhost)
                {
                    GUI.contentColor = new UnityEngine.Color(0.7f, 0.7f, 1f);
                    GUI.Label(new Rect(Screen.width - 155, 66, 140, 20), "GHOST MODE");
                    GUI.contentColor = UnityEngine.Color.white;
                }
            }
            
#endif
        }


        public void HostGame(int maxPlayers = 4, bool friendsOnly = true)
        {
            StartHosting(maxPlayers, friendsOnly);
        }
        
        public void JoinLobby(ulong lobbyId)
        {
            if (!_steamInitialized)
            {
                _statusMessage = "Steam not initialized!";
                return;
            }
            
            // Don't allow joining if already in any session
            if (Steam.IsRunning || Steam.IsInLobby)
            {
                _statusMessage = "Already in a session! Disconnect first.";
                return;
            }
            
            Steam.JoinLobby(lobbyId);
            _statusMessage = "Joining lobby...";
        }
        
        private string _lastLobbyId = "";
        
        public void DisconnectFromLobby()
        {
            // Remember the lobby we're leaving so Paste & Join can't rejoin it
            _lastLobbyId = Steam?.GetLobbyId() ?? "";
            Disconnect();
        }
        
        private void StartHosting(int maxPlayers, bool friendsOnly)
        {
            // Only allow hosting in Home scene
            string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isLobbyScene = currentScene.Equals("Home", System.StringComparison.OrdinalIgnoreCase);
            if (!isLobbyScene)
            {
                _statusMessage = "Return to Home to host!";
                return;
            }
            
            if (!_steamInitialized)
            {
                _statusMessage = "Steam not initialized!";
                return;
            }
            
            // Don't allow hosting if already in any session
            if (Steam.IsRunning || Steam.IsInLobby || Steam.IsJoining)
            {
                if (Steam.IsHost)
                {
                    _statusMessage = "Already hosting!";
                }
                else
                {
                    _statusMessage = "Already in a session! Disconnect first.";
                }
                return;
            }
            
            try
            {
                Steam.StartHost(0, maxPlayers, friendsOnly);
                _statusMessage = "Creating lobby...";
                Plugin.Log.LogInfo("Starting Steam host...");
            }
            catch (System.Exception ex)
            {
                _statusMessage = $"Host failed: {ex.Message}";
                Plugin.Log.LogError($"Failed to start host: {ex}");
            }
        }

        private void Disconnect()
        {
            try
            {
                Spectate?.Cleanup();
                VoiceChat?.Cleanup();
                PlayerSync?.Cleanup();
                Steam?.Shutdown();
                // Cleanup detaches the per-session systems from Steam. Recreate them
                // so this manager can host or join another lobby without reloading.
                if (Steam != null)
                {
                    PlayerSync = new PlayerSync();
                    PlayerSync.Initialize(Steam);
                    VoiceChat = new VoiceChat();
                    VoiceChat.Initialize(Steam);
                    Spectate = new SpectateSystem();
                    Spectate.Initialize(Steam);
                }
                _statusMessage = "Disconnected";
                Plugin.Log.LogInfo("Disconnected");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Disconnect error: {ex}");
                _statusMessage = "Disconnected";
            }
        }

        private void OnDestroy()
        {
            Spectate?.Cleanup();
            VoiceChat?.Cleanup();
            PlayerSync?.Cleanup();
            Steam?.Shutdown();
        }
    }

    public static class PluginInfo
    {
        public const string PLUGIN_GUID = "com.crawlspace2.multiplayer";
        public const string PLUGIN_NAME = "Crawlspace2MP";
        public const string PLUGIN_VERSION = "2.0.0";
    }
}
