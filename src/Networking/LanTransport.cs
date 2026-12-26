using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;

namespace Crawlspace2MP
{
    /// <summary>
    /// Same-network transport used by both the PC and the Quest build. No accounts or native libraries.
    /// The host relays everything: one TCP connection per client carries reliable messages, and UDP carries
    /// small unreliable ones. Socket work runs on background threads; events are raised only from Update().
    /// </summary>
    public sealed class LanTransport : INetworkTransport
    {
        public const int DefaultSessionPort = 27215;
        public const int DefaultDiscoveryPort = 27216;

        private const uint Magic = 0x504D3243; // "C2MP"
        private const byte ProtocolVersion = 1;
        private const int MaxMessage = 256 * 1024;
        private const int MaxDatagramPayload = 1150;
        private const int MaxQueuedMessages = 2048;
        private const int DropUnreliableAbove = 128;
        private const int HeartbeatMs = 1000;
        private const int TimeoutMs = 15000;
        private const int ConnectTimeoutMs = 6000;

        private const byte MsgHello = 1, MsgWelcome = 2, MsgReject = 3, MsgPeerJoined = 4, MsgPeerLeft = 5,
            MsgData = 6, MsgPing = 7, MsgPong = 8, MsgLeave = 9;
        private const byte UdpData = 1, UdpHello = 2, UdpHelloAck = 3;
        private const byte DiscoveryQuery = 1, DiscoveryReply = 2;

        private readonly string _playerName;
        private readonly string _version;
        private readonly int _sessionPort, _discoveryPort;
        private readonly ConcurrentQueue<Action> _main = new ConcurrentQueue<Action>();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly Random _random = new Random(Guid.NewGuid().GetHashCode());

        private Session _session;
        private Discovery _discovery;
        private int _nextPeerId = 1;
        private readonly Dictionary<int, Peer> _peers = new Dictionary<int, Peer>();
        private readonly Dictionary<ulong, int> _peerIds = new Dictionary<ulong, int>();
        private readonly Dictionary<byte, int> _failuresByType = new Dictionary<byte, int>();
        private string _hostName = "";
        private ulong _hostId;
        private ulong _lobbyId;

        private sealed class Peer { public ulong Id; public string Name; }

        public LanTransport(string playerName, string version, int sessionPort = DefaultSessionPort, int discoveryPort = DefaultDiscoveryPort)
        {
            _playerName = Trim(string.IsNullOrEmpty(playerName) ? "Player" : playerName, 32);
            _version = version;
            _sessionPort = sessionPort;
            _discoveryPort = discoveryPort;
            LocalPlayerId = NewId();
        }

        // ------------------------------------------------------------------ INetworkTransport state

        public bool IsRunning { get; private set; }
        public bool IsHost { get; private set; }
        public bool IsLobbyOwner => IsHost;
        public bool IsJoining { get; private set; }
        public bool IsInLobby { get; private set; }
        public bool IsLobbyLocked { get; private set; }
        public bool IsConnected => _peers.Count > 0;
        public int ConnectedPeerCount => _peers.Count;
        public int Ping => _session?.PingMs ?? 0;
        public ulong LocalPlayerId { get; }
        public TransportKind Kind => TransportKind.Wifi;
        public string DisplayName => "Wi-Fi";
        public bool SupportsSteamVoice => false;
        /// <summary>The UDP path is working, so unreliable packets are not falling back to TCP.</summary>
        public bool UdpReady => _session != null && _session.UdpReady;

        public ulong GetPeerPlayerId(int peerId) => _peers.TryGetValue(peerId, out var p) ? p.Id : 0UL;
        public bool IsPeerHost(int peerId) => IsInLobby && !IsHost && _peers.TryGetValue(peerId, out var p) && p.Id == _hostId;
        public string GetHostName() => _hostName;
        public string GetPlayerName() => _playerName;
        public string GetLobbyId() => IsInLobby ? _lobbyId.ToString() : "";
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
#pragma warning disable 67 // A LAN game ends with its host, and mismatched versions are refused at the door.
        public event Action<string> OnVersionMismatch;
        public event Action OnBecameHost;
#pragma warning restore 67

        // ------------------------------------------------------------------ lifecycle

        public string StartProblem => null;

        public bool Initialize()
        {
            if (_discovery == null)
            {
                _discovery = new Discovery(this);
                _discovery.Start();
            }
            return true;
        }

        public void Shutdown() => End(null);
        public void Disconnect() => End(null);

