using System;
using System.Collections.Generic;
using Steamworks;
using Steamworks.Data;

namespace Crawlspace2MP
{
    /// <summary>
    /// Steam-based network transport using Facepunch.Steamworks
    /// Uses Steam lobbies for matchmaking and P2P for data transfer
    /// </summary>
    public class SteamTransport : INetworkTransport
    {
        public bool IsRunning { get; private set; }
        public bool IsHost { get; private set; }
        public bool IsJoining { get; private set; }  // True while join is in progress
        public bool IsConnected => _connectedPeers.Count > 0;
        public bool IsPeerHost(int peerId)
        {
            return IsInLobby &&
                   _peerIdToSteamId.TryGetValue(peerId, out var steamId) &&
                   steamId == CurrentLobby.Owner.Id;
        }
        public int ConnectedPeerCount => _connectedPeers.Count;
        public bool IsLobbyLocked { get; private set; }  // True during gameplay (no joins allowed)
        
        public Lobby CurrentLobby { get; private set; }
        public bool IsInLobby => CurrentLobby.Id.Value != 0;
        public ulong LocalSteamId => SteamClient.SteamId.Value;
        public ulong GetPeerSteamId(int peerId) => _peerIdToSteamId.TryGetValue(peerId, out var steamId) ? steamId.Value : 0UL;
        
        // Ping tracking
        public int Ping { get; private set; }  // Estimated ping in ms
        private float _lastPingTime;
        private float _pingInterval = 2f;
        private Dictionary<SteamId, float> _pingSentTimes = new Dictionary<SteamId, float>();
        private Dictionary<SteamId, int> _peerPings = new Dictionary<SteamId, int>();
        
        // Internal packet types for transport-level messages
        private const byte TRANSPORT_PING = 250;
        private const byte TRANSPORT_PONG = 251;
        private const byte TRANSPORT_VERSION_CHECK = 252;
        private const byte TRANSPORT_VERSION_MISMATCH = 253;
        private const byte TRANSPORT_HOST_MIGRATION = 254;
        
        // Events (INetworkTransport)
        public event Action<int> OnPeerConnected;
        public event Action<int> OnPeerDisconnected;
        public event Action<int, PacketReader> OnDataReceived;
        public event Action<string> OnVersionMismatch;
        public event Action OnBecameHost;
        
        // Interface lobby events (string-based, platform-agnostic)
        event Action<string> INetworkTransport.OnLobbyCreated
        {
            add { _onLobbyCreatedString += value; }
            remove { _onLobbyCreatedString -= value; }
        }
        event Action<string> INetworkTransport.OnLobbyJoined
        {
            add { _onLobbyJoinedString += value; }
            remove { _onLobbyJoinedString -= value; }
        }
        event Action<string> INetworkTransport.OnPlayerJoined
        {
            add { _onPlayerJoinedString += value; }
            remove { _onPlayerJoinedString -= value; }
        }
        event Action<string> INetworkTransport.OnPlayerLeft
        {
            add { _onPlayerLeftString += value; }
            remove { _onPlayerLeftString -= value; }
        }
        private event Action<string> _onLobbyCreatedString;
        private event Action<string> _onLobbyJoinedString;
        private event Action<string> _onPlayerJoinedString;
        private event Action<string> _onPlayerLeftString;
        
        // Steam-specific events (used by Plugin.cs on PC for richer info)
        public event Action<Lobby> OnLobbyCreated;
        public event Action<Lobby> OnLobbyJoined;
        public event Action<string> OnJoinFailed;
        public event Action OnLobbyLeft;
        public event Action<Friend> OnPlayerJoined;
        public event Action<Friend> OnPlayerLeft;
        
        // Map SteamId to simple int peer IDs for compatibility
        private Dictionary<SteamId, int> _steamIdToPeerId = new Dictionary<SteamId, int>();
        private Dictionary<int, SteamId> _peerIdToSteamId = new Dictionary<int, SteamId>();
        private HashSet<SteamId> _connectedPeers = new HashSet<SteamId>();
        private int _nextPeerId = 1;
        
        private bool _initialized = false;
        
        public SteamTransport()
        {
        }
        
