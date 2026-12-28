using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Crawlspace2MP
{
    // What happened in the nights since the lobby opened, for the results at Home and the list next to the minimap.
    public partial class PlayerSync
    {
        /// <summary>Another player, as shown on the minimap and in the list next to it.</summary>
        public struct Teammate
        {
            public int PeerId;
            public bool IsGhost;
            public PlayerColor Color;
            public Vector3? Position;
        }

        private readonly List<NightReport> _nights = new List<NightReport>();
        private NightReport _night;
        /// <summary>Who is behind each peer tonight. A connection forgets this before it reports that somebody left.</summary>
        private readonly Dictionary<int, ulong> _nightPlayerIds = new Dictionary<int, ulong>();

        /// <summary>Finished nights, oldest first.</summary>
        public IReadOnlyList<NightReport> Nights => _nights;

        /// <summary>True while a painting is killing the player. It borrows the jumpscare of a random monster.</summary>
        public static bool DyingToPainting { get; set; }

        /// <summary>In the same order every time, so that the names stay where they are.</summary>
        public List<Teammate> GetTeammates()
        {
            var teammates = new List<Teammate>();
            foreach (var remote in _remotePlayers.Values.OrderBy(remote => remote.PeerId))
                teammates.Add(new Teammate
                {
                    PeerId = remote.PeerId,
                    IsGhost = remote.IsGhost,
                    Color = ColorOf(_network.GetPeerPlayerId(remote.PeerId)),
                    Position = GetRemotePlayerPosition(remote.PeerId)
                });
            return teammates;
        }

        private void TrackNight(string scene)
        {
            float now = Time.realtimeSinceStartup;
            if (_night != null)
            {
                _night.Finish(now);
                _nights.Add(_night);
                _night = null;
            }

            if (_network == null || !_network.IsRunning || !scene.StartsWith("Night", StringComparison.OrdinalIgnoreCase)) return;
            _night = new NightReport("Night " + scene.Substring("Night".Length), now);
            _night.Add(_network.LocalPlayerId, _network.GetPlayerName());
            _nightPlayerIds.Clear();
            foreach (int peerId in _connectedPeerIds)
            {
                ulong playerId = _network.GetPeerPlayerId(peerId);
                _nightPlayerIds[peerId] = playerId;
                _night.Add(playerId, _network.GetPeerName(peerId));
            }
        }

        private void RecordDeath(ulong playerId, int deathType, bool byPainting)
        {
            var cause = byPainting ? DeathCause.Painting
                : deathType >= (int)DeathCause.Clown && deathType <= (int)DeathCause.Jeff ? (DeathCause)deathType : DeathCause.Unknown;
            _night?.Died(playerId, cause, Time.realtimeSinceStartup);
        }

        private void RecordPeerDeath(int peerId, int deathType, bool byPainting)
        {
            if (_nightPlayerIds.TryGetValue(peerId, out ulong playerId)) RecordDeath(playerId, deathType, byPainting);
        }

        private void RecordPeerLeft(int peerId)
        {
            if (_nightPlayerIds.TryGetValue(peerId, out ulong playerId)) _night?.Left(playerId, Time.realtimeSinceStartup);
        }

        private void RecordFailedNight()
        {
            if (_night != null) _night.Failed = true;
        }
    }
}