        /// <summary>Stops listening for games as well. Call when switching to another transport.</summary>
        public void Dispose()
        {
            End(null);
            _discovery?.Stop();
            _discovery = null;
        }

        public void Update()
        {
            // Bounded so that a burst after a scene load cannot stall one frame forever.
            for (int i = 0; i < 4096 && _main.TryDequeue(out var action); i++)
            {
                try { action(); }
                catch (Exception ex) { Plugin.Log?.LogError($"[LAN] Event handler failed: {ex}"); }
            }
        }

        public void StartHost(int port = 0, int maxPlayers = 4, bool friendsOnly = true)
        {
            Initialize();
            if (IsRunning) return;
            int usePort = port > 0 ? port : _sessionPort;
            try
            {
                var session = Session.Host(this, usePort, Math.Min(10, Math.Max(2, maxPlayers)));
                _session = session;
                IsRunning = IsHost = IsInLobby = true;
                IsLobbyLocked = false;
                _hostName = _playerName;
                _hostId = LocalPlayerId;
                IPAddress address = GetLocalAddress();
                _lobbyId = MakeLobbyId(address, session.Port);
                Plugin.Log?.LogInfo($"[LAN] Hosting on {address}:{session.Port}");
                OnLobbyCreated?.Invoke(_lobbyId.ToString());
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[LAN] Could not host on port {usePort}: {ex.Message}");
                End(null);
                OnJoinFailed?.Invoke($"Could not open port {usePort}");
            }
        }

        public void Connect(string address, int port)
        {
            Initialize();
            if (IsRunning || IsJoining) return;
            if (!IPAddress.TryParse(address, out var ip)) { OnJoinFailed?.Invoke("Invalid address"); return; }
            IsRunning = IsJoining = true;
            IsHost = false;
            _session = Session.Join(this, new IPEndPoint(ip, port > 0 ? port : _sessionPort));
        }

        public void JoinLobby(string lobbyId)
        {
            if (!ulong.TryParse(lobbyId, out ulong id) || !TryParseLobbyId(id, out var endpoint))
            {
                OnJoinFailed?.Invoke("Invalid lobby code");
                return;
            }
            Connect(endpoint.Address.ToString(), endpoint.Port);
        }

        public void ProcessPendingJoin() { }
        public void BecomeHost() { }
        public void LockLobby() { if (IsHost) { IsLobbyLocked = true; _session?.SetLocked(true); } }
        public void UnlockLobby() { if (IsHost) { IsLobbyLocked = false; _session?.SetLocked(false); } }
        public void InviteFriends() { }
        public bool InvitePlayer(ulong playerId) => false;
        public List<JoinableGame> GetInvitablePlayers() => new List<JoinableGame>();
        public List<JoinableGame> GetJoinableGames() => _discovery?.Snapshot() ?? new List<JoinableGame>();

        // ------------------------------------------------------------------ sending

        public void SendToAll(byte[] data, bool reliable = true)
        {
            if (_peers.Count > 0) _session?.Send(0UL, data, reliable);
        }

        public void SendTo(int peerId, byte[] data, bool reliable = true)
        {
            if (_peers.TryGetValue(peerId, out var peer)) _session?.Send(peer.Id, data, reliable);
        }

        // ------------------------------------------------------------------ main-thread session changes

        private void Post(Session from, Action action) => _main.Enqueue(() => { if (_session == from) action(); });

        private void Joined(ulong hostId, string hostName, IPEndPoint endpoint, List<Peer> roster)
        {
            IsJoining = false;
            IsInLobby = true;
            _hostId = hostId;
            _hostName = hostName;
            _lobbyId = MakeLobbyId(endpoint.Address, endpoint.Port);
            Plugin.Log?.LogInfo($"[LAN] Joined {hostName} at {endpoint}");
            foreach (var peer in roster) AddPeer(peer.Id, peer.Name, false);
            OnLobbyJoined?.Invoke(_lobbyId.ToString());
        }

        private void AddPeer(ulong id, string name, bool announce)
        {
            if (id == LocalPlayerId || _peerIds.ContainsKey(id)) return;
            int peerId = _nextPeerId++;
            _peers[peerId] = new Peer { Id = id, Name = name };
            _peerIds[id] = peerId;
            Plugin.Log?.LogInfo($"[LAN] {name} connected as peer {peerId}");
            OnPeerConnected?.Invoke(peerId);
            if (announce) OnPlayerJoined?.Invoke(name);
        }