        public bool Initialize()
        {
            if (_initialized) return true;
            
            try
            {
                // Check if Steam is already running (game should have initialized it)
                // Facepunch checks SteamClient.IsValid internally
                if (!SteamClient.IsValid)
                {
                    // Game hasn't initialized Steam, or we need to do it ourselves
                    // Try to find the game's App ID from steam_appid.txt or use a fallback
                    uint appId = GetSteamAppId();
                    Plugin.LogDebug($"Initializing Steam with App ID: {appId}");
                    
                    try
                    {
                        SteamClient.Init(appId, false);
                    }
                    catch (Exception initEx)
                    {
                        Plugin.Log.LogError($"SteamClient.Init failed: {initEx.Message}");
                        Plugin.LogDebug("Make sure Steam is running and you own the game!");
                        return false;
                    }
                }
                
                if (!SteamClient.IsValid)
                {
                    Plugin.Log.LogError("Steam client is not valid after init attempt");
                    return false;
                }
                
                // Subscribe to Steam callbacks
                SteamMatchmaking.OnLobbyCreated += HandleLobbyCreated;
                SteamMatchmaking.OnLobbyEntered += HandleLobbyEntered;
                SteamMatchmaking.OnLobbyMemberJoined += HandleLobbyMemberJoined;
                SteamMatchmaking.OnLobbyMemberLeave += HandleLobbyMemberLeave;
                SteamFriends.OnGameLobbyJoinRequested += HandleGameLobbyJoinRequested;
                SteamFriends.OnGameRichPresenceJoinRequested += HandleRichPresenceJoinRequested;
                
                // CRITICAL: Subscribe to P2P session requests - without this, connections fail!
                SteamNetworking.OnP2PSessionRequest += HandleP2PSessionRequest;
                
                _initialized = true;
                
                // Check for command line join arguments (when launched via Steam "Join Game")
                CheckCommandLineJoin();
                
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError($"Failed to initialize Steam: {ex.Message}");
                Plugin.Log.LogError("Steam initialization failed. Check the exception above and confirm Steam is running.");
                return false;
            }
        }
        
        private const uint CRAWLSPACE2_APP_ID = 2258670;
        
        private uint GetSteamAppId()
        {
            // Get game root folder (where the .exe is)
            string gameRoot = System.IO.Path.GetDirectoryName(
                System.IO.Path.GetDirectoryName(
                    System.IO.Path.GetDirectoryName(
                        System.Reflection.Assembly.GetExecutingAssembly().Location)));
            
            string appIdPath = System.IO.Path.Combine(gameRoot, "steam_appid.txt");
            
            // Try to read existing file
            try
            {
                if (System.IO.File.Exists(appIdPath))
                {
                    string content = System.IO.File.ReadAllText(appIdPath).Trim();
                    if (uint.TryParse(content, out uint id))
                    {
                        Plugin.LogDebug($"Found steam_appid.txt with ID: {id}");
                        return id;
                    }
                }
            }
            catch { }
            
            // Auto-create steam_appid.txt if it doesn't exist
            try
            {
                System.IO.File.WriteAllText(appIdPath, CRAWLSPACE2_APP_ID.ToString());
                Plugin.LogDebug($"Created steam_appid.txt with App ID: {CRAWLSPACE2_APP_ID}");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Could not create steam_appid.txt: {ex.Message}");
            }
            
            return CRAWLSPACE2_APP_ID;
        }

        public void StartHost(int port = 0, int maxPlayers = 4, bool friendsOnly = true)
        {
            if (!Initialize()) return;
            
            IsHost = true;
            IsRunning = true;
            CreateLobbyAsync(Math.Min(10, Math.Max(2, maxPlayers)), friendsOnly);
        }
        
        public void Connect(string address, int port)
        {
            // For Steam, "address" is actually a lobby ID or we join via Steam overlay
            if (!Initialize()) return;
            
            IsHost = false;
            IsRunning = true;
            
            // If address looks like a Steam ID, try to join that lobby
            if (ulong.TryParse(address, out ulong lobbyId))
            {
                JoinLobbyAsync(lobbyId);
            }
            else
            {
                Plugin.Log.LogWarning("Steam transport: Use lobby ID or join via Steam friends");
            }
        }
        
        public void Disconnect()
        {
            LeaveLobby();
        }
        
        public void Shutdown()
        {
            LeaveLobby();
            ClearRichPresence();
            _connectedPeers.Clear();
            _steamIdToPeerId.Clear();
            _peerIdToSteamId.Clear();
            IsRunning = false;
            IsHost = false;
            IsJoining = false;
        }
        
        public void Update()
        {
            if (!_initialized) return;
            
            SteamClient.RunCallbacks();
            
            // Process pending join from command line (delayed to ensure scene is ready)
            ProcessPendingJoin();
            
            if (!IsRunning) return;
            
            ReceiveP2PMessages();
            
            // Send ping periodically
            if (IsConnected && UnityEngine.Time.realtimeSinceStartup - _lastPingTime > _pingInterval)
            {
                _lastPingTime = UnityEngine.Time.realtimeSinceStartup;
                SendPing();
                
                // Log connection status
                Plugin.LogDebug($"P2P status: {_connectedPeers.Count} peers, Ping={Ping}ms");
            }
        }
        
        private void SendPing()
        {
            var writer = new PacketWriter(16);
            writer.Put(TRANSPORT_PING);
            writer.Put(UnityEngine.Time.realtimeSinceStartup);
            
            foreach (var peer in _connectedPeers)
            {
                _pingSentTimes[peer] = UnityEngine.Time.realtimeSinceStartup;
                SendToSteamId(peer, writer.GetBytes(), false);  // Unreliable for ping
            }
        }
        
        private void HandlePing(SteamId from, float sentTime)
        {
            // Send pong back
            var writer = new PacketWriter(16);
            writer.Put(TRANSPORT_PONG);
            writer.Put(sentTime);
            SendToSteamId(from, writer.GetBytes(), false);
        }
        
