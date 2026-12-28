using System;
using System.Text;

namespace Crawlspace2MP
{
    /// <summary>
    /// The name other players see. It starts as something like "PC 482" and can be changed on the menu's Name page.
    /// </summary>
    public static class PlayerName
    {
        /// <summary>Longer ones do not fit next to the minimap. The settings file allows more.</summary>
        public const int MaxTyped = 16;

#if QUEST
        private const string Device = "Quest";
#else
        private const string Device = "PC";
#endif

        /// <summary>The saved name. Makes one up the first time.</summary>
        public static string Current
        {
            get
            {
                string name = (Plugin.SavedName ?? "").Trim();
                if (name.Length > 0) return name;
                name = $"{Device} {new Random().Next(100, 1000)}";
                Plugin.SavedName = name;
                return name;
            }
        }

        /// <summary>True until the player has picked a name.</summary>
        public static bool IsMadeUp
        {
            get
            {
                string name = Current;
                return name.Length == Device.Length + 4 && name.StartsWith(Device + " ", StringComparison.Ordinal)
                    && int.TryParse(name.Substring(Device.Length + 1), out _);
            }
        }

        /// <summary>Adds a typed character. There are no spaces at the start or in a row, and each word starts with a capital.</summary>
        public static string Type(string name, char key)
        {
            bool newWord = name.Length == 0 || name[name.Length - 1] == ' ';
            if (name.Length >= MaxTyped || (key == ' ' && newWord)) return name;
            return name + (newWord ? char.ToUpperInvariant(key) : char.ToLowerInvariant(key));
        }
    }
}
