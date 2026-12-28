using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
    // Everyone's color. The host hands them out, so that two players never have the same one.
    public partial class PlayerSync
    {
        private const float ColorRetryInterval = 2f;

        // Players who left stay in here for the results. Their color is free again.
        private readonly Dictionary<ulong, PlayerColor> _colors = new Dictionary<ulong, PlayerColor>();
        private float _nextColorRequest;

        public PlayerColor LocalColor
        {
            get
            {
                if (_network != null && _network.IsRunning && _colors.TryGetValue(_network.LocalPlayerId, out var color)) return color;
                return PlayerColors.Find(Plugin.SavedColor) ?? PlayerColors.Default;
            }
        }

        /// <summary>White until the host has told us.</summary>
        public PlayerColor ColorOf(ulong playerId) =>
            _colors.TryGetValue(playerId, out var color) ? color : PlayerColors.Find("White");

        /// <summary>The name of another player who has this color, or null when it is free.</summary>
        public string ColorTakenBy(PlayerColor color)
        {
            if (_network == null || !_network.IsRunning) return null;
            foreach (int peerId in _connectedPeerIds)
                if (_colors.TryGetValue(_network.GetPeerPlayerId(peerId), out var theirs) && theirs == color)
                    return _network.GetPeerName(peerId);
            return null;
        }

        /// <summary>Picks a color and remembers it for the next time.</summary>
        public void ChooseColor(PlayerColor color)
        {
            Plugin.SavedColor = color.Name;
            if (_network == null || !_network.IsRunning) return;
            if (_network.IsHost) AssignColor(_network.LocalPlayerId, color);
            else SendColorRequest();
        }

        private void UpdateColors()
        {
            if (!_network.IsRunning) return;
            if (!_colors.ContainsKey(_network.LocalPlayerId))
            {
                if (_network.IsHost) AssignColor(_network.LocalPlayerId, PlayerColors.Find(Plugin.SavedColor));
                else if (Time.realtimeSinceStartup >= _nextColorRequest) SendColorRequest();
            }
            foreach (var remote in _remotePlayers.Values)
                if (_colors.TryGetValue(_network.GetPeerPlayerId(remote.PeerId), out var color)) remote.Wear(color);
        }

        private void AssignColor(ulong playerId, PlayerColor wish)
        {
            if (playerId == 0) return;
            var taken = new List<PlayerColor>();
            if (playerId != _network.LocalPlayerId && _colors.TryGetValue(_network.LocalPlayerId, out var mine)) taken.Add(mine);
            foreach (int peerId in _connectedPeerIds)
            {
                ulong otherId = _network.GetPeerPlayerId(peerId);
                if (otherId != playerId && _colors.TryGetValue(otherId, out var theirs)) taken.Add(theirs);
            }
            _colors.TryGetValue(playerId, out var current);
            _colors[playerId] = PlayerColors.Assign(wish, current, taken);
            Plugin.LogDebug($"[Color] {playerId} wants {wish?.Name ?? "any"} and gets {_colors[playerId].Name}");
            SendColors();
        }

        private void SendColors()
        {
            _writer.Reset();
            _writer.Put(MpPacketType.PlayerColors);
            _writer.Put((byte)_colors.Count);
            foreach (var color in _colors)
            {
                _writer.Put((long)color.Key);
                _writer.Put((byte)System.Array.IndexOf(PlayerColors.All, color.Value));
            }
            SendToAllPeers(true);
        }

        private void HandleColors(PacketReader reader)
        {
            if (_network == null || _network.IsHost || reader.AvailableBytes < 1) return;
            for (int left = reader.GetByte(); left > 0 && reader.AvailableBytes >= 9; left--)
            {
                ulong playerId = (ulong)reader.GetLong();
                int index = reader.GetByte();
                if (index < PlayerColors.All.Length) _colors[playerId] = PlayerColors.All[index];
            }
        }

        private void SendColorRequest()
        {
            _nextColorRequest = Time.realtimeSinceStartup + ColorRetryInterval;
            _writer.Reset();
            _writer.Put(MpPacketType.ColorRequest);
            _writer.Put(Plugin.SavedColor);
            byte[] data = _writer.GetBytes();
            foreach (int peerId in _connectedPeerIds)
                if (_network.IsPeerHost(peerId)) _network.SendTo(peerId, data, true);
        }

        private void HandleColorRequest(int peerId, PacketReader reader)
        {
            if (_network == null || !_network.IsHost || !_connectedPeerIds.Contains(peerId)) return;
            AssignColor(_network.GetPeerPlayerId(peerId), PlayerColors.Find(reader.GetString()));
        }
    }
}
