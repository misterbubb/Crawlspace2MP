using System;
using System.Collections.Generic;

namespace Crawlspace2MP
{
    /// <summary>What killed a player. All but Painting are the numbers in the death packet.</summary>
    public enum DeathCause { Unknown, Clown, Harold, Sparky, Henry, Smile, Jeff, Painting }

    /// <summary>How a night went for everyone who was in it. Each player keeps their own, from the deaths that are announced.</summary>
    public sealed class NightReport
    {
        public sealed class Player
        {
            public ulong Id;
            public string Name;
            public bool Died, Left;
            public DeathCause Cause;
            /// <summary>Seconds into the night when they died or left.</summary>
            public float Time;
        }

        public readonly string Name;
        public readonly List<Player> Players = new List<Player>();
        public float Length { get; private set; }
        public bool Finished { get; private set; }
        /// <summary>Gauntlet sent everyone back, so nobody escaped even if they were still alive.</summary>
        public bool Failed;
        private readonly float _start;

        public NightReport(string name, float now)
        {
            Name = name;
            _start = now;
        }

        public bool Escaped(Player player) => Finished && !Failed && !player.Died && !player.Left;

        public void Add(ulong id, string name) => Players.Add(new Player { Id = id, Name = name });

        public void Died(ulong id, DeathCause cause, float now)
        {
            var player = Find(id);
            if (player == null) return;
            player.Died = true;
            player.Cause = cause;
            player.Time = now - _start;
        }

        public void Left(ulong id, float now)
        {
            var player = Find(id);
            if (player == null) return;
            player.Left = true;
            player.Time = now - _start;
        }

        public void Finish(float now)
        {
            Finished = true;
            Length = now - _start;
            // Those who escaped first, then whoever lasted longest.
            Players.Sort((a, b) => Escaped(a) != Escaped(b) ? Escaped(b).CompareTo(Escaped(a)) : b.Time.CompareTo(a.Time));
        }

        /// <summary>Somebody who is still playing. The first thing that happens to a player is what counts.</summary>
        private Player Find(ulong id) => Finished ? null : Players.Find(player => player.Id == id && !player.Died && !player.Left);
    }
}
