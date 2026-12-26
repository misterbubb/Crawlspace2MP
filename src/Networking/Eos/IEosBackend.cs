using System;
using System.Collections.Generic;

namespace Crawlspace2MP
{
    public enum EosMemberChange { Joined, Left, Promoted }
    public enum EosStart { Working, Ready, Failed }

    /// <summary>One lobby found by a search. Keep the instance: joining needs the backend's own handle.</summary>
    public class EosLobbyInfo
    {
        public string LobbyId;
        public int Members, MaxMembers;
        public Dictionary<string, string> Attributes = new Dictionary<string, string>();
        public string Get(string key) => Attributes.TryGetValue(key, out var value) ? value : "";
    }

    /// <summary>
    /// The parts of Epic Online Services that EosTransport uses. EosSdkBackend is the real one; tests use a fake,
    /// so lobby and message handling can be checked without Epic's servers. Users are product user id strings.
    /// Every callback runs on the main thread, during Tick. Completion callbacks get null on success, else the reason.
    /// </summary>
    public interface IEosBackend
    {
        /// <summary>Does the next part of loading the library, so that no single frame takes long. Call it until it is no longer Working.</summary>
        EosStart Start(out string error);
        void Tick();

        string LocalUser { get; }
        void Login(string displayName, Action<string> done);
        event Action<string> SignedOut;

        void CreateLobby(int maxMembers, Dictionary<string, string> attributes, Action<string, string> done);
        void UpdateLobby(string lobbyId, Dictionary<string, string> attributes, Action<string> done);
        void FindLobbies(string key, string value, Action<string, List<EosLobbyInfo>> done);
        void JoinLobby(EosLobbyInfo lobby, Action<string, string> done);
        void LeaveLobby(string lobbyId);
        void Kick(string lobbyId, string user);
        List<string> GetMembers(string lobbyId);
        string GetOwner(string lobbyId);
        /// <summary>Lobby id, user, what happened. "Left" for the local user means the lobby is gone.</summary>
        event Action<string, string, EosMemberChange> MemberChanged;

        /// <summary>A user wants to exchange packets. Nothing arrives from them until AcceptPeer.</summary>
        event Action<string> PeerRequested;
        event Action<string> PeerClosed;
        void AcceptPeer(string user);
        void ClosePeer(string user);
        bool SendPacket(string user, byte channel, ArraySegment<byte> data, bool reliable);
        bool ReceivePacket(out string user, out byte channel, out byte[] data);
    }
}