        private void HandlePong(SteamId from, float originalSentTime)
        {
            float rtt = UnityEngine.Time.realtimeSinceStartup - originalSentTime;
            int pingMs = (int)(rtt * 1000f / 2f);  // One-way estimate
            _peerPings[from] = pingMs;
            
            // Update overall ping (average or max of all peers)
            int maxPing = 0;
            foreach (var p in _peerPings.Values)
            {
                if (p > maxPing) maxPing = p;
            }
            Ping = maxPing;
        }
        
        // Track which peers we've already verified versions with
        private HashSet<SteamId> _versionVerifiedPeers = new HashSet<SteamId>();
        
        /// <summary>
        /// Send version check to a peer
        /// </summary>
        private void SendVersionCheck(SteamId target)
        {
            var writer = new PacketWriter(64);
            writer.Put(TRANSPORT_VERSION_CHECK);
            writer.Put(PluginInfo.PLUGIN_VERSION);
            SendToSteamId(target, writer.GetBytes(), true);
        }
        
        private void HandleVersionCheck(SteamId from, string remoteVersion)
        {
            // Only process version check once per peer to avoid infinite loop
            if (_versionVerifiedPeers.Contains(from))
            {
                return; // Already verified this peer
            }
            
            _versionVerifiedPeers.Add(from);
            
            if (remoteVersion != PluginInfo.PLUGIN_VERSION)
            {
                Plugin.Log.LogWarning($"Version mismatch! Local: {PluginInfo.PLUGIN_VERSION}, Remote: {remoteVersion}");
                
                // Send mismatch notification
                var writer = new PacketWriter(64);
                writer.Put(TRANSPORT_VERSION_MISMATCH);
                writer.Put(PluginInfo.PLUGIN_VERSION);
                SendToSteamId(from, writer.GetBytes(), true);
                
                // Notify UI
                if (_steamIdToPeerId.TryGetValue(from, out int peerId))
                {
                    OnVersionMismatch?.Invoke($"Player has v{remoteVersion} (you have v{PluginInfo.PLUGIN_VERSION})");
                }
            }
            // Don't send version back - that causes infinite loop!
        }
        
        private void HandleVersionMismatch(SteamId from, string hostVersion)
        {
            OnVersionMismatch?.Invoke($"Version mismatch! Host has v{hostVersion}, you have v{PluginInfo.PLUGIN_VERSION}");
        }
        
        /// <summary>
        /// Lock the lobby so no new players can join (call when starting a night)
        /// </summary>
        public void LockLobby()
        {
            if (!IsInLobby || !IsHost) return;
            
            IsLobbyLocked = true;
            CurrentLobby.SetJoinable(false);
        }
        
        /// <summary>
        /// Unlock the lobby to allow new players (call when returning to menu)
        /// </summary>
        public void UnlockLobby()
        {
            if (!IsInLobby || !IsHost) return;
            
            IsLobbyLocked = false;
            CurrentLobby.SetJoinable(true);
        }
        
        #region Lobby Management
        
        private async void CreateLobbyAsync(int maxPlayers, bool friendsOnly)
        {
            try
            {
                var lobby = await SteamMatchmaking.CreateLobbyAsync(maxPlayers);
                
                if (lobby.HasValue)
                {
                    CurrentLobby = lobby.Value;
                    CurrentLobby.SetData("game", "Crawlspace2MP");
                    CurrentLobby.SetData("version", PluginInfo.PLUGIN_VERSION);
                    
                    if (friendsOnly) CurrentLobby.SetFriendsOnly();
                    else CurrentLobby.SetPrivate();
                    CurrentLobby.SetJoinable(true);
                    CurrentLobby.SetGameServer(SteamClient.SteamId);
                    
                    UpdateRichPresence();
                    OnLobbyCreated?.Invoke(CurrentLobby);
                    _onLobbyCreatedString?.Invoke(CurrentLobby.Id.Value.ToString());
                }
                else
                {
                    IsRunning = false;
                    IsHost = false;
                    Plugin.Log.LogWarning("Lobby creation returned null");
                }
            }
            catch (Exception ex)
            {
                IsRunning = false;
                IsHost = false;
                Plugin.Log.LogError($"Failed to create lobby: {ex}");
            }
        }
        