        private void RemovePeer(ulong id)
        {
            if (!_peerIds.TryGetValue(id, out int peerId)) return;
            string name = _peers[peerId].Name;
            _peerIds.Remove(id);
            _peers.Remove(peerId);
            Plugin.Log?.LogInfo($"[LAN] {name} disconnected");
            OnPeerDisconnected?.Invoke(peerId);
            OnPlayerLeft?.Invoke(name);
        }

        private void Deliver(ulong from, byte[] data)
        {
            if (data.Length == 0 || !_peerIds.TryGetValue(from, out int peerId)) return;
            try { OnDataReceived?.Invoke(peerId, new PacketReader(data)); }
            catch (Exception ex)
            {
                // Full details for the first failures of each packet type, then stay quiet.
                _failuresByType.TryGetValue(data[0], out int seen);
                _failuresByType[data[0]] = seen + 1;
                if (seen < 3) Plugin.Log?.LogError($"[LAN] Handling packet type {data[0]} ({data.Length} bytes) from peer {peerId} failed: {ex}");
            }
        }

        private void End(string failure)
        {
            var session = _session;
            bool wasInLobby = IsInLobby;
            _session = null;
            session?.Close();
            foreach (ulong id in new List<ulong>(_peerIds.Keys)) RemovePeer(id);
            IsRunning = IsHost = IsJoining = IsInLobby = IsLobbyLocked = false;
            _hostName = "";
            _hostId = 0;
            _lobbyId = 0;
            if (wasInLobby) OnLobbyLeft?.Invoke();
            if (failure != null) OnJoinFailed?.Invoke(failure);
        }

        // ------------------------------------------------------------------ helpers

        private ulong NewId()
        {
            var b = new byte[8];
            _random.NextBytes(b);
            ulong id = BitConverter.ToUInt64(b, 0) & 0x3FFFFFFFFFFFFFFFUL;
            return id == 0 ? 1UL : id;
        }

        internal static ulong MakeLobbyId(IPAddress address, int port)
        {
            byte[] b = address.MapToIPv4().GetAddressBytes();
            return ((ulong)b[0] << 40) | ((ulong)b[1] << 32) | ((ulong)b[2] << 24) | ((ulong)b[3] << 16) | (ushort)port;
        }

        internal static bool TryParseLobbyId(ulong id, out IPEndPoint endpoint)
        {
            endpoint = null;
            int port = (int)(id & 0xFFFF);
            if (id >> 48 != 0 || port == 0 || id >> 16 == 0) return false;
            endpoint = new IPEndPoint(new IPAddress(new[] { (byte)(id >> 40), (byte)(id >> 32), (byte)(id >> 24), (byte)(id >> 16) }), port);
            return true;
        }

        private static string Trim(string s, int max) => s.Length <= max ? s : s.Substring(0, max);

        /// <summary>The address other devices on the network would use for this one.</summary>
        internal static IPAddress GetLocalAddress()
        {
            try
            {
                // Connecting a UDP socket sends nothing; it only asks the system which interface it would use.
                using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
                {
                    s.Connect("192.0.2.1", 9);
                    if (s.LocalEndPoint is IPEndPoint ep && !IPAddress.IsLoopback(ep.Address)) return ep.Address;
                }
            }
            catch { }
            return IPAddress.Loopback;
        }

