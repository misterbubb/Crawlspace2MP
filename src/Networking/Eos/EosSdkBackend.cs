#if EOS
using System;
using System.Collections.Generic;
using Epic.OnlineServices;
using Epic.OnlineServices.Connect;
using Epic.OnlineServices.Lobby;
using Epic.OnlineServices.Logging;
using Epic.OnlineServices.P2P;
using Epic.OnlineServices.Platform;
// Both the lobby and the presence parts of the SDK define these names.
using LobbyAttribute = Epic.OnlineServices.Lobby.Attribute;
using LobbyAttributeData = Epic.OnlineServices.Lobby.AttributeData;
using LobbyAttributeValue = Epic.OnlineServices.Lobby.AttributeDataValue;

namespace Crawlspace2MP
{
    /// <summary>IEosBackend on Epic's C# SDK. Epic's library can start only once per process, so there is one instance.</summary>
    internal sealed class EosSdkBackend : IEosBackend
    {
        private const string Bucket = "Crawlspace2MP";
        private static EosSdkBackend _instance;

        public static EosSdkBackend Get(EosConfig config) => _instance ?? (_instance = new EosSdkBackend(config));

        private readonly EosConfig _config;
        private readonly SocketId _socket = new SocketId { SocketName = Bucket };
        private PlatformInterface _platform;
        private ConnectInterface _connect;
        private LobbyInterface _lobby;
        private P2PInterface _p2p;
        private ProductUserId _me;
        private string _displayName;

        private sealed class FoundLobby : EosLobbyInfo
        {
            public LobbyDetails Details;
        }
        /// <summary>Handles of the last search of each kind, released when the next one replaces them.</summary>
        private readonly Dictionary<string, List<LobbyDetails>> _searchHandles = new Dictionary<string, List<LobbyDetails>>();

        private readonly Dictionary<ProductUserId, string> _names = new Dictionary<ProductUserId, string>();
        private readonly Dictionary<string, ProductUserId> _ids = new Dictionary<string, ProductUserId>();

        public event Action<string> SignedOut;
        public event Action<string, string, EosMemberChange> MemberChanged;
        public event Action<string> PeerRequested;
        public event Action<string> PeerClosed;

        private EosSdkBackend(EosConfig config) => _config = config;

        public string LocalUser => _me == null ? "" : Name(_me);

        private IEnumerator<bool> _starting;
        private string _startError;

        public EosStart Start(out string error)
        {
            error = null;
            if (_p2p != null) return EosStart.Ready;
#if QUEST
            // The game is still busy starting up itself.
            if (!QuestStartup.Done) return EosStart.Working;
#endif
            try
            {
                if (_starting == null)
                {
                    _startError = null;
                    _starting = StartSteps();
                }
                if (_starting.MoveNext()) return EosStart.Working;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogError($"[EOS] {ex}");
                _startError = ex.Message;
            }
            _starting = null;
            error = _startError;
            return error == null ? EosStart.Ready : EosStart.Failed;
        }

        /// <summary>One step per frame, see Start.</summary>
        private IEnumerator<bool> StartSteps()
        {
            foreach (bool step in EosLibrary.Prepare()) yield return step;
            Transports.OnlineStarting();
            foreach (bool step in EosLibrary.Load()) yield return step;

            Plugin.LogDebug("[EOS] starting the platform");
            var init = new InitializeOptions { ProductName = PluginInfo.PLUGIN_NAME, ProductVersion = PluginInfo.PLUGIN_VERSION };
            Result result = PlatformInterface.Initialize(ref init);
            if (result != Result.Success && result != Result.AlreadyConfigured) { _startError = $"initialize: {result}"; yield break; }
            yield return true;

            var options = new Options
            {
                ProductId = _config.ProductId,
                SandboxId = _config.SandboxId,
                DeploymentId = _config.DeploymentId,
                ClientCredentials = new ClientCredentials { ClientId = _config.ClientId, ClientSecret = _config.ClientSecret },
                Flags = PlatformFlags.DisableOverlay | PlatformFlags.DisableSocialOverlay
            };
            _platform = PlatformInterface.Create(ref options);
            if (_platform == null) { _startError = "Epic did not accept this build's settings"; yield break; }
            yield return true;

            // Epic's own explanation when something is refused. This can arrive on another thread.
            LoggingInterface.SetLogLevel(LogCategory.AllCategories, LogLevel.Warning);
            LoggingInterface.SetCallback((ref LogMessage message) =>
            {
                try { Plugin.LogDebug($"[EOS SDK] {message.Level} {message.Category}: {message.Message}"); }
                catch { }
            });

            _connect = _platform.GetConnectInterface();
            _lobby = _platform.GetLobbyInterface();
            _p2p = _platform.GetP2PInterface();
            Plugin.LogDebug($"[EOS] platform ready, SDK {Epic.OnlineServices.Version.VersionInterface.GetVersion()}");
        }