        private async void JoinLobbyAsync(ulong lobbyId)
        {
            IsJoining = true;
            
            try
            {
                Plugin.LogDebug($"Joining lobby {lobbyId}...");
                
                // Create a Lobby struct from the ID and use Join() for better error handling
                // Lobby.Join() returns RoomEnter enum with specific error codes
                var lobby = new Lobby(lobbyId);
                
                // First, try to refresh lobby data to verify it exists
                Plugin.LogDebug($"Refreshing lobby data for {lobbyId}...");
                bool refreshed = lobby.Refresh();
                Plugin.LogDebug($"Lobby refresh result: {refreshed}");
                
                // Small delay to let refresh complete
                await System.Threading.Tasks.Task.Delay(500);
                
                // Now attempt to join with timeout
                var joinTask = lobby.Join();
                var timeoutTask = System.Threading.Tasks.Task.Delay(15000); // 15 second timeout
                
                var completedTask = await System.Threading.Tasks.Task.WhenAny(joinTask, timeoutTask);
                
                if (completedTask == timeoutTask)
                {
                    // Timed out
                    IsRunning = false;
                    IsHost = false;
                    IsJoining = false;
                    Plugin.Log.LogWarning($"Join lobby timed out for {lobbyId}");
                    OnJoinFailed?.Invoke("Connection timed out - check if host is still in lobby");
                    return;
                }
                
                var result = await joinTask;
                Plugin.LogDebug($"Lobby.Join() result: {result}");
                
                if (result == RoomEnter.Success)
                {
                    CurrentLobby = lobby;
                    IsJoining = false;
                    Plugin.LogDebug($"Joined lobby successfully! ID: {lobby.Id}");
                    
                    // The HandleLobbyEntered callback should fire and set up peers
                    // Give it a moment then check
                    await System.Threading.Tasks.Task.Delay(100);
                    
                    if (_connectedPeers.Count == 0)
                    {
                        Plugin.LogDebug("No peers yet after join, HandleLobbyEntered should add them...");
                        
                        // Manually trigger peer setup if callback didn't fire
                        foreach (var member in lobby.Members)
                        {
                            if (member.Id != SteamClient.SteamId && !_connectedPeers.Contains(member.Id))
                            {
                                Plugin.LogDebug($"Manually adding peer: {member.Name} ({member.Id})");
                                SteamNetworking.AcceptP2PSessionWithUser(member.Id);
                                AcceptPeer(member.Id);
                            }
                        }
                    }
                    
                    UpdateRichPresence();
                    OnLobbyJoined?.Invoke(lobby);
                    _onLobbyJoinedString?.Invoke(lobby.Id.Value.ToString());
                }
                else
                {
                    // Join failed with specific error
                    IsRunning = false;
                    IsHost = false;
                    IsJoining = false;
                    
                    string errorMsg = result switch
                    {
                        RoomEnter.DoesntExist => "Lobby doesn't exist - host may have left",
                        RoomEnter.NotAllowed => "Not allowed to join - lobby may be full or locked",
                        RoomEnter.Full => "Lobby is full",
                        RoomEnter.Error => "Steam error - try again",
                        RoomEnter.Banned => "You are banned from this lobby",
                        RoomEnter.Limited => "Limited user account",
                        RoomEnter.ClanDisabled => "Clan disabled",
                        RoomEnter.CommunityBan => "Community ban",
                        RoomEnter.MemberBlockedYou => "Host has blocked you",
                        RoomEnter.YouBlockedMember => "You have blocked the host",
                        _ => $"Join failed: {result}"
                    };
                    
                    Plugin.Log.LogWarning($"Join failed: {result} - {errorMsg}");
                    OnJoinFailed?.Invoke(errorMsg);
                }
            }
            catch (Exception ex)
            {
                IsRunning = false;
                IsHost = false;
                IsJoining = false;
                Plugin.Log.LogError($"Failed to join lobby: {ex}");
                OnJoinFailed?.Invoke($"Error: {ex.Message}");
            }
        }
        
        public void JoinLobby(SteamId lobbyId)
        {
            if (!Initialize()) return;
            
            IsHost = false;
            IsRunning = true;
            JoinLobbyAsync(lobbyId);
        }
        
        // INetworkTransport.JoinLobby(string) — parses string to SteamId
        public void JoinLobby(string lobbyId)
        {
            if (ulong.TryParse(lobbyId, out ulong id))
                JoinLobby(new SteamId { Value = id });
        }
        
        private void LeaveLobby()
        {
            if (!IsInLobby) return;
            
            // Close P2P sessions
            foreach (var peer in _connectedPeers)
            {
                SteamNetworking.CloseP2PSessionWithUser(peer);
            }
            
            CurrentLobby.Leave();
            CurrentLobby = default;
            _connectedPeers.Clear();
            OnLobbyLeft?.Invoke();
        }
        
        #endregion

        #region P2P Messaging
        
        public void SendToAll(byte[] data, bool reliable = true)
        {
            foreach (var peer in _connectedPeers)
            {
                SendToSteamId(peer, data, reliable);
            }
        }
        
        public void SendTo(int peerId, byte[] data, bool reliable = true)
        {
            if (_peerIdToSteamId.TryGetValue(peerId, out var steamId))
            {
                SendToSteamId(steamId, data, reliable);
            }
        }
        
        private void SendToSteamId(SteamId target, byte[] data, bool reliable)
        {
            var sendType = reliable ? P2PSend.Reliable : P2PSend.Unreliable;
            bool sent = SteamNetworking.SendP2PPacket(target, data, data.Length, 0, sendType);
            
            // Log send failures (rate-limited to avoid log spam when peer disconnects)
            if (!sent && data.Length > 0 && data[0] != 1) // 1 = position packet
            {
                _sendFailCount++;
                if (_sendFailCount <= 3 || _sendFailCount % 100 == 0)
                {
                    Plugin.Log.LogWarning($"Failed to send P2P packet to {target}, type={data[0]}, reliable={reliable}" +
                        (_sendFailCount > 3 ? $" (x{_sendFailCount})" : ""));
                }
            }
        }
        private int _sendFailCount = 0;
        