        private static List<IPAddress> BroadcastAddresses()
        {
            var list = new List<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork || ua.IPv4Mask == null) continue;
                        byte[] a = ua.Address.GetAddressBytes(), m = ua.IPv4Mask.GetAddressBytes();
                        if (m[0] == 0) continue;
                        for (int i = 0; i < 4; i++) a[i] = (byte)(a[i] | ~m[i]);
                        var broadcast = new IPAddress(a);
                        if (!list.Contains(broadcast)) list.Add(broadcast);
                    }
                }
            }
            catch { } // Some Android versions refuse interface queries; 255.255.255.255 still works there.
            return list;
        }

        // Without this, Windows reports a peer's closed UDP port as an error on our next receive.
        private static void IgnoreUdpResets(Socket s)
        {
            try { s.IOControl(unchecked((int)0x9800000C), new byte[] { 0 }, null); } catch { }
        }

        private static Thread Run(string name, Action body)
        {
            var t = new Thread(() =>
            {
                try { body(); }
                catch (ObjectDisposedException) { }
                catch (Exception ex) { Plugin.LogDebug($"[LAN] {name} ended: {ex.GetType().Name}: {ex.Message}"); }
            }) { IsBackground = true, Name = "C2MP " + name };
            t.Start();
            return t;
        }

        // ================================================================== one TCP connection

        private sealed class Link
        {
            public readonly TcpClient Tcp;
            public ulong Id;
            public string Name;
            public ulong Token;
            public volatile bool Ready;
            public IPEndPoint Udp;
            public long LastHeard;
            private readonly NetworkStream _stream;
            private readonly BlockingCollection<byte[]> _out = new BlockingCollection<byte[]>();
            private int _closed;

            public Link(TcpClient tcp)
            {
                Tcp = tcp;
                tcp.NoDelay = true;
                tcp.SendTimeout = TimeoutMs;
                _stream = tcp.GetStream();
                Run("sender", () =>
                {
                    foreach (var frame in _out.GetConsumingEnumerable())
                    {
                        _stream.Write(frame, 0, frame.Length);
                    }
                });
            }

            public bool Closed => _closed != 0;
            public int Backlog => _out.Count;

            public bool Send(byte type, byte[] body)
            {
                if (Closed) return false;
                if (_out.Count > MaxQueuedMessages) { Close(); return false; }
                var frame = new byte[5 + body.Length];
                BitConverter.GetBytes(body.Length + 1).CopyTo(frame, 0);
                frame[4] = type;
                Buffer.BlockCopy(body, 0, frame, 5, body.Length);
                try { _out.Add(frame); return true; }
                catch (InvalidOperationException) { return false; }
            }

            public byte[] Receive(out byte type)
            {
                byte[] head = ReadExact(4);
                int length = BitConverter.ToInt32(head, 0);
                if (length < 1 || length > MaxMessage) throw new IOException($"bad frame length {length}");
                byte[] frame = ReadExact(length);
                type = frame[0];
                var body = new byte[length - 1];
                Buffer.BlockCopy(frame, 1, body, 0, body.Length);
                return body;
            }

            private byte[] ReadExact(int count)
            {
                var b = new byte[count];
                int got = 0;
                while (got < count)
                {
                    int n = _stream.Read(b, got, count - got);
                    if (n <= 0) throw new IOException("connection closed");
                    got += n;
                }
                return b;
            }

            /// <summary>Lets queued frames go out, then closes.</summary>
            public void CloseGently()
            {
                try { _out.CompleteAdding(); } catch { }
                Run("closer", () =>
                {
                    for (int i = 0; i < 20 && _out.Count > 0; i++) Thread.Sleep(10);
                    Thread.Sleep(50);
                    Close();
                });
            }

            public void Close()
            {
                if (Interlocked.Exchange(ref _closed, 1) != 0) return;
                try { _out.CompleteAdding(); } catch { }
                try { Tcp.Close(); } catch { }
            }
        }

        // ================================================================== a hosted or joined game

        private sealed class Session
        {
            private readonly LanTransport _owner;
            private readonly bool _isHost;
            private readonly int _maxPlayers;
            private readonly ConcurrentDictionary<ulong, Link> _links = new ConcurrentDictionary<ulong, Link>();
            private readonly object _rosterLock = new object();
            private TcpListener _listener;
            private Socket _udp;
            private Link _server;
            private IPEndPoint _serverEndpoint;
            private volatile bool _closed, _locked, _udpReady;
            private volatile int _ping;

            public int Port { get; private set; }
            public int PingMs => _ping;
            public bool UdpReady => _isHost || _udpReady;
            public int PlayerCount => _links.Count + 1;
            public int MaxPlayers => _maxPlayers;
            public bool Locked => _locked;
            public void SetLocked(bool locked) => _locked = locked;

            private Session(LanTransport owner, bool isHost, int maxPlayers)
            {
                _owner = owner;
                _isHost = isHost;
                _maxPlayers = maxPlayers;
            }

            public static Session Host(LanTransport owner, int port, int maxPlayers)
            {
                var s = new Session(owner, true, maxPlayers);
                s._listener = new TcpListener(IPAddress.Any, port);
                s._listener.Start();
                s.Port = ((IPEndPoint)s._listener.LocalEndpoint).Port;
                try { s.OpenUdp(s.Port); }
                catch { s._listener.Stop(); throw; }
                Run("accept", s.AcceptLoop);
                Run("udp", s.UdpLoop);
                Run("heartbeat", s.HeartbeatLoop);
                return s;
            }

            public static Session Join(LanTransport owner, IPEndPoint endpoint)
            {
                var s = new Session(owner, false, 0) { _serverEndpoint = endpoint };
                Run("client", s.ClientLoop);
                return s;
            }

            private void OpenUdp(int port)
            {
                _udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                IgnoreUdpResets(_udp);
                _udp.Bind(new IPEndPoint(IPAddress.Any, port));
            }

            public void Close()
            {
                if (_closed) return;
                _closed = true;
                try { _listener?.Stop(); } catch { }
                if (_server != null) { _server.Send(MsgLeave, new byte[0]); _server.CloseGently(); }
                foreach (var link in _links.Values) { link.Send(MsgLeave, new byte[0]); link.CloseGently(); }
                try { _udp?.Close(); } catch { }
            }

            // ---- sending

            public void Send(ulong target, byte[] data, bool reliable)
            {
                if (_closed || data == null || data.Length == 0) return;
                if (_isHost) Route(_owner.LocalPlayerId, target, data, reliable);
                else if (_server != null) Transmit(_server, target, data, reliable, toServer: true);
            }

            /// <summary>Host only: pass a message on to one client, or to all but its sender.</summary>
            private void Route(ulong from, ulong target, byte[] data, bool reliable)
            {
                if (target != 0)
                {
                    if (_links.TryGetValue(target, out var one) && one.Ready) Transmit(one, from, data, reliable, toServer: false);
                    return;
                }
                foreach (var link in _links.Values)
                    if (link.Ready && link.Id != from) Transmit(link, from, data, reliable, toServer: false);
            }

            private void Transmit(Link link, ulong address, byte[] data, bool reliable, bool toServer)
            {
                if (!reliable)
                {
                    var endpoint = toServer ? (_udpReady ? _serverEndpoint : null) : link.Udp;
                    if (endpoint != null && data.Length <= MaxDatagramPayload)
                    {
                        var packet = new byte[21 + data.Length];
                        BitConverter.GetBytes(Magic).CopyTo(packet, 0);
                        packet[4] = UdpData;
                        BitConverter.GetBytes(link.Token).CopyTo(packet, 5);
                        BitConverter.GetBytes(address).CopyTo(packet, 13);
                        Buffer.BlockCopy(data, 0, packet, 21, data.Length);
                        try { _udp.SendTo(packet, endpoint); } catch { }
                        return;
                    }
                    // Too big for one datagram, or UDP is blocked. Use TCP, but never let stale frames pile up.
                    if (link.Backlog > DropUnreliableAbove) return;
                }
                var body = new byte[9 + data.Length];
                BitConverter.GetBytes(address).CopyTo(body, 0);
                body[8] = (byte)(reliable ? 1 : 0);
                Buffer.BlockCopy(data, 0, body, 9, data.Length);
                link.Send(MsgData, body);
            }

            // ---- host

            private void AcceptLoop()
            {
                while (!_closed)
                {
                    TcpClient tcp;
                    try { tcp = _listener.AcceptTcpClient(); }
                    catch when (_closed) { return; }
                    Run("client link", () => ServeClient(tcp));
                }
            }

            private void ServeClient(TcpClient tcp)
            {
                var link = new Link(tcp) { LastHeard = _owner._clock.ElapsedMilliseconds };
                bool registered = false;
                try
                {
                    tcp.ReceiveTimeout = ConnectTimeoutMs;
                    byte[] hello = link.Receive(out byte type);
                    var r = new PacketReader(hello);
                    if (type != MsgHello || (uint)r.GetInt() != Magic) return;
                    byte protocol = r.GetByte();
                    ulong id = (ulong)r.GetLong();
                    string name = Trim(r.GetString(), 32), version = Trim(r.GetString(), 32);
                    string reject = null;
                    if (protocol != ProtocolVersion || version != _owner._version) reject = $"Version mismatch: host has v{_owner._version}, you have v{version}";
                    else if (_locked) reject = "That game is in the middle of a night";

                    lock (_rosterLock)
                    {
                        if (reject == null && PlayerCount >= _maxPlayers) reject = "Lobby is full";
                        if (reject == null && (id == 0 || id == _owner.LocalPlayerId || _links.ContainsKey(id))) reject = "Already connected";
                        if (reject == null)
                        {
                            link.Id = id;
                            link.Name = name;
                            link.Token = _owner.NewId();
                            var w = new PacketWriter(256);
                            w.Put((long)link.Token);
                            w.Put((long)_owner.LocalPlayerId);
                            w.Put(_owner._playerName);
                            w.Put(_links.Count);
                            foreach (var other in _links.Values) { w.Put((long)other.Id); w.Put(other.Name); }
                            link.Send(MsgWelcome, w.GetBytes());
                            var joined = new PacketWriter(64);
                            joined.Put((long)id);
                            joined.Put(name);
                            foreach (var other in _links.Values) other.Send(MsgPeerJoined, joined.GetBytes());
                            _links[id] = link;
                            link.Ready = true;
                            registered = true;
                            _owner.Post(this, () => _owner.AddPeer(id, name, true));
                        }
                    }
                    if (reject != null)
                    {
                        var w = new PacketWriter(64);
                        w.Put(reject);
                        link.Send(MsgReject, w.GetBytes());
                        Plugin.Log?.LogInfo($"[LAN] Refused {name}: {reject}");
                        link.CloseGently();
                        link = null;
                        return;
                    }

                    tcp.ReceiveTimeout = 0;
                    while (!_closed)
                    {
                        byte[] body = link.Receive(out type);
                        link.LastHeard = _owner._clock.ElapsedMilliseconds;
                        if (type == MsgData && body.Length > 9)
                        {
                            var data = new byte[body.Length - 9];
                            Buffer.BlockCopy(body, 9, data, 0, data.Length);
                            FromClient(link, BitConverter.ToUInt64(body, 0), data, body[8] != 0);
                        }
                        else if (type == MsgPing) link.Send(MsgPong, body);
                        else if (type == MsgLeave) return;
                    }
                }
                catch (Exception ex) { if (!_closed) Plugin.LogDebug($"[LAN] Link to {link?.Name} ended: {ex.Message}"); }
                finally
                {
                    if (registered) DropClient(link);
                    link?.Close();
                }
            }

            private void FromClient(Link link, ulong target, byte[] data, bool reliable)
            {
                // The sender id always comes from the connection, never from the message.
                if (target == 0 || target == _owner.LocalPlayerId) _owner.Post(this, () => _owner.Deliver(link.Id, data));
                if (target != _owner.LocalPlayerId) Route(link.Id, target, data, reliable);
            }

            private void DropClient(Link link)
            {
                lock (_rosterLock)
                {
                    if (!_links.TryRemove(link.Id, out _)) return;
                    var w = new PacketWriter(8);
                    w.Put((long)link.Id);
                    foreach (var other in _links.Values) other.Send(MsgPeerLeft, w.GetBytes());
                }
                _owner.Post(this, () => _owner.RemovePeer(link.Id));
            }

            private void HeartbeatLoop()
            {
                while (!_closed)
                {
                    Thread.Sleep(HeartbeatMs);
                    long now = _owner._clock.ElapsedMilliseconds;
                    if (_isHost)
                    {
                        foreach (var link in _links.Values)
                            if (now - Interlocked.Read(ref link.LastHeard) > TimeoutMs) link.Close();
                    }
                    else if (_server != null)
                    {
                        _server.Send(MsgPing, BitConverter.GetBytes(now));
                        SendUdpHello();
                        if (now - Interlocked.Read(ref _server.LastHeard) > TimeoutMs) _server.Close();
                    }
                }
            }

            // ---- client

            private void ClientLoop()
            {
                string failure = null;
                bool joined = false;
                try
                {
                    var tcp = new TcpClient(AddressFamily.InterNetwork);
                    var pending = tcp.BeginConnect(_serverEndpoint.Address, _serverEndpoint.Port, null, null);
                    if (!pending.AsyncWaitHandle.WaitOne(ConnectTimeoutMs))
                    {
                        tcp.Close();
                        throw new IOException("No answer from the host. Check both devices are on the same Wi-Fi and the PC firewall allows the game");
                    }
                    tcp.EndConnect(pending);
                    var link = new Link(tcp) { LastHeard = _owner._clock.ElapsedMilliseconds };
                    _server = link;
                    if (_closed) { link.Close(); return; }

                    var hello = new PacketWriter(128);
                    hello.Put(unchecked((int)Magic));
                    hello.Put(ProtocolVersion);
                    hello.Put((long)_owner.LocalPlayerId);
                    hello.Put(_owner._playerName);
                    hello.Put(_owner._version);
                    link.Send(MsgHello, hello.GetBytes());

                    tcp.ReceiveTimeout = ConnectTimeoutMs;
                    var r = new PacketReader(link.Receive(out byte type));
                    if (type == MsgReject) throw new IOException(r.GetString());
                    if (type != MsgWelcome) throw new IOException("Unexpected answer from the host");
                    link.Token = (ulong)r.GetLong();
                    ulong hostId = (ulong)r.GetLong();
                    string hostName = r.GetString();
                    var roster = new List<Peer> { new Peer { Id = hostId, Name = hostName } };
                    int others = r.GetInt();
                    for (int i = 0; i < others && i < 16; i++) roster.Add(new Peer { Id = (ulong)r.GetLong(), Name = r.GetString() });
                    joined = true;
                    _owner.Post(this, () => _owner.Joined(hostId, hostName, _serverEndpoint, roster));

                    tcp.ReceiveTimeout = 0;
                    OpenUdp(0);
                    Run("udp", UdpLoop);
                    Run("heartbeat", HeartbeatLoop);
                    SendUdpHello();

                    while (!_closed)
                    {
                        byte[] body = link.Receive(out type);
                        link.LastHeard = _owner._clock.ElapsedMilliseconds;
                        switch (type)
                        {
                            case MsgData:
                                if (body.Length <= 9) break;
                                ulong from = BitConverter.ToUInt64(body, 0);
                                var data = new byte[body.Length - 9];
                                Buffer.BlockCopy(body, 9, data, 0, data.Length);
                                _owner.Post(this, () => _owner.Deliver(from, data));
                                break;
                            case MsgPeerJoined:
                                r = new PacketReader(body);
                                ulong newId = (ulong)r.GetLong();
                                string newName = r.GetString();
                                _owner.Post(this, () => _owner.AddPeer(newId, newName, true));
                                break;
                            case MsgPeerLeft:
                                ulong goneId = (ulong)new PacketReader(body).GetLong();
                                _owner.Post(this, () => _owner.RemovePeer(goneId));
                                break;
                            case MsgPong:
                                if (body.Length == 8) _ping = (int)((link.LastHeard - BitConverter.ToInt64(body, 0)) / 2);
                                break;
                            case MsgLeave:
                                failure = "The host closed the game";
                                return;
                        }
                    }
                }
                catch (SocketException ex) { failure = joined ? "Lost connection to the host" : $"Could not connect ({ex.SocketErrorCode})"; }
                catch (Exception ex) { failure = joined ? "Lost connection to the host" : ex.Message; }
                finally
                {
                    _server?.Close();
                    if (!_closed) _owner.Post(this, () => _owner.End(failure ?? "Disconnected"));
                }
            }

            private void SendUdpHello()
            {
                var link = _server;
                if (link == null || _udp == null) return;
                var packet = new byte[13];
                BitConverter.GetBytes(Magic).CopyTo(packet, 0);
                packet[4] = UdpHello;
                BitConverter.GetBytes(link.Token).CopyTo(packet, 5);
                try { _udp.SendTo(packet, _serverEndpoint); } catch { }
            }

            // ---- UDP, both sides

            private void UdpLoop()
            {
                var buffer = new byte[2048];
                while (!_closed)
                {
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n;
                    try { n = _udp.ReceiveFrom(buffer, ref from); }
                    catch (SocketException) { if (_closed) return; Thread.Sleep(5); continue; }
                    if (n < 13 || BitConverter.ToUInt32(buffer, 0) != Magic) continue;
                    byte kind = buffer[4];
                    ulong token = BitConverter.ToUInt64(buffer, 5);

                    if (!_isHost)
                    {
                        if (_server == null || token != _server.Token) continue;
                        if (kind == UdpHelloAck) _udpReady = true;
                        else if (kind == UdpData && n > 21)
                        {
                            ulong sender = BitConverter.ToUInt64(buffer, 13);
                            var data = new byte[n - 21];
                            Buffer.BlockCopy(buffer, 21, data, 0, data.Length);
                            _owner.Post(this, () => _owner.Deliver(sender, data));
                        }
                        continue;
                    }

                    Link link = null;
                    foreach (var candidate in _links.Values) if (candidate.Token == token) { link = candidate; break; }
                    if (link == null) continue;
                    if (kind == UdpHello)
                    {
                        link.Udp = (IPEndPoint)from;
                        buffer[4] = UdpHelloAck;
                        try { _udp.SendTo(buffer, 13, SocketFlags.None, from); } catch { }
                    }
                    else if (kind == UdpData && n > 21)
                    {
                        ulong target = BitConverter.ToUInt64(buffer, 13);
                        var data = new byte[n - 21];
                        Buffer.BlockCopy(buffer, 21, data, 0, data.Length);
                        FromClient(link, target, data, false);
                    }
                }
            }
        }

        // ================================================================== finding games on the network

        private sealed class Discovery
        {
            private readonly LanTransport _owner;
            private readonly Dictionary<ulong, Found> _found = new Dictionary<ulong, Found>();
            private Socket _socket, _query;
            private volatile bool _stopped;

            private sealed class Found { public JoinableGame Game; public long SeenAt; }

            public Discovery(LanTransport owner) { _owner = owner; }

            public void Start()
            {
                try
                {
                    _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                    _socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    _socket.EnableBroadcast = true;
                    IgnoreUdpResets(_socket);
                    _socket.Bind(new IPEndPoint(IPAddress.Any, _owner._discoveryPort));
                    Run("discovery", () => Listen(_socket));
                }
                catch (Exception ex) { Plugin.Log?.LogWarning($"[LAN] Cannot listen for games on port {_owner._discoveryPort}: {ex.Message}"); }

                // Headsets often filter incoming broadcasts, but a direct reply to our own question gets through.
                _query = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
                IgnoreUdpResets(_query);
                _query.Bind(new IPEndPoint(IPAddress.Any, 0));
                Run("discovery replies", () => Listen(_query));
                Run("discovery sender", Announce);
            }

            public void Stop()
            {
                _stopped = true;
                try { _socket?.Close(); } catch { }
                try { _query?.Close(); } catch { }
            }

            public List<JoinableGame> Snapshot()
            {
                var list = new List<JoinableGame>();
                long now = _owner._clock.ElapsedMilliseconds;
                lock (_found)
                {
                    foreach (var f in _found.Values)
                        if (now - f.SeenAt < 5000) list.Add(f.Game);
                }
                list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
                return list;
            }

            private void Announce()
            {
                List<IPAddress> targets = null;
                for (int i = 0; !_stopped; i++)
                {
                    if (i % 10 == 0) targets = BroadcastAddresses();
                    byte[] packet = _owner._session != null && _owner.IsHost ? Describe() : _owner.IsRunning ? null : Query();
                    if (packet != null)
                        foreach (var target in targets)
                            try { _query.SendTo(packet, new IPEndPoint(target, _owner._discoveryPort)); } catch { }
                    Thread.Sleep(1500);
                }
            }

            private static byte[] Query()
            {
                var w = new PacketWriter(16);
                w.Put(unchecked((int)Magic));
                w.Put(DiscoveryQuery);
                return w.GetBytes();
            }

            private byte[] Describe()
            {
                var session = _owner._session;
                if (session == null) return null;
                var w = new PacketWriter(128);
                w.Put(unchecked((int)Magic));
                w.Put(DiscoveryReply);
                w.Put((long)_owner.LocalPlayerId);
                w.Put(_owner._playerName);
                w.Put(_owner._version);
                w.Put(session.Port);
                w.Put(session.PlayerCount);
                w.Put(session.MaxPlayers);
                w.Put(session.Locked);
                return w.GetBytes();
            }

            private void Listen(Socket socket)
            {
                var buffer = new byte[1024];
                while (!_stopped)
                {
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    int n;
                    try { n = socket.ReceiveFrom(buffer, ref from); }
                    catch (SocketException) { if (_stopped) return; Thread.Sleep(20); continue; }
                    var data = new byte[n];
                    Buffer.BlockCopy(buffer, 0, data, 0, n);
                    try { Handle(data, (IPEndPoint)from, socket); }
                    catch (InvalidOperationException) { } // Not one of our packets.
                }
            }

            private void Handle(byte[] data, IPEndPoint from, Socket socket)
            {
                var r = new PacketReader(data);
                if ((uint)r.GetInt() != Magic) return;
                byte kind = r.GetByte();
                if (kind == DiscoveryQuery)
                {
                    byte[] reply = _owner.IsHost ? Describe() : null;
                    if (reply != null) try { socket.SendTo(reply, from); } catch { }
                    return;
                }
                if (kind != DiscoveryReply) return;
                ulong id = (ulong)r.GetLong();
                if (id == _owner.LocalPlayerId) return;
                string name = r.GetString(), version = r.GetString();
                int port = r.GetInt(), players = r.GetInt(), max = r.GetInt();
                bool locked = r.GetBool(), sameVersion = version == _owner._version;
                var game = new JoinableGame
                {
                    Name = name,
                    PlayerId = id,
                    IsInGame = true,
                    IsJoinable = sameVersion && !locked && players < max,
                    LobbyId = MakeLobbyId(from.Address, port),
                    Status = !sameVersion ? $"v{version}" : locked ? "In a night" : players >= max ? "Full" : $"{players} / {max}"
                };
                lock (_found) _found[id] = new Found { Game = game, SeenAt = _owner._clock.ElapsedMilliseconds };
            }
        }
    }
}