        public void Tick() => _platform?.Tick();

        // The SDK calls back from native code, where an exception would end the game.
        private static void Guard(string where, Action action)
        {
            try { action(); }
            catch (Exception ex) { Plugin.Log?.LogError($"[EOS] {where}: {ex}"); }
        }

        private string Name(ProductUserId id)
        {
            if (id == null) return "";
            if (_names.TryGetValue(id, out string name)) return name;
            name = id.ToString();
            _names[id] = name;
            _ids[name] = id;
            return name;
        }

        private ProductUserId Id(string name)
        {
            if (!_ids.TryGetValue(name, out var id)) _ids[name] = id = ProductUserId.FromString(name);
            return id;
        }

        // ------------------------------------------------------------------ signing in without an account

        public void Login(string displayName, Action<string> done)
        {
            _displayName = displayName;
            if (_me != null) { done(null); return; }
            string model = "PC";
#if QUEST
            model = "Quest";
#endif
            var options = new CreateDeviceIdOptions { DeviceModel = model };
            _connect.CreateDeviceId(ref options, null, (ref CreateDeviceIdCallbackInfo info) =>
            {
                Result result = info.ResultCode;
                if (!Common.IsOperationComplete(result)) return;
                Guard("device id", () =>
                {
                    // The id is kept by the system, so every launch after the first one finds it already there.
                    if (result == Result.Success || result == Result.DuplicateNotAllowed) Connect(done);
                    else done($"device id: {result}");
                });
            });
        }

        private void Connect(Action<string> done)
        {
            var options = new LoginOptions
            {
                Credentials = new Credentials { Type = ExternalCredentialType.DeviceidAccessToken },
                UserLoginInfo = new UserLoginInfo { DisplayName = _displayName }
            };
            _connect.Login(ref options, null, (ref LoginCallbackInfo info) =>
            {
                Result result = info.ResultCode;
                ProductUserId user = info.LocalUserId;
                ContinuanceToken token = info.ContinuanceToken;
                if (!Common.IsOperationComplete(result)) return;
                Guard("login", () =>
                {
                    if (result == Result.Success) { LoggedIn(user); done(null); return; }
                    if (result != Result.InvalidUser || token == null) { done($"login: {result}"); return; }
                    var create = new CreateUserOptions { ContinuanceToken = token };
                    _connect.CreateUser(ref create, null, (ref CreateUserCallbackInfo created) =>
                    {
                        Result createResult = created.ResultCode;
                        ProductUserId newUser = created.LocalUserId;
                        Guard("create user", () =>
                        {
                            if (createResult == Result.Success) { LoggedIn(newUser); done(null); }
                            else done($"create user: {createResult}");
                        });
                    });
                });
            });
        }