        private void ReceiveP2PMessages()
        {
            int packetsReceived = 0;
            while (SteamNetworking.IsP2PPacketAvailable(0))
            {
                var packet = SteamNetworking.ReadP2PPacket(0);
                if (packet.HasValue)
                {
                    packetsReceived++;
                    var steamId = packet.Value.SteamId;
                    var data = packet.Value.Data;

                    if (data == null || data.Length == 0 || data.Length > 128 * 1024)
                    {
                        Plugin.Log.LogWarning($"Dropping invalid P2P packet from {steamId} (size={data?.Length ?? 0})");
                        continue;
                    }
                    
                    // Log first few packets for debugging
                    if (packetsReceived <= 3)
                    {
                        Plugin.LogDebug($"Received P2P packet from {steamId}, size={data.Length}, type={(data.Length > 0 ? data[0].ToString() : "empty")}");
                    }
                    
                    // Auto-accept P2P from lobby members
                    if (!_connectedPeers.Contains(steamId) && IsLobbyMember(steamId))
                    {
                        AcceptPeer(steamId);
                    }
                    
                    try
                    {
                        byte packetType = data[0];
                        
                        // Handle transport-level messages internally
                        if (packetType >= 250)
                        {
                            var reader = new PacketReader(data);
                            reader.GetByte();  // Skip packet type
                            
                            switch (packetType)
                            {
                                case TRANSPORT_PING:
                                    HandlePing(steamId, reader.GetFloat());
                                    break;
                                case TRANSPORT_PONG:
                                    HandlePong(steamId, reader.GetFloat());
                                    break;
                                case TRANSPORT_VERSION_CHECK:
                                    HandleVersionCheck(steamId, reader.GetString());
                                    break;
                                case TRANSPORT_VERSION_MISMATCH:
                                    HandleVersionMismatch(steamId, reader.GetString());
                                    break;
                                case TRANSPORT_HOST_MIGRATION:
                                    HandleHostMigration();
                                    break;
                            }
                            continue;  // Don't pass to game layer
                        }
                    
                    // Pass to game layer
                    if (_steamIdToPeerId.TryGetValue(steamId, out int peerId))
                    {
                        var reader = new PacketReader(data);
                        OnDataReceived?.Invoke(peerId, reader);
                    }
                    }
                    catch (Exception ex)
                    {
                        Plugin.Log.LogWarning($"Dropped malformed P2P packet from {steamId}: {ex.Message}");
                    }
                }
            }
        }
        
        private void HandleHostMigration()
        {
            // Lobby ownership is the source of truth; the migration packet only nudges peers to refresh.
            bool becameHost = IsInLobby && CurrentLobby.Owner.Id == SteamClient.SteamId && !IsHost;
            IsHost = IsInLobby && CurrentLobby.Owner.Id == SteamClient.SteamId;
            if (becameHost)
            {
                OnBecameHost?.Invoke();
            }
        }
        
        private bool IsLobbyMember(SteamId id)
        {
            if (!IsInLobby) return false;
            foreach (var member in CurrentLobby.Members)
            {
                if (member.Id == id) return true;
            }
            return false;
        }
        
        private void AcceptPeer(SteamId steamId)
        {
            // First accept the P2P session
            SteamNetworking.AcceptP2PSessionWithUser(steamId);
            
            _connectedPeers.Add(steamId);
            
            int peerId = _nextPeerId++;
            _steamIdToPeerId[steamId] = peerId;
            _peerIdToSteamId[peerId] = steamId;
            
            // Reset send fail counter on new connection
            _sendFailCount = 0;
            
            // Send version check to initiate P2P connection
            SendVersionCheck(steamId);
            
            OnPeerConnected?.Invoke(peerId);
        }
        
        private void RemovePeer(SteamId steamId)
        {
            if (_steamIdToPeerId.TryGetValue(steamId, out int peerId))
            {
                _steamIdToPeerId.Remove(steamId);
                _peerIdToSteamId.Remove(peerId);
                _connectedPeers.Remove(steamId);
                _peerPings.Remove(steamId);
                _pingSentTimes.Remove(steamId);
                _versionVerifiedPeers.Remove(steamId);
                SteamNetworking.CloseP2PSessionWithUser(steamId);
                
                OnPeerDisconnected?.Invoke(peerId);
            }
        }
        
        #endregion
        
        #region Steam Callbacks
        
        /// <summary>
        /// CRITICAL: Handle incoming P2P session requests from other players.
        /// Without this, P2P connections will never be established!
        /// </summary>
        private void HandleP2PSessionRequest(SteamId steamId)
        {
            // Only accept from lobby members for security
            if (IsLobbyMember(steamId))
            {
                SteamNetworking.AcceptP2PSessionWithUser(steamId);
                
                // Also add them as a peer if not already connected
                if (!_connectedPeers.Contains(steamId))
                {
                    AcceptPeer(steamId);
                }
            }
            else
            {
            }
        }
        
        private void HandleLobbyCreated(Result result, Lobby lobby)
        {
        }
        
