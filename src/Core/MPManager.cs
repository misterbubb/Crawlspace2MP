using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>Owns the connection and the systems that run on it, and lives as long as the game does.</summary>
    public class MPManager : ModBehaviour
    {
        public static MPManager Instance { get; private set; }

        public PlayerSync PlayerSync { get; private set; }
        /// <summary>The active connection: online through Epic, Steam, or the same Wi-Fi.</summary>
        public INetworkTransport Network { get; private set; }
        public VoiceChat VoiceChat { get; private set; }
        public MultiplayerUI WorldUI { get; private set; }

        public bool IsHost => Network?.IsHost ?? false;
        public bool IsConnected => Network?.IsConnected ?? false;
        public bool IsRunning => Network?.IsRunning ?? false;
        public bool IsJoining => Network?.IsJoining ?? false;
        public string LastLobbyId => _lastLobbyId;

        // Public status message for world UI access
        public string StatusMessage
        {
            get => _statusMessage;
            set => _statusMessage = value;
        }

        private string _statusMessage = "Starting...";
        private bool _networkReady = false;

        protected override void Awake()
        {
            Instance = this;

            // Subscribe to scene changes for lobby locking and world UI
            SceneEvents.Loaded += OnSceneLoadedForLobby;
            SceneEvents.Loaded += OnSceneLoadedForUI;

            Transports.Detect();
            UseTransport(Transports.Create(Transports.Startup()));
            if (!_networkReady) UseNextNetwork();
#if !QUEST
            if (TestMode.StandIn) _soloTest = new SoloTestHost(this);
#endif
            if (TestMode.Auto) _test = new TestRunner(this);
        }

#if !QUEST
        private SoloTestHost _soloTest;
#endif
        private TestRunner _test;

        /// <summary>The network can be changed while not in a lobby.</summary>
        public bool CanSwitchTransport => Network != null && Transports.Available.Count > 1
            && !Network.IsRunning && !Network.IsInLobby && !Network.IsJoining;

        /// <summary>Moves on to the next available network.</summary>
        public void SwitchTransport()
        {
            if (CanSwitchTransport) SwitchTo(Transports.After(Network.Kind));
        }

        /// <summary>True when that network is in use afterwards.</summary>
        public bool SwitchTo(TransportKind kind)
        {
            if (Network?.Kind == kind) return true;
            if (!CanSwitchTransport) return false;
            var before = Network.Kind;
            Transports.Chosen(kind);
            ReplaceTransport(kind);
            if (_networkReady) return true;
            // Stay on the network that worked instead of leaving the player on one that cannot connect.
            Transports.Chosen(before);
            ReplaceTransport(before);
            _statusMessage = $"{kind} could not start, see the log";
            return false;
        }

        /// <summary>A failed start should not leave the player without any way to play.</summary>
        private void UseNextNetwork()
        {
            string failed = Network.DisplayName;
            for (int i = 1; i < Transports.Available.Count; i++)
            {
                ReplaceTransport(Transports.After(Network.Kind));
                if (_networkReady) break;
            }
            _statusMessage = $"{failed} could not start, see the log";
        }

        private void ReplaceTransport(TransportKind kind)
        {
            var previous = Network;
            UseTransport(Transports.Create(kind));
            Transports.Release(previous);
        }

        /// <summary>Attaches every multiplayer system to a transport, detaching them from the previous one.</summary>
        private void UseTransport(INetworkTransport transport)
        {
            if (Network != null)
            {
                VoiceChat?.Cleanup();
                PlayerSync?.Cleanup();
                Network.OnLobbyCreated -= OnLobbyCreated;
                Network.OnLobbyJoined -= OnLobbyJoined;
                Network.OnJoinFailed -= OnJoinFailed;
                Network.OnPeerDisconnected -= OnPeerDisconnected;
                Network.OnPlayerJoined -= OnPlayerJoined;
                Network.OnPlayerLeft -= OnPlayerLeft;
                Network.OnVersionMismatch -= OnVersionMismatch;
                Network.OnBecameHost -= OnBecameHost;
            }

            Network = transport;
            CreateSessionSystems();

            Network.OnLobbyCreated += OnLobbyCreated;
            Network.OnLobbyJoined += OnLobbyJoined;
            Network.OnJoinFailed += OnJoinFailed;
            Network.OnPeerDisconnected += OnPeerDisconnected;
            Network.OnPlayerJoined += OnPlayerJoined;
            Network.OnPlayerLeft += OnPlayerLeft;
            Network.OnVersionMismatch += OnVersionMismatch;
            Network.OnBecameHost += OnBecameHost;

            _networkReady = Network.Initialize();
            if (_networkReady)
            {
                _statusMessage = $"Welcome, {Network.GetPlayerName()}!";
                Plugin.Log.LogInfo($"Using {Network.DisplayName} networking");
            }
            else
            {
                _statusMessage = $"{Network.DisplayName} init failed! Is {Network.DisplayName} running?";
                Plugin.Log.LogError($"Failed to initialize {Network.DisplayName}");
            }
        }

        private void CreateSessionSystems()
        {
            PlayerSync = new PlayerSync();
            PlayerSync.Initialize(Network);
            VoiceChat = new VoiceChat();
            VoiceChat.Initialize(Network);
        }

        private void OnLobbyCreated(string lobbyId)
        {
            PlayerSync?.ResetDoorReadyState();
            _statusMessage = "Lobby created! Code auto-copied";

            GUIUtility.systemCopyBuffer = lobbyId;
        }

        private void OnLobbyJoined(string lobbyId)
        {
            PlayerSync?.ResetDoorReadyState();
            _statusMessage = $"Joined {Network.GetHostName()}'s game!";
        }

        private void OnJoinFailed(string reason)
        {
            _statusMessage = reason;
        }

        private void OnPlayerJoined(string playerName)
        {
            _statusMessage = $"{playerName} joined!";
        }

        private void OnPlayerLeft(string playerName)
        {
            _statusMessage = $"{playerName} left";
            if (Network.ConnectedPeerCount == 0)
            {
                _statusMessage = IsHost ? "Waiting for players..." : "Disconnected";
            }
        }

        private void OnPeerDisconnected(int peerId)
        {
            if (Network.ConnectedPeerCount == 0)
            {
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
            if (Network == null || !Network.IsInLobby) return;

            // Lobbies are locked during a night and open at Home
            bool isLobbyScene = scene.name.Equals("Home", System.StringComparison.OrdinalIgnoreCase);

            if (isLobbyScene)
            {
                Network.UnlockLobby();
            }
            else if (scene.name.Contains("Night"))
            {
                Network.LockLobby();
            }
        }

        private GameObject _tutorialSign;

        private void OnSceneLoadedForUI(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            bool isHome = scene.name.Equals("Home", System.StringComparison.OrdinalIgnoreCase);
            bool isPreHome = scene.name.Equals("PreHome", System.StringComparison.OrdinalIgnoreCase);

            // The tutorial sign takes the place of the multiplayer panel in PreHome
            if (_tutorialSign != null) { Destroy(_tutorialSign); _tutorialSign = null; }
            if (isPreHome)
            {
                _tutorialSign = CreateTutorialSign();
            }

            // The multiplayer panel is only shown at Home
            if (isHome)
            {
                if (WorldUI == null)
                {
                    WorldUI = Attach<MultiplayerUI>(gameObject);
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

            var bg = UiObject.Create("BG");
            bg.transform.SetParent(crt, false);
            var bgImg = bg.AddComponent<UnityEngine.UI.Image>();
            bgImg.color = new UnityEngine.Color(0.07f, 0.07f, 0.12f, 0.9f);
            var bgR = bg.GetComponent<RectTransform>();
            bgR.anchorMin = Vector2.zero; bgR.anchorMax = Vector2.one;
            bgR.offsetMin = bgR.offsetMax = Vector2.zero;
            var ol = bg.AddComponent<UnityEngine.UI.Outline>();
            ol.effectColor = new UnityEngine.Color(1f, 0.85f, 0.45f, 0.5f);
            ol.effectDistance = new Vector2(2, 2);

            var textObj = UiObject.Create("Text");
            textObj.transform.SetParent(crt, false);
            var textR = textObj.GetComponent<RectTransform>();
            textR.anchorMin = Vector2.zero; textR.anchorMax = Vector2.one;
            textR.offsetMin = new Vector2(12, 8); textR.offsetMax = new Vector2(-12, -8);

            var text = textObj.AddComponent<UnityEngine.UI.Text>();
#if QUEST
            // Creating OS fonts was stripped from the Quest build.
            UnityEngine.Font font = null;
#else
            var font = UnityEngine.Font.CreateDynamicFontFromOSFont("Arial", 16);
#endif
            if (font == null) font = Resources.GetBuiltinResource<UnityEngine.Font>("Arial.ttf");
            text.font = font;
            text.fontSize = 22;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new UnityEngine.Color(1f, 0.85f, 0.45f, 1f);
            text.text = "You must complete Night 0\nbefore you can play multiplayer!";

            return sign;
        }

        protected override void Update()
        {
#if !QUEST
            _soloTest?.Update();
#endif

            Network?.Update();
            if (Network?.StartProblem != null) UseNextNetwork();
            if (Network != null) Transports.Update(Network);
            PlayerSync?.Update();
            _test?.Update();
            VoiceChat?.Update();
        }

        public void HostGame(int maxPlayers = 4, bool friendsOnly = true)
        {
            StartHosting(maxPlayers, friendsOnly);
        }

        public void JoinLobby(ulong lobbyId)
        {
            if (!_networkReady)
            {
                _statusMessage = $"{Network?.DisplayName} not initialized!";
                return;
            }

            if (Network.IsRunning || Network.IsInLobby)
            {
                _statusMessage = "Already in a session! Disconnect first.";
                return;
            }

            Network.JoinLobby(lobbyId.ToString());
            _statusMessage = "Joining lobby...";
        }

        private string _lastLobbyId = "";

        public void DisconnectFromLobby()
        {
            // Remember the lobby we're leaving so Paste & Join can't rejoin it
            _lastLobbyId = Network?.GetLobbyId() ?? "";
            Disconnect();
        }

        private void StartHosting(int maxPlayers, bool friendsOnly)
        {
            string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isLobbyScene = currentScene.Equals("Home", System.StringComparison.OrdinalIgnoreCase);
            if (!isLobbyScene)
            {
                _statusMessage = "Return to Home to host!";
                return;
            }

            if (!_networkReady)
            {
                _statusMessage = $"{Network?.DisplayName} not initialized!";
                return;
            }

            if (Network.IsRunning || Network.IsInLobby || Network.IsJoining)
            {
                if (Network.IsHost)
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
                Network.StartHost(0, maxPlayers, friendsOnly);
                _statusMessage = "Creating lobby...";
                Plugin.Log.LogInfo($"Starting {Network.DisplayName} host...");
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
                VoiceChat?.Cleanup();
                PlayerSync?.Cleanup();
                Network?.Shutdown();
                // Cleanup detaches the per-session systems from the network. Recreate them
                // so this manager can host or join another lobby without reloading.
                if (Network != null) CreateSessionSystems();
                _statusMessage = "Disconnected";
                Plugin.Log.LogInfo("Disconnected");
            }
            catch (System.Exception ex)
            {
                Plugin.Log.LogError($"Disconnect error: {ex}");
                _statusMessage = "Disconnected";
            }
        }

        protected override void OnDestroy()
        {
            VoiceChat?.Cleanup();
            PlayerSync?.Cleanup();
            Network?.Shutdown();
        }
    }
}