        private bool _subscribed;
        private void LoggedIn(ProductUserId user)
        {
            _me = user;
            if (_subscribed) return;
            _subscribed = true;

            var expiration = new AddNotifyAuthExpirationOptions();
            _connect.AddNotifyAuthExpiration(ref expiration, null, (ref AuthExpirationCallbackInfo info) => Guard("renew login", () =>
                Connect(error => { if (error != null) Plugin.Log?.LogWarning($"[EOS] Could not renew the login: {error}"); })));

            var status = new AddNotifyLoginStatusChangedOptions();
            _connect.AddNotifyLoginStatusChanged(ref status, null, (ref LoginStatusChangedCallbackInfo info) =>
            {
                if (info.CurrentStatus != LoginStatus.NotLoggedIn) return;
                Guard("signed out", () => { _me = null; SignedOut?.Invoke("the login ended"); });
            });

            var members = new AddNotifyLobbyMemberStatusReceivedOptions();
            _lobby.AddNotifyLobbyMemberStatusReceived(ref members, null, (ref LobbyMemberStatusReceivedCallbackInfo info) =>
            {
                string lobbyId = info.LobbyId, target = Name(info.TargetUserId);
                LobbyMemberStatus change = info.CurrentStatus;
                Guard("member change", () =>
                {
                    Plugin.LogDebug($"[EOS] Lobby member {change}{(target == LocalUser ? " (this player)" : "")}");
                    if (change == LobbyMemberStatus.Closed) MemberChanged?.Invoke(lobbyId, LocalUser, EosMemberChange.Left);
                    else MemberChanged?.Invoke(lobbyId, target,
                        change == LobbyMemberStatus.Joined ? EosMemberChange.Joined :
                        change == LobbyMemberStatus.Promoted ? EosMemberChange.Promoted : EosMemberChange.Left);
                });
            });

            var request = new AddNotifyPeerConnectionRequestOptions { LocalUserId = _me, SocketId = _socket };
            _p2p.AddNotifyPeerConnectionRequest(ref request, null, (ref OnIncomingConnectionRequestInfo info) =>
            {
                string user2 = Name(info.RemoteUserId);
                Guard("peer request", () => PeerRequested?.Invoke(user2));
            });

            // Only for the log, to tell why two players cannot reach each other.
            var established = new AddNotifyPeerConnectionEstablishedOptions { LocalUserId = _me, SocketId = _socket };
            _p2p.AddNotifyPeerConnectionEstablished(ref established, null, (ref OnPeerConnectionEstablishedInfo info) =>
                Plugin.Log?.LogInfo($"[EOS] Peer connection open: {info.ConnectionType}, {info.NetworkType}"));
            var interrupted = new AddNotifyPeerConnectionInterruptedOptions { LocalUserId = _me, SocketId = _socket };
            _p2p.AddNotifyPeerConnectionInterrupted(ref interrupted, null, (ref OnPeerConnectionInterruptedInfo info) =>
                Plugin.Log?.LogWarning("[EOS] Peer connection interrupted, Epic is trying to restore it"));
            var nat = new QueryNATTypeOptions();
            _p2p.QueryNATType(ref nat, null, (ref OnQueryNATTypeCompleteInfo info) =>
                Plugin.Log?.LogInfo($"[EOS] Router type: {(info.ResultCode == Result.Success ? info.NATType.ToString() : info.ResultCode.ToString())}"));

            var closed = new AddNotifyPeerConnectionClosedOptions { LocalUserId = _me, SocketId = _socket };
            _p2p.AddNotifyPeerConnectionClosed(ref closed, null, (ref OnRemoteConnectionClosedInfo info) =>
            {
                string user2 = Name(info.RemoteUserId);
                ConnectionClosedReason reason = info.Reason;
                Guard("peer closed", () =>
                {
                    Plugin.Log?.LogInfo($"[EOS] Peer connection closed: {reason}");
                    if (reason != ConnectionClosedReason.ClosedByLocalUser) PeerClosed?.Invoke(user2);
                });
            });
        }

        // ------------------------------------------------------------------ lobbies

        public void CreateLobby(int maxMembers, Dictionary<string, string> attributes, Action<string, string> done)
        {
            var options = new CreateLobbyOptions
            {
                LocalUserId = _me,
                MaxLobbyMembers = (uint)maxMembers,
                // Advertised so that the code can be looked up. LISTED decides whether the menu shows it.
                PermissionLevel = LobbyPermissionLevel.Publicadvertised,
                BucketId = Bucket,
                AllowInvites = false,
                EnableJoinById = false,
                RejoinAfterKickRequiresInvite = false
            };
            _lobby.CreateLobby(ref options, null, (ref CreateLobbyCallbackInfo info) =>
            {
                Result result = info.ResultCode;
                string lobbyId = info.LobbyId;
                if (!Common.IsOperationComplete(result)) return;
                Guard("create lobby", () =>
                {
                    if (result != Result.Success) { done(result.ToString(), null); return; }
                    // Without its attributes nobody can find the lobby, so it is not ready before they are set.
                    UpdateLobby(lobbyId, attributes, error =>
                    {
                        if (error != null) LeaveLobby(lobbyId);
                        done(error, lobbyId);
                    });
                });
            });
        }

        public void UpdateLobby(string lobbyId, Dictionary<string, string> attributes, Action<string> done)
        {
            var options = new UpdateLobbyModificationOptions { LobbyId = lobbyId, LocalUserId = _me };
            Result result = _lobby.UpdateLobbyModification(ref options, out LobbyModification change);
            if (result != Result.Success) { done(result.ToString()); return; }
            foreach (var pair in attributes)
            {
                var add = new LobbyModificationAddAttributeOptions
                {
                    Attribute = new LobbyAttributeData { Key = pair.Key, Value = new LobbyAttributeValue { AsUtf8 = pair.Value } },
                    Visibility = LobbyAttributeVisibility.Public
                };
                result = change.AddAttribute(ref add);
                if (result != Result.Success) { change.Release(); done($"{pair.Key}: {result}"); return; }
            }
            var update = new UpdateLobbyOptions { LobbyModificationHandle = change };
            _lobby.UpdateLobby(ref update, null, (ref UpdateLobbyCallbackInfo info) =>
            {
                Result updated = info.ResultCode;
                if (!Common.IsOperationComplete(updated)) return;
                Guard("update lobby", () => done(updated == Result.Success || updated == Result.NoChange ? null : updated.ToString()));
            });
            change.Release();
        }

