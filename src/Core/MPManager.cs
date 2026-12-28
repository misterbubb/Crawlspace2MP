using TMPro;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>Owns the connection and the systems that run on it, and lives as long as the game does.</summary>
    public class MPManager : ModBehaviour
    {
        public static MPManager Instance { get; private set; }

        public PlayerSync PlayerSync { get; private set; }
        /// <summary>The active connection: online through Epic, or the same Wi-Fi.</summary>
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

        private string _statusMessage = "";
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

        /// <summary>Moves to the next available network, or the previous one with -1.</summary>
        public void SwitchTransport(int step = 1)
        {
            if (CanSwitchTransport) SwitchTo(Transports.After(Network.Kind, step));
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
            _statusMessage = $"{kind} could not start";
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
            _statusMessage = $"{failed} could not start";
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
                _statusMessage = "";
                Plugin.Log.LogInfo($"Using {Network.DisplayName} networking");
            }
            else
            {
                _statusMessage = $"{Network.DisplayName} could not start";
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
            #if QUEST
            _statusMessage = "Your game is open";
#else
            _statusMessage = "Your game is open and the code is copied";
#endif
            GUIUtility.systemCopyBuffer = lobbyId;
        }

        private void OnLobbyJoined(string lobbyId)
        {
            PlayerSync?.ResetDoorReadyState();
            _statusMessage = $"Joined {Network.GetHostName()}";
        }

        private void OnJoinFailed(string reason)
        {
            _statusMessage = reason;
        }

        private void OnPlayerJoined(string playerName)
        {
            _statusMessage = $"{playerName} joined";
        }

        private void OnPlayerLeft(string playerName)
        {
            _statusMessage = $"{playerName} left";
            if (Network.ConnectedPeerCount == 0)
            {
                _statusMessage = IsHost ? "Waiting for players" : "Disconnected";
            }
        }

        private void OnPeerDisconnected(int peerId)
        {
            if (Network.ConnectedPeerCount == 0)
            {
                _statusMessage = IsHost ? "Waiting for players" : "Partner disconnected";
            }
        }

        private void OnVersionMismatch(string message)
        {
            _statusMessage = message;
            Plugin.Log.LogWarning($"Version mismatch: {message}");
        }

        private void OnBecameHost()
        {
            _statusMessage = "You are the host now";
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

        private static GameObject CreateTutorialSign()
        {
            var board = new MenuBoard("MP_TutorialSign", 240f, 1.76f);
            MenuKit.Label(board.Canvas, "Finish Night 0 first", 0f, 56f, MenuBoard.Width, 60f, MenuStyle.Heading,
                MenuStyle.White, TextAlignmentOptions.Midline);
            MenuKit.Label(board.Canvas, "After that you can play multiplayer here", 0f, 128f, MenuBoard.Width, 50f, MenuStyle.Small,
                MenuStyle.Muted, TextAlignmentOptions.Midline);
            return board.Root;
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

        public void HostGame(int maxPlayers = 4, bool codeOnly = true)
        {
            StartHosting(maxPlayers, codeOnly);
        }

        public void JoinLobby(ulong lobbyId)
        {
            if (!_networkReady)
            {
                _statusMessage = $"{Network?.DisplayName} is not ready yet";
                return;
            }

            if (Network.IsRunning || Network.IsInLobby)
            {
                _statusMessage = "Leave this game first";
                return;
            }

            Network.JoinLobby(lobbyId.ToString());
            _statusMessage = "Joining";
        }

        private string _lastLobbyId = "";

        public void DisconnectFromLobby()
        {
            // Remember the lobby we're leaving so Paste & Join can't rejoin it
            _lastLobbyId = Network?.GetLobbyId() ?? "";
            Disconnect();
        }

        private void StartHosting(int maxPlayers, bool codeOnly)
        {
            string currentScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            bool isLobbyScene = currentScene.Equals("Home", System.StringComparison.OrdinalIgnoreCase);
            if (!isLobbyScene)
            {
                _statusMessage = "Go Home first to host";
                return;
            }

            if (!_networkReady)
            {
                _statusMessage = $"{Network?.DisplayName} is not ready yet";
                return;
            }

            if (Network.IsRunning || Network.IsInLobby || Network.IsJoining)
            {
                if (Network.IsHost)
                {
                    _statusMessage = "Already hosting";
                }
                else
                {
                    _statusMessage = "Leave this game first";
                }
                return;
            }

            try
            {
                Network.StartHost(0, maxPlayers, codeOnly);
                _statusMessage = "Opening your game";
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
                _statusMessage = "You left the game";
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
