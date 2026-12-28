using System;
using System.Collections.Generic;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// A color a player can pick. The paint is what the helmet needs to look like real plastic under a flashlight. The face
    /// on the map and the name are flat and small, so they use a brighter version of it.
    /// </summary>
    public sealed class PlayerColor
    {
        public readonly string Name;
        public readonly Color Paint, Bright;

        internal PlayerColor(string name, Color32 paint, Color32 bright)
        {
            Name = name;
            Paint = paint;
            Bright = bright;
        }
    }

    /// <summary>The colors to pick from. There are as many as players in the largest lobby, so everyone can have their own.</summary>
    public static class PlayerColors
    {
        // The position in this list is sent to other players.
        public static readonly PlayerColor[] All =
        {
            new PlayerColor("Red", new Color32(196, 38, 34, 255), new Color32(255, 72, 60, 255)),
            new PlayerColor("Orange", new Color32(206, 108, 30, 255), new Color32(255, 145, 35, 255)),
            new PlayerColor("Yellow", new Color32(232, 190, 30, 255), new Color32(255, 222, 50, 255)),
            new PlayerColor("Green", new Color32(58, 160, 52, 255), new Color32(75, 230, 70, 255)),
            new PlayerColor("Mint", new Color32(120, 215, 175, 255), new Color32(150, 255, 210, 255)),
            new PlayerColor("Sky", new Color32(40, 160, 215, 255), new Color32(70, 200, 255, 255)),
            new PlayerColor("Blue", new Color32(36, 82, 200, 255), new Color32(75, 115, 255, 255)),
            new PlayerColor("Purple", new Color32(118, 62, 190, 255), new Color32(165, 100, 255, 255)),
            new PlayerColor("Pink", new Color32(226, 92, 160, 255), new Color32(255, 120, 175, 255)),
            new PlayerColor("White", new Color32(228, 228, 224, 255), new Color32(255, 255, 255, 255)),
        };

        // For players who have not picked one: colors that are easy to tell apart come first.
        private static readonly string[] Order = { "Orange", "Sky", "Green", "Pink", "Yellow", "Purple", "Red", "Mint", "White", "Blue" };

        public static PlayerColor Default => Find(Order[0]);

        /// <summary>Null when there is no color with that name.</summary>
        public static PlayerColor Find(string name) =>
            Array.Find(All, color => string.Equals(color.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// The color for one player: the wished one if nobody else has it, or else the one they have now, or else a free one.
        /// </summary>
        public static PlayerColor Assign(PlayerColor wish, PlayerColor current, ICollection<PlayerColor> taken)
        {
            if (wish != null && !taken.Contains(wish)) return wish;
            if (current != null && !taken.Contains(current)) return current;
            foreach (string name in Order)
                if (!taken.Contains(Find(name))) return Find(name);
            return wish ?? Default;
        }
    }
}