        public void FindLobbies(string key, string value, Action<string, List<EosLobbyInfo>> done)
        {
            var options = new CreateLobbySearchOptions { MaxResults = 50 };
            Result result = _lobby.CreateLobbySearch(ref options, out LobbySearch search);
            if (result != Result.Success) { done(result.ToString(), null); return; }
            result = Filter(search, LobbyInterface.SEARCH_BUCKET_ID, Bucket);
            if (result == Result.Success) result = Filter(search, key, value);
            if (result != Result.Success) { search.Release(); done(result.ToString(), null); return; }

            var find = new LobbySearchFindOptions { LocalUserId = _me };
            search.Find(ref find, null, (ref LobbySearchFindCallbackInfo info) =>
            {
                Result found = info.ResultCode;
                if (!Common.IsOperationComplete(found)) return;
                Guard("search", () =>
                {
                    try
                    {
                        // NotFound is what an empty search returns.
                        if (found == Result.NotFound) done(null, new List<EosLobbyInfo>());
                        else if (found != Result.Success) done(found.ToString(), null);
                        else done(null, Results(search, key));
                    }
                    finally { search.Release(); }
                });
            });
        }

        private static Result Filter(LobbySearch search, Utf8String key, string value)
        {
            var options = new LobbySearchSetParameterOptions
            {
                Parameter = new LobbyAttributeData { Key = key, Value = new LobbyAttributeValue { AsUtf8 = value } },
                ComparisonOp = ComparisonOp.Equal
            };
            return search.SetParameter(ref options);
        }

        private List<EosLobbyInfo> Results(LobbySearch search, string kind)
        {
            if (_searchHandles.TryGetValue(kind, out var old)) foreach (var handle in old) handle.Release();
            var handles = _searchHandles[kind] = new List<LobbyDetails>();
            var lobbies = new List<EosLobbyInfo>();
            var countOptions = new LobbySearchGetSearchResultCountOptions();
            uint count = search.GetSearchResultCount(ref countOptions);
            for (uint i = 0; i < count; i++)
            {
                var copy = new LobbySearchCopySearchResultByIndexOptions { LobbyIndex = i };
                if (search.CopySearchResultByIndex(ref copy, out LobbyDetails details) != Result.Success) continue;
                handles.Add(details);
                var infoOptions = new LobbyDetailsCopyInfoOptions();
                if (details.CopyInfo(ref infoOptions, out LobbyDetailsInfo? info) != Result.Success || info == null) continue;
                var lobby = new FoundLobby
                {
                    Details = details,
                    LobbyId = info.Value.LobbyId,
                    MaxMembers = (int)info.Value.MaxMembers,
                    Members = (int)(info.Value.MaxMembers - info.Value.AvailableSlots)
                };
                var attributeCount = new LobbyDetailsGetAttributeCountOptions();
                uint attributes = details.GetAttributeCount(ref attributeCount);
                for (uint a = 0; a < attributes; a++)
                {
                    var byIndex = new LobbyDetailsCopyAttributeByIndexOptions { AttrIndex = a };
                    if (details.CopyAttributeByIndex(ref byIndex, out LobbyAttribute? attribute) != Result.Success || attribute?.Data == null) continue;
                    var data = attribute.Value.Data.Value;
                    if (data.Value.ValueType == AttributeType.String) lobby.Attributes[data.Key] = data.Value.AsUtf8;
                }
                lobbies.Add(lobby);
            }
            return lobbies;
        }

        public void JoinLobby(EosLobbyInfo lobby, Action<string, string> done)
        {
            var options = new JoinLobbyOptions { LobbyDetailsHandle = ((FoundLobby)lobby).Details, LocalUserId = _me };
            _lobby.JoinLobby(ref options, null, (ref JoinLobbyCallbackInfo info) =>
            {
                Result result = info.ResultCode;
                string lobbyId = info.LobbyId;
                if (!Common.IsOperationComplete(result)) return;
                Guard("join lobby", () => done(result == Result.Success ? null : result.ToString(), lobbyId));
            });
        }

