#if !QUEST
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Crawlspace2MP
{
    /// <summary>
    /// The player's name on Steam, so that PC players do not have to type one. It comes from the list of accounts that
    /// Steam keeps on this PC. Nothing but the name is used.
    /// </summary>
    internal static class SteamName
    {
        private const string SteamKey = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        // Steam IDs are the account number on top of this.
        private const ulong FirstId = 76561197960265728UL;

        /// <summary>Empty when Steam or the account cannot be found.</summary>
        public static string Find()
        {
            try
            {
                string folder = Registry.GetValue(SteamKey, "SteamPath", null) as string;
                if (string.IsNullOrEmpty(folder)) { Plugin.LogDebug("[Name] Steam was not found on this PC"); return ""; }
                string file = Path.Combine(folder, "config", "loginusers.vdf");
                if (!File.Exists(file)) { Plugin.LogDebug("[Name] Steam has no list of accounts"); return ""; }

                uint account = Registry.GetValue(SteamKey + @"\ActiveProcess", "ActiveUser", null) is int number ? unchecked((uint)number) : 0;
                string name = Read(File.ReadAllText(file, Encoding.UTF8), account == 0 ? 0 : FirstId + account);
                if (name.Length == 0) Plugin.LogDebug("[Name] Steam's list of accounts has no name for this player");
                return name;
            }
            catch (Exception ex)
            {
                Plugin.LogDebug($"[Name] Could not read the Steam name: {ex.GetType().Name}: {ex.Message}");
                return "";
            }
        }

        /// <summary>The name of the account that is signed in, or else of the one that was used last.</summary>
        internal static string Read(string accounts, ulong signedIn)
        {
            string last = "";
            foreach (Match account in Regex.Matches(accounts, "\"(\\d{17})\"\\s*\\{((?:\"(?:[^\"\\\\]|\\\\.)*\"|[^}\"])*)\\}"))
            {
                string name = Value(account.Groups[2].Value, "PersonaName");
                if (account.Groups[1].Value == signedIn.ToString()) return name;
                if (last.Length == 0 || Value(account.Groups[2].Value, "MostRecent") == "1") last = name;
            }
            return last;
        }

        private static string Value(string account, string key)
        {
            var match = Regex.Match(account, "\"" + key + "\"\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return match.Success ? Regex.Replace(match.Groups[1].Value, @"\\(.)", "$1").Trim() : "";
        }
    }
}
#endif