        private void HandleLobbyEntered(Lobby lobby)
        {
            Plugin.Log.LogInfo($"Entered lobby: {lobby.Id}, Owner: {lobby.Owner.Name} ({lobby.Owner.Id})");
            Plugin.LogDebug($"We are: {SteamClient.Name} ({SteamClient.SteamId}), IsHost={IsHost}");
            CurrentLobby = lobby;
            
            // Count and log all members
            int memberCount = 0;
            foreach (var member in lobby.Members)
            {
                memberCount++;
                Plugin.LogDebug($"  Lobby member {memberCount}: {member.Name} ({member.Id})");
            }
            Plugin.LogDebug($"Total lobby members: {memberCount}");
            
            // Add existing members and initiate P2P connections
            foreach (var member in lobby.Members)
            {
                if (member.Id != SteamClient.SteamId && !_connectedPeers.Contains(member.Id))
                {
                    Plugin.LogDebug($"Adding peer for existing lobby member: {member.Name} ({member.Id})");
                    
                    // Pre-accept P2P session before sending any data
                    SteamNetworking.AcceptP2PSessionWithUser(member.Id);
                    
                    AcceptPeer(member.Id);
                }
            }
            
            Plugin.LogDebug($"After HandleLobbyEntered: connectedPeers={_connectedPeers.Count}, IsConnected={IsConnected}");
            
            UpdateRichPresence();
            OnLobbyJoined?.Invoke(lobby);
            _onLobbyJoinedString?.Invoke(lobby.Id.Value.ToString());
        }
        
        private void HandleLobbyMemberJoined(Lobby lobby, Friend friend)
        {
            if (friend.Id == SteamClient.SteamId) return;
            
            Plugin.Log.LogInfo($"Player joined lobby: {friend.Name} ({friend.Id})");
            
            // Pre-accept P2P session before sending any data
            SteamNetworking.AcceptP2PSessionWithUser(friend.Id);
            
            if (!_connectedPeers.Contains(friend.Id))
            {
                AcceptPeer(friend.Id);
            }
            UpdateRichPresence();
            OnPlayerJoined?.Invoke(friend);
            _onPlayerJoinedString?.Invoke(friend.Name);
        }
        
        private void HandleLobbyMemberLeave(Lobby lobby, Friend friend)
        {
            Plugin.Log.LogInfo($"Player left lobby: {friend.Name}");
            
            bool wasHost = friend.Id == lobby.Owner.Id;
            
            OnPlayerLeft?.Invoke(friend);
            _onPlayerLeftString?.Invoke(friend.Name);
            RemovePeer(friend.Id);
            UpdateRichPresence();
            
            // Host migration: if the host left and we're still in the lobby
            if (wasHost && IsInLobby && !IsHost)
            {
                // Check if we should become the new host
                // Steam automatically assigns a new owner, check if it's us
                // Need to re-fetch lobby data
                CheckHostMigration();
            }
        }
        
        private async void CheckHostMigration()
        {
            // Small delay to let Steam update lobby ownership
            await System.Threading.Tasks.Task.Delay(500);
            
            if (!IsInLobby) return;
            
            // Re-check lobby owner
            if (CurrentLobby.Owner.Id == SteamClient.SteamId && !IsHost)
            {
                Plugin.LogDebug("Host migration: We are now the lobby owner!");
                IsHost = true;
                
                // Notify other peers
                var writer = new PacketWriter(16);
                writer.Put(TRANSPORT_HOST_MIGRATION);
                SendToAll(writer.GetBytes(), true);
                
                OnBecameHost?.Invoke();
            }
        }
        
        private void HandleGameLobbyJoinRequested(Lobby lobby, SteamId friendId)
        {
            Plugin.LogDebug($"=== STEAM JOIN REQUESTED === lobby={lobby.Id}, friend={friendId}");
            
            if (lobby.Id.Value == 0)
            {
                Plugin.Log.LogWarning("Invalid lobby ID in join request");
                OnJoinFailed?.Invoke("Invalid lobby - try using lobby code instead");
                return;
            }
            
            if (IsRunning || IsInLobby || IsJoining)
            {
                Plugin.Log.LogWarning($"Already in session (Running={IsRunning}, InLobby={IsInLobby}, Joining={IsJoining})");
                OnJoinFailed?.Invoke("Already in a session - disconnect first");
                return;
            }
            
            IsRunning = true;
            IsHost = false;
            IsJoining = true;
            
            Plugin.LogDebug($"Joining lobby {lobby.Id} via Steam overlay...");
            JoinLobbyAsync(lobby.Id);
        }
        