        public void LeaveLobby(string lobbyId)
        {
            if (_me == null) return;
            var options = new LeaveLobbyOptions { LocalUserId = _me, LobbyId = lobbyId };
            _lobby.LeaveLobby(ref options, null, (ref LeaveLobbyCallbackInfo info) => Plugin.LogDebug($"[EOS] Left the lobby: {info.ResultCode}"));
        }

        public void Kick(string lobbyId, string user)
        {
            var options = new KickMemberOptions { LocalUserId = _me, LobbyId = lobbyId, TargetUserId = Id(user) };
            _lobby.KickMember(ref options, null, (ref KickMemberCallbackInfo info) => Plugin.LogDebug($"[EOS] Kick: {info.ResultCode}"));
        }

        private T WithLobby<T>(string lobbyId, T otherwise, Func<LobbyDetails, T> read)
        {
            if (_me == null) return otherwise;
            var options = new CopyLobbyDetailsHandleOptions { LobbyId = lobbyId, LocalUserId = _me };
            if (_lobby.CopyLobbyDetailsHandle(ref options, out LobbyDetails details) != Result.Success || details == null) return otherwise;
            try { return read(details); }
            finally { details.Release(); }
        }

        public List<string> GetMembers(string lobbyId) => WithLobby(lobbyId, new List<string>(), details =>
        {
            var users = new List<string>();
            var countOptions = new LobbyDetailsGetMemberCountOptions();
            uint count = details.GetMemberCount(ref countOptions);
            for (uint i = 0; i < count; i++)
            {
                var options = new LobbyDetailsGetMemberByIndexOptions { MemberIndex = i };
                var user = details.GetMemberByIndex(ref options);
                if (user != null) users.Add(Name(user));
            }
            return users;
        });

        public string GetOwner(string lobbyId) => WithLobby(lobbyId, "", details =>
        {
            var options = new LobbyDetailsGetLobbyOwnerOptions();
            return Name(details.GetLobbyOwner(ref options));
        });

        // ------------------------------------------------------------------ packets

        public void AcceptPeer(string user)
        {
            var options = new AcceptConnectionOptions { LocalUserId = _me, RemoteUserId = Id(user), SocketId = _socket };
            Result result = _p2p.AcceptConnection(ref options);
            if (result != Result.Success) Plugin.Log?.LogWarning($"[EOS] Accepting a connection failed: {result}");
        }

        public void ClosePeer(string user)
        {
            if (_me == null) return;
            var options = new CloseConnectionOptions { LocalUserId = _me, RemoteUserId = Id(user), SocketId = _socket };
            _p2p.CloseConnection(ref options);
        }

        private Result _lastSendError = Result.Success;

        public bool SendPacket(string user, byte channel, ArraySegment<byte> data, bool reliable)
        {
            if (_me == null) return false;
            var options = new SendPacketOptions
            {
                LocalUserId = _me,
                RemoteUserId = Id(user),
                SocketId = _socket,
                Channel = channel,
                Data = data,
                // Reliable messages may wait for the connection to open. Old positions are not worth keeping.
                AllowDelayedDelivery = reliable,
                Reliability = reliable ? PacketReliability.ReliableOrdered : PacketReliability.UnreliableUnordered
            };
            Result result = _p2p.SendPacket(ref options);
            if (result != Result.Success && result != _lastSendError) Plugin.Log?.LogWarning($"[EOS] Sending failed: {result}");
            _lastSendError = result;
            return result == Result.Success;
        }

        private ProductUserId _packetFrom;
        private SocketId _packetSocket;

        public bool ReceivePacket(out string user, out byte channel, out byte[] data)
        {
            user = null; channel = 0; data = null;
            if (_me == null) return false;
            var sizeOptions = new GetNextReceivedPacketSizeOptions { LocalUserId = _me };
            if (_p2p.GetNextReceivedPacketSize(ref sizeOptions, out uint size) != Result.Success) return false;
            var buffer = new byte[size];
            var options = new ReceivePacketOptions { LocalUserId = _me, MaxDataSizeBytes = size };
            Result result = _p2p.ReceivePacket(ref options, ref _packetFrom, ref _packetSocket, out channel, new ArraySegment<byte>(buffer), out uint written);
            if (result != Result.Success) return false;
            if (written != size) Array.Resize(ref buffer, (int)written);
            user = Name(_packetFrom);
            data = buffer;
            return true;
        }
    }
}
#endif
