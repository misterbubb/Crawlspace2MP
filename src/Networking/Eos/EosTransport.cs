using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Crawlspace2MP
{
    /// <summary>
    /// Internet play for PC and Quest together through Epic Online Services. Nobody needs an Epic account: each
    /// device signs in anonymously. Players find each other by lobby code or in the list of public games, and
    /// then every player talks to every other one directly or through Epic's relays, like the Steam transport.
    /// </summary>
    public sealed class EosTransport : INetworkTransport
    {
        private const string KeyVersion = "VERSION", KeyHost = "HOST", KeyCode = "CODE", KeyListed = "LISTED", KeyLocked = "LOCKED";
        private const byte ChannelControl = 0, ChannelReliable = 1, ChannelUnreliable = 2;
        private const byte MsgHello = 1, MsgHelloReply = 2, MsgPing = 3, MsgPong = 4;

        private const double SignInTimeout = 25, HelloInterval = 2, PingInterval = 2, SearchInterval = 6;
        /// <summary>A connection now and then opens in one direction only. Opening it again after this long repairs it.</summary>
        private const double ReconnectAfter = 10, ReconnectInterval = 25;
        /// <summary>Leaves the second attempt as long as Epic may need for a slow connection.</summary>
        private const double JoinTimeout = ReconnectAfter + ReconnectInterval;
        private const int MaxPacketsPerUpdate = 1024;

        private readonly IEosBackend _backend;
        private readonly string _playerName, _version;
        private readonly Func<double> _now;
        private readonly Random _random = new Random(Guid.NewGuid().GetHashCode());
        private readonly EosPackets _packets = new EosPackets();

        private bool _started, _ready, _signedIn, _signingIn;
        private double _signInDeadline;
        private Action _whenSignedIn;

        // Changes with every session, so an answer that arrives after leaving is recognized as stale.
        private int _session;
        private string _lobbyId = "", _code = "", _hostUser = "", _hostName = "";
        private double _joinDeadline, _nextPing, _nextSearch;
        private bool _searching;
        private List<JoinableGame> _games = new List<JoinableGame>();

        private sealed class Peer { public int Id; public string User, Name; public ulong PlayerId; public int Ping; }
        private readonly Dictionary<int, Peer> _peers = new Dictionary<int, Peer>();
        private readonly Dictionary<string, Peer> _byUser = new Dictionary<string, Peer>();
        private sealed class Greeting { public double NextHello, Reconnect; }
        /// <summary>Lobby members we have not exchanged hellos with yet.</summary>
        private readonly Dictionary<string, Greeting> _greeting = new Dictionary<string, Greeting>();
        /// <summary>Hellos that arrived before the lobby told us about their sender.</summary>
        private readonly Dictionary<string, string> _early = new Dictionary<string, string>();
        private readonly Dictionary<byte, int> _failuresByType = new Dictionary<byte, int>();
        private int _nextPeerId = 1, _sendFailures;

        public EosTransport(IEosBackend backend, string playerName, string version, Func<double> clock = null)
        {
            _backend = backend;
            _playerName = string.IsNullOrWhiteSpace(playerName) ? "Player" : playerName.Trim();
            if (_playerName.Length > 32) _playerName = _playerName.Substring(0, 32);
            _version = version;
            var watch = Stopwatch.StartNew();
            _now = clock ?? (() => watch.Elapsed.TotalSeconds);
        }

        // ------------------------------------------------------------------ state

        public TransportKind Kind => TransportKind.Online;
        public string DisplayName => "Online";
        public bool SupportsSteamVoice => false;
        public bool IsRunning { get; private set; }
        public bool IsHost { get; private set; }
        public bool IsJoining { get; private set; }
        public bool IsInLobby => _lobbyId.Length > 0;
        public bool IsLobbyLocked { get; private set; }
        public bool IsConnected => _peers.Count > 0;
        public bool IsLobbyOwner => IsInLobby && _hostUser == _backend.LocalUser;
        public int ConnectedPeerCount => _peers.Count;
        public int Ping { get; private set; }
        public ulong LocalPlayerId => _signedIn ? PlayerId(_backend.LocalUser) : 0UL;
        public ulong GetPeerPlayerId(int peerId) => _peers.TryGetValue(peerId, out var p) ? p.PlayerId : 0UL;
        public bool IsPeerHost(int peerId) => IsInLobby && _peers.TryGetValue(peerId, out var p) && p.User == _hostUser;
        public string GetHostName() => _hostName;
        public string GetPlayerName() => _playerName;
        public string GetLobbyId() => IsInLobby ? _code : "";
        public List<string> GetConnectedPlayerNames()
        {
            var names = new List<string>();
            foreach (var p in _peers.Values) names.Add(p.Name);
            return names;
        }

        public event Action<int> OnPeerConnected;
        public event Action<int> OnPeerDisconnected;
        public event Action<int, PacketReader> OnDataReceived;
        public event Action<string> OnLobbyCreated;
        public event Action<string> OnLobbyJoined;
        public event Action<string> OnJoinFailed;
        public event Action OnLobbyLeft;
        public event Action<string> OnPlayerJoined;
        public event Action<string> OnPlayerLeft;
        public event Action OnBecameHost;
#pragma warning disable 67 // Mismatched versions are refused before joining.
        public event Action<string> OnVersionMismatch;
#pragma warning restore 67

        // ------------------------------------------------------------------ lifecycle

        public string StartProblem { get; private set; }

        /// <summary>Returns at once. The library starts over the next updates, and whatever the player does until then waits for it.</summary>
        public bool Initialize()
        {
            if (StartProblem != null) return false;
            if (!_started)
            {
                _started = true;
                _backend.MemberChanged += HandleMemberChanged;
                _backend.PeerRequested += HandlePeerRequested;
                _backend.PeerClosed += HandlePeerClosed;
                _backend.SignedOut += HandleSignedOut;
            }
            SignIn();
            return true;
        }

        public void Shutdown() => End(null);
        public void Disconnect() => End(null);

        /// <summary>Stops listening to Epic's library. Call when switching to another transport.</summary>
        public void Dispose()
        {
            End(null);
            if (!_started) return;
            _started = false;
            _whenSignedIn = null;
            _backend.MemberChanged -= HandleMemberChanged;
            _backend.PeerRequested -= HandlePeerRequested;
            _backend.PeerClosed -= HandlePeerClosed;
            _backend.SignedOut -= HandleSignedOut;
        }

        private void ContinueStarting()
        {
            var state = _backend.Start(out string error);
            if (state == EosStart.Working) return;
            if (state == EosStart.Ready) { _ready = true; SignIn(); return; }
            Plugin.Log?.LogError($"[EOS] Could not start: {error}");
            StartProblem = error;
            _whenSignedIn = null;
            if (IsRunning) End("Online play is not available");
        }

        private void SignIn()
        {
            if (!_ready || _signedIn || _signingIn) return;
            _signingIn = true;
            _signInDeadline = _now() + SignInTimeout;
            Plugin.LogDebug("[EOS] Signing in");
            _backend.Login(_playerName, error =>
            {
                bool wasWaiting = _signingIn;
                _signingIn = false;
                if (error != null) { if (wasWaiting) SignInFailed(error); return; }
                _signedIn = true;
                Plugin.Log?.LogInfo("[EOS] Signed in");
                var next = _whenSignedIn;
                _whenSignedIn = null;
                next?.Invoke();
            });
        }

        private void SignInFailed(string reason)
        {
            _whenSignedIn = null;
            Plugin.Log?.LogError($"[EOS] Sign-in failed: {reason}");
            if (IsRunning) End($"Could not reach the online service ({reason})");
        }

        private void HandleSignedOut(string reason)
        {
            _signedIn = false;
            Plugin.Log?.LogWarning($"[EOS] Signed out: {reason}");
            if (IsRunning) End("Lost connection to the online service");
        }

        private void WhenSignedIn(Action action)
        {
            if (_signedIn) { action(); return; }
            _whenSignedIn = action;
            SignIn();
        }

        public void Update()
        {
            if (!_started || StartProblem != null) return;
            if (!_ready) { ContinueStarting(); return; }
            _backend.Tick();
            double now = _now();

            if (_signingIn && now > _signInDeadline)
            {
                _signingIn = false;
                SignInFailed("no answer");
            }
            if (!IsInLobby) return;

            ReceivePackets();
            if (!IsInLobby) return;

            foreach (string user in new List<string>(_greeting.Keys))
            {
                var greeting = _greeting[user];
                if (now >= greeting.Reconnect)
                {
                    // Someone who joined and left at the same moment.
                    if (!_backend.GetMembers(_lobbyId).Contains(user)) { _greeting.Remove(user); _backend.ClosePeer(user); continue; }
                    Reconnect(user, greeting);
                }
                if (now < greeting.NextHello) continue;
                greeting.NextHello = now + HelloInterval;
                _backend.AcceptPeer(user);
                SendHello(user, false);
            }
            if (IsJoining && now > _joinDeadline) { End("Could not connect to the host"); return; }
            if (now >= _nextPing)
            {
                _nextPing = now + PingInterval;
                var writer = new PacketWriter(16);
                writer.Put(MsgPing);
                writer.Put(now);
                foreach (var peer in _peers.Values) SendControl(peer.User, writer, false);
            }
        }

        // ------------------------------------------------------------------ hosting and joining

        /// <summary>friendsOnly hides the game from the public list; it can then be joined only with its code.</summary>
        public void StartHost(int port = 0, int maxPlayers = 4, bool friendsOnly = true)
        {
            if (IsRunning) return;
            if (!Initialize()) { OnJoinFailed?.Invoke("Online play is not available"); return; }
            IsRunning = IsHost = true;
            int session = ++_session;
            string code = _random.Next(10000000, 100000000).ToString();
            var attributes = new Dictionary<string, string>
            {
                [KeyVersion] = _version, [KeyHost] = _playerName, [KeyCode] = code,
                [KeyListed] = friendsOnly ? "0" : "1", [KeyLocked] = "0"
            };
            WhenSignedIn(() =>
            {
                if (session != _session) return;
                _backend.CreateLobby(Math.Min(10, Math.Max(2, maxPlayers)), attributes, (error, lobbyId) =>
                {
                    if (session != _session) { if (error == null) _backend.LeaveLobby(lobbyId); return; }
                    if (error != null) { End($"Could not create a game ({error})"); return; }
                    _lobbyId = lobbyId;
                    _code = code;
                    _hostUser = _backend.LocalUser;
                    _hostName = _playerName;
                    Plugin.Log?.LogInfo($"[EOS] Hosting a {(friendsOnly ? "code-only" : "public")} game");
                    OnLobbyCreated?.Invoke(code);
                });
            });
        }

        public void Connect(string address, int port) => JoinLobby(address);

        public void JoinLobby(string code)
        {
            if (IsRunning) { OnJoinFailed?.Invoke("Already in a session - disconnect first"); return; }
            code = (code ?? "").Trim();
            if (code.Length != 8 || !uint.TryParse(code, out _)) { OnJoinFailed?.Invoke("Invalid lobby code"); return; }
            if (!Initialize()) { OnJoinFailed?.Invoke("Online play is not available"); return; }
            IsRunning = IsJoining = true;
            int session = ++_session;
            WhenSignedIn(() =>
            {
                if (session != _session) return;
                _backend.FindLobbies(KeyCode, code, (error, found) =>
                {
                    if (session != _session) return;
                    if (error != null) { End($"Could not look up that code ({error})"); return; }
                    if (found.Count == 0) { End("No game found with that code"); return; }
                    var lobby = found[0];
                    if (lobby.Get(KeyVersion) != _version)
                    {
                        End($"Version mismatch! Host has v{lobby.Get(KeyVersion)}, you have v{_version}");
                        return;
                    }
                    if (lobby.Get(KeyLocked) == "1") { End("That game is in the middle of a night"); return; }
                    if (lobby.Members >= lobby.MaxMembers) { End("Lobby is full"); return; }
                    _backend.JoinLobby(lobby, (joinError, lobbyId) =>
                    {
                        if (session != _session) { if (joinError == null) _backend.LeaveLobby(lobbyId); return; }
                        if (joinError != null) { End($"Join failed ({joinError})"); return; }
                        Entered(lobbyId, code, lobby.Get(KeyHost));
                    });
                });
            });
        }

        private void Entered(string lobbyId, string code, string hostName)
        {
            _lobbyId = lobbyId;
            _code = code;
            _hostUser = _backend.GetOwner(lobbyId);
            _hostName = hostName;
            _joinDeadline = _now() + JoinTimeout;
            Plugin.Log?.LogInfo("[EOS] Entered the lobby, contacting players");
            foreach (string user in _backend.GetMembers(lobbyId)) Greet(user);
        }

        public void ProcessPendingJoin() { }

        public void LockLobby() => SetLocked(true);
        public void UnlockLobby() => SetLocked(false);
        private void SetLocked(bool locked)
        {
            if (!IsInLobby || !IsHost || IsLobbyLocked == locked) return;
            IsLobbyLocked = locked;
            UpdateLobby(KeyLocked, locked ? "1" : "0");
        }

        private void UpdateLobby(string key, string value) =>
            _backend.UpdateLobby(_lobbyId, new Dictionary<string, string> { [key] = value }, error =>
            {
                if (error != null) Plugin.Log?.LogWarning($"[EOS] Could not update the lobby ({key}): {error}");
            });

        public void BecomeHost() => CheckOwner();

        private void CheckOwner()
        {
            if (!IsInLobby) return;
            string owner = _backend.GetOwner(_lobbyId);
            if (string.IsNullOrEmpty(owner)) return;
            _hostUser = owner;
            bool mine = owner == _backend.LocalUser;
            if (mine == IsHost) return;
            IsHost = mine;
            if (!mine) return;
            _hostName = _playerName;
            Plugin.Log?.LogInfo("[EOS] This player is now the host");
            UpdateLobby(KeyHost, _playerName);
            OnBecameHost?.Invoke();
        }

        // ------------------------------------------------------------------ public games

        public List<JoinableGame> GetJoinableGames()
        {
            if (_signedIn && !IsRunning && !_searching && _now() >= _nextSearch)
            {
                _searching = true;
                _backend.FindLobbies(KeyListed, "1", (error, found) =>
                {
                    _searching = false;
                    _nextSearch = _now() + SearchInterval;
                    if (error != null) { Plugin.LogDebug($"[EOS] Search failed: {error}"); return; }
                    _games = Describe(found);
                });
            }
            return _games;
        }

        private List<JoinableGame> Describe(List<EosLobbyInfo> found)
        {
            var games = new List<JoinableGame>();
            foreach (var lobby in found)
            {
                if (!ulong.TryParse(lobby.Get(KeyCode), out ulong code)) continue;
                bool sameVersion = lobby.Get(KeyVersion) == _version, locked = lobby.Get(KeyLocked) == "1";
                bool full = lobby.Members >= lobby.MaxMembers;
                games.Add(new JoinableGame
                {
                    Name = lobby.Get(KeyHost), LobbyId = code, IsInGame = true,
                    IsJoinable = sameVersion && !locked && !full,
                    Status = !sameVersion ? "v" + lobby.Get(KeyVersion) : locked ? "In a night" : full ? "Full" : $"{lobby.Members} / {lobby.MaxMembers}"
                });
            }
            games.Sort((a, b) => b.IsJoinable.CompareTo(a.IsJoinable));
            return games;
        }

        public List<JoinableGame> GetInvitablePlayers() => new List<JoinableGame>();
        public bool InvitePlayer(ulong playerId) => false;
        public void InviteFriends() { }

        // ------------------------------------------------------------------ players

        private void HandleMemberChanged(string lobbyId, string user, EosMemberChange change)
        {
            if (!IsInLobby || lobbyId != _lobbyId) return;
            if (change == EosMemberChange.Promoted) { CheckOwner(); return; }
            if (change == EosMemberChange.Left)
            {
                if (user == _backend.LocalUser) { _lobbyId = ""; End("Disconnected from the game", true); return; }
                _greeting.Remove(user);
                _early.Remove(user);
                RemovePeer(user);
                if (IsJoining && user == _hostUser) { End("The host left"); return; }
                CheckOwner();
                return;
            }
            // Someone can find the lobby just before it locks.
            if (IsHost && IsLobbyLocked && !_byUser.ContainsKey(user) && user != _backend.LocalUser)
            {
                Plugin.Log?.LogInfo("[EOS] Refused a player who arrived during a night");
                _backend.Kick(_lobbyId, user);
                return;
            }
            Greet(user);
        }

        private void Greet(string user)
        {
            if (user == _backend.LocalUser || _byUser.ContainsKey(user)) return;
            _backend.AcceptPeer(user);
            StartGreeting(user);
            SendHello(user, false);
            if (_early.TryGetValue(user, out string name)) { _early.Remove(user); AddPeer(user, name); }
        }

        private void StartGreeting(string user) =>
            _greeting[user] = new Greeting { NextHello = _now() + HelloInterval, Reconnect = _now() + ReconnectAfter };

        /// <summary>Closes a connection that never got an answer. The next hello opens a new one, once the other side has closed theirs.</summary>
        private void Reconnect(string user, Greeting greeting)
        {
            Plugin.Log?.LogWarning($"[EOS] No answer from a player in the lobby after {ReconnectAfter} s, connecting again");
            _packets.Forget(user);
            _backend.ClosePeer(user);
            greeting.NextHello = _now() + HelloInterval;
            greeting.Reconnect = _now() + ReconnectInterval;
        }

        private void SendHello(string user, bool reply)
        {
            var writer = new PacketWriter(64);
            writer.Put(reply ? MsgHelloReply : MsgHello);
            writer.Put(_version);
            writer.Put(_playerName);
            SendControl(user, writer, true);
        }

        private void HandlePeerRequested(string user)
        {
            // The lobby may not have told us about this member yet. Until it does, only a hello is remembered.
            if (IsInLobby) _backend.AcceptPeer(user);
        }

        private void HandlePeerClosed(string user)
        {
            if (!IsInLobby || !_byUser.ContainsKey(user)) return;
            Plugin.Log?.LogWarning($"[EOS] Connection to {_byUser[user].Name} dropped");
            RemovePeer(user);
            // Still in the lobby: try to reach them again.
            if (_backend.GetMembers(_lobbyId).Contains(user)) StartGreeting(user);
        }

        private void AddPeer(string user, string name)
        {
            _greeting.Remove(user);
            if (_byUser.ContainsKey(user)) return;
            var peer = new Peer { Id = _nextPeerId++, User = user, Name = name, PlayerId = PlayerId(user) };
            _peers[peer.Id] = peer;
            _byUser[user] = peer;
            _sendFailures = 0;
            if (user == _hostUser) _hostName = name;
            Plugin.Log?.LogInfo($"[EOS] {name} connected as peer {peer.Id}");
            OnPeerConnected?.Invoke(peer.Id);
            if (IsJoining)
            {
                if (user != _hostUser) return;
                IsJoining = false;
                OnLobbyJoined?.Invoke(_code);
            }
            else OnPlayerJoined?.Invoke(name);
        }

        private void RemovePeer(string user)
        {
            _packets.Forget(user);
            _backend.ClosePeer(user);
            if (!_byUser.TryGetValue(user, out var peer)) return;
            _byUser.Remove(user);
            _peers.Remove(peer.Id);
            Plugin.Log?.LogInfo($"[EOS] {peer.Name} disconnected");
            OnPeerDisconnected?.Invoke(peer.Id);
            OnPlayerLeft?.Invoke(peer.Name);
        }

        private void End(string failure, bool lobbyGone = false)
        {
            string lobbyId = _lobbyId;
            bool wasInLobby = lobbyId.Length > 0 || lobbyGone;
            _session++;
            _lobbyId = "";
            _whenSignedIn = null;
            foreach (string user in new List<string>(_greeting.Keys)) _backend.ClosePeer(user);
            _greeting.Clear();
            _early.Clear();
            foreach (string user in new List<string>(_byUser.Keys)) RemovePeer(user);
            if (lobbyId.Length > 0) _backend.LeaveLobby(lobbyId);
            IsRunning = IsHost = IsJoining = IsLobbyLocked = false;
            _code = _hostUser = _hostName = "";
            Ping = 0;
            if (wasInLobby) OnLobbyLeft?.Invoke();
            if (failure != null)
            {
                Plugin.Log?.LogWarning($"[EOS] {failure}");
                OnJoinFailed?.Invoke(failure);
            }
        }

        // ------------------------------------------------------------------ messages

        public void SendToAll(byte[] data, bool reliable = true)
        {
            foreach (var peer in _peers.Values) Send(peer.User, reliable ? ChannelReliable : ChannelUnreliable, data, reliable);
        }

        public void SendTo(int peerId, byte[] data, bool reliable = true)
        {
            if (_peers.TryGetValue(peerId, out var peer)) Send(peer.User, reliable ? ChannelReliable : ChannelUnreliable, data, reliable);
        }

        private void SendControl(string user, PacketWriter writer, bool reliable) => Send(user, ChannelControl, writer.GetBytes(), reliable);

        private void Send(string user, byte channel, byte[] data, bool reliable)
        {
            if (_packets.Split(data, packet => _backend.SendPacket(user, channel, packet, reliable))) return;
            _sendFailures++;
            if (_sendFailures <= 3 || _sendFailures % 200 == 0)
                Plugin.Log?.LogWarning($"[EOS] Could not send {data.Length} bytes, type={(data.Length > 0 ? data[0] : 0)}, reliable={reliable} (x{_sendFailures})");
        }

        private void ReceivePackets()
        {
            for (int i = 0; i < MaxPacketsPerUpdate && IsInLobby; i++)
            {
                if (!_backend.ReceivePacket(out string user, out byte channel, out byte[] packet)) return;
                byte[] data = _packets.Receive(user, channel, packet);
                if (data == null || data.Length == 0) continue;
                _byUser.TryGetValue(user, out var peer);
                try
                {
                    if (channel == ChannelControl) HandleControl(user, peer, new PacketReader(data));
                    else if (peer != null) OnDataReceived?.Invoke(peer.Id, new PacketReader(data));
                }
                catch (Exception ex)
                {
                    // Full details for the first failures of each packet type, then stay quiet.
                    _failuresByType.TryGetValue(data[0], out int seen);
                    _failuresByType[data[0]] = seen + 1;
                    if (seen < 3) Plugin.Log?.LogError($"[EOS] Handling packet type {data[0]} ({data.Length} bytes, channel {channel}) failed: {ex}");
                }
            }
        }

        private void HandleControl(string user, Peer peer, PacketReader reader)
        {
            byte type = reader.GetByte();
            switch (type)
            {
                case MsgHello:
                case MsgHelloReply:
                    string version = reader.GetString(), name = reader.GetString();
                    if (name.Length > 32) name = name.Substring(0, 32);
                    if (version != _version)
                    {
                        Plugin.Log?.LogWarning($"[EOS] Ignoring a player with version {version}");
                        return;
                    }
                    if (peer == null && !_greeting.ContainsKey(user))
                    {
                        if (!_backend.GetMembers(_lobbyId).Contains(user))
                        {
                            if (_early.Count < 16) _early[user] = name;
                            return;
                        }
                        if (IsHost && IsLobbyLocked) return;
                    }
                    if (type == MsgHello) SendHello(user, true);
                    if (peer == null) AddPeer(user, name);
                    break;
                case MsgPing:
                    if (peer == null) return;
                    var writer = new PacketWriter(16);
                    writer.Put(MsgPong);
                    writer.Put(reader.GetDouble());
                    SendControl(user, writer, false);
                    break;
                case MsgPong:
                    if (peer == null) return;
                    // One way, like the Steam transport reports it.
                    peer.Ping = (int)Math.Max(0, Math.Min(9999, (_now() - reader.GetDouble()) * 500));
                    int worst = 0;
                    foreach (var p in _peers.Values) worst = Math.Max(worst, p.Ping);
                    Ping = worst;
                    break;
            }
        }

        /// <summary>A stable non-zero number for a product user id that every player works out the same way.</summary>
        internal static ulong PlayerId(string user)
        {
            ulong hash = 14695981039346656037UL;
            foreach (char c in user ?? "") hash = unchecked((hash ^ c) * 1099511628211UL);
            hash &= 0x3FFFFFFFFFFFFFFFUL;
            return hash == 0 ? 1UL : hash;
        }
    }
}