        private void HandleRichPresenceJoinRequested(Friend friend, string connectString)
        {
            // Player clicked "Join Game" from friend list using rich presence connect string
            Plugin.LogDebug($"Rich presence join requested from {friend.Name}: {connectString}");
            
            // Parse the connect string - format: +connect_lobby <lobby_id>
            if (string.IsNullOrEmpty(connectString))
            {
                Plugin.Log.LogWarning("Empty connect string in rich presence join");
                return;
            }
            
            // Extract lobby ID from connect string
            string[] parts = connectString.Split(' ');
            if (parts.Length >= 2 && parts[0] == "+connect_lobby")
            {
                if (ulong.TryParse(parts[1], out ulong lobbyId))
                {
                    // Check if already in a session
                    if (IsRunning || IsInLobby || IsJoining)
                    {
                        Plugin.Log.LogWarning($"Already in a session, ignoring rich presence join");
                        OnJoinFailed?.Invoke("Already in a session - disconnect first");
                        return;
                    }
                    
                    IsRunning = true;
                    IsHost = false;
                    IsJoining = true;
                    
                    Plugin.LogDebug($"Joining lobby {lobbyId} via rich presence...");
                    JoinLobbyAsync(lobbyId);
                }
                else
                {
                    Plugin.Log.LogWarning($"Invalid lobby ID in connect string: {parts[1]}");
                }
            }
            else
            {
                Plugin.Log.LogWarning($"Unknown connect string format: {connectString}");
            }
        }
        
        private void CheckCommandLineJoin()
        {
            string[] args = Environment.GetCommandLineArgs();
            Plugin.LogDebug($"Command line args: {string.Join(" ", args)}");
            
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "+connect_lobby" && i + 1 < args.Length)
                {
                    if (ulong.TryParse(args[i + 1], out ulong lobbyId))
                    {
                        Plugin.LogDebug($"Found lobby ID in command line: {lobbyId}");
                        _pendingJoinLobbyId = lobbyId;
                    }
                }
            }
        }
        
        private ulong _pendingJoinLobbyId = 0;
        
        public void ProcessPendingJoin()
        {
            if (_pendingJoinLobbyId != 0 && !IsRunning && !IsInLobby && !IsJoining)
            {
                ulong lobbyId = _pendingJoinLobbyId;
                _pendingJoinLobbyId = 0;
                
                Plugin.LogDebug($"Processing pending join for lobby {lobbyId}");
                IsRunning = true;
                IsHost = false;
                IsJoining = true;
                JoinLobbyAsync(lobbyId);
            }
        }
        
        #endregion
        
        // Helper to get lobby ID for sharing
        public string GetLobbyId()
        {
            return IsInLobby ? CurrentLobby.Id.Value.ToString() : "";
        }
        
        /// <summary>
        /// Called when this client becomes the host (via migration)
        /// </summary>
        public void BecomeHost()
        {
            bool becameHost = IsInLobby && CurrentLobby.Owner.Id == SteamClient.SteamId && !IsHost;
            IsHost = IsInLobby && CurrentLobby.Owner.Id == SteamClient.SteamId;
            if (becameHost)
            {
                Plugin.LogDebug("BecomeHost confirmed by Steam lobby ownership");
                OnBecameHost?.Invoke();
            }
        }
        
        /// <summary>
        /// Opens Steam overlay to invite friends to the current lobby
        /// </summary>
        public void InviteFriends()
        {
            if (!IsInLobby)
            {
                Plugin.Log.LogWarning("Cannot invite friends - not in a lobby");
                return;
            }
            
            // Open Steam overlay with invite dialog
            SteamFriends.OpenGameInviteOverlay(CurrentLobby.Id);
            Plugin.LogDebug("Opened Steam invite overlay");
        }
        
        /// <summary>
        /// Get the current Steam user's name
        /// </summary>
        public string GetPlayerName()
        {
            return SteamClient.IsValid ? SteamClient.Name : "Unknown";
        }
        
        /// <summary>
        /// Get connected player names
        /// </summary>
        public List<string> GetConnectedPlayerNames()
        {
            var names = new List<string>();
            if (!IsInLobby) return names;
            
            foreach (var member in CurrentLobby.Members)
            {
                if (member.Id != SteamClient.SteamId)
                {
                    names.Add(member.Name);
                }
            }
            return names;
        }
        
        #region Rich Presence
        
        /// <summary>
        /// Update Steam Rich Presence to show multiplayer status
        /// </summary>
        public void UpdateRichPresence()
        {
            if (!_initialized) return;
            
            try
            {
                if (IsInLobby)
                {
                    int playerCount = _connectedPeers.Count + 1;
                    string status = IsHost ? "Hosting" : "In";
                    
                    // Basic rich presence - shows in Steam friends list
                    SteamFriends.SetRichPresence("status", $"{status} Co-op ({playerCount}P)");
                    SteamFriends.SetRichPresence("steam_player_group", CurrentLobby.Id.ToString());
                    SteamFriends.SetRichPresence("steam_player_group_size", playerCount.ToString());
                    
                    // CRITICAL: Set "connect" key to enable "Join Game" button on friend profiles
                    // Format: +connect_lobby <lobby_id> - Steam will pass this to HandleGameLobbyJoinRequested
                    SteamFriends.SetRichPresence("connect", $"+connect_lobby {CurrentLobby.Id}");
                    
                    Plugin.LogDebug($"Rich presence: {status} Co-op ({playerCount}P), connect=+connect_lobby {CurrentLobby.Id}");
                }
                else
                {
                    ClearRichPresence();
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Failed to update rich presence: {ex.Message}");
            }
        }
        
        /// <summary>
        /// Clear rich presence when not in multiplayer
        /// </summary>
        public void ClearRichPresence()
        {
            if (!_initialized) return;
            try
            {
                SteamFriends.ClearRichPresence();
            }
            catch { }
        }
        
        #endregion
        
        #region Friends List
        
        /// <summary>
        /// Data about a friend who is playing Crawlspace 2
        /// </summary>
        public class FriendGameInfo
        {
            public Friend Friend;
            public string Name;
            public SteamId SteamId;
            public bool IsInGame;
            public bool IsJoinable;
            public ulong LobbyId;
            public string Status;
        }
        
        /// <summary>
        /// Invite a specific friend to the current lobby (no Steam overlay needed)
        /// </summary>
        public bool InviteFriend(SteamId friendId)
        {
            if (!IsInLobby)
            {
                Plugin.Log.LogWarning("Cannot invite friend - not in a lobby");
                return false;
            }
            
            bool result = CurrentLobby.InviteFriend(friendId);
            Plugin.LogDebug($"Invited {friendId} to lobby: {(result ? "success" : "failed")}");
            return result;
        }
        
        /// <summary>
        /// Get all online Steam friends (not just ones playing this game)
        /// </summary>
        public List<FriendGameInfo> GetAllOnlineFriends()
        {
            var result = new List<FriendGameInfo>();
            if (!_initialized) return result;
            
            try
            {
                foreach (var friend in SteamFriends.GetFriends())
                {
                    if (!friend.IsOnline) continue;
                    
                    var info = new FriendGameInfo
                    {
                        Friend = friend,
                        Name = friend.Name,
                        SteamId = friend.Id,
                        IsInGame = friend.IsPlayingThisGame,
                        IsJoinable = false,
                        LobbyId = 0,
                        Status = friend.IsPlayingThisGame ? "Playing Crawlspace 2" : "Online"
                    };
                    
                    // Check if joinable
                    if (friend.IsPlayingThisGame)
                    {
                        string connectStr = friend.GetRichPresence("connect");
                        if (!string.IsNullOrEmpty(connectStr) && connectStr.StartsWith("+connect_lobby"))
                        {
                            string[] parts = connectStr.Split(' ');
                            if (parts.Length >= 2 && ulong.TryParse(parts[1], out ulong lobbyId))
                            {
                                info.IsJoinable = true;
                                info.LobbyId = lobbyId;
                                info.Status = "In Lobby - Joinable";
                            }
                        }
                        
                        string status = friend.GetRichPresence("status");
                        if (!string.IsNullOrEmpty(status))
                            info.Status = status;
                    }
                    
                    result.Add(info);
                }
                
                // Sort: playing this game first, then by name
                result.Sort((a, b) =>
                {
                    if (a.IsInGame != b.IsInGame) return b.IsInGame.CompareTo(a.IsInGame);
                    if (a.IsJoinable != b.IsJoinable) return b.IsJoinable.CompareTo(a.IsJoinable);
                    return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Error getting friends list: {ex.Message}");
            }
            
            return result;
        }
        
        /// <summary>
        /// Get list of friends who are currently playing Crawlspace 2
        /// </summary>
        public List<FriendGameInfo> GetFriendsPlayingGame()
        {
            var result = new List<FriendGameInfo>();
            if (!_initialized) return result;
            
            try
            {
                // Get all online friends
                foreach (var friend in SteamFriends.GetFriends())
                {
                    // Check if friend is online and playing a game
                    if (!friend.IsOnline && !friend.IsPlayingThisGame) continue;
                    
                    // Check if they're playing Crawlspace 2 (same app ID)
                    if (friend.IsPlayingThisGame)
                    {
                        var info = new FriendGameInfo
                        {
                            Friend = friend,
                            Name = friend.Name,
                            SteamId = friend.Id,
                            IsInGame = true,
                            IsJoinable = false,
                            LobbyId = 0,
                            Status = "Playing"
                        };
                        
                        // Check if they have a joinable lobby via rich presence
                        string connectStr = friend.GetRichPresence("connect");
                        if (!string.IsNullOrEmpty(connectStr) && connectStr.StartsWith("+connect_lobby"))
                        {
                            string[] parts = connectStr.Split(' ');
                            if (parts.Length >= 2 && ulong.TryParse(parts[1], out ulong lobbyId))
                            {
                                info.IsJoinable = true;
                                info.LobbyId = lobbyId;
                                info.Status = "In Lobby - Joinable";
                            }
                        }
                        
                        // Get their status from rich presence
                        string status = friend.GetRichPresence("status");
                        if (!string.IsNullOrEmpty(status))
                        {
                            info.Status = status;
                        }
                        
                        result.Add(info);
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Error getting friends list: {ex.Message}");
            }
            
            return result;
        }
        
        /// <summary>
        /// Join a friend's game via their lobby ID
        /// </summary>
        public void JoinFriendGame(ulong lobbyId)
        {
            if (lobbyId == 0)
            {
                Plugin.Log.LogWarning("Cannot join friend - no lobby ID");
                return;
            }
            
            Plugin.LogDebug($"Joining friend's lobby: {lobbyId}");
            JoinLobby(lobbyId);
        }
        
        #endregion
    }
}
