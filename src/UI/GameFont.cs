using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// The pixel font that the game uses for its own signs. It only has letters, digits and "!", so the menu's wording
    /// avoids other characters. Player names can still use them: those come from the game's fallback font.
    /// </summary>
    internal static class GameFont
    {
        private const string Name = "ARCADECLASSIC";
        private const string FallbackName = "LiberationSans SDF - Fallback";

        private static TMP_FontAsset _font;
        private static TMP_FontAsset _doorFont;
        private static TMP_FontAsset _fallback;
        private static bool _fallbackSearched;
        private static bool _missingLogged;

        /// <summary>True once the game's font is loaded. Until then <see cref="Get"/> returns TextMesh Pro's default.</summary>
        public static bool Found => Find() != null;

        public static TMP_FontAsset Get()
        {
            var font = Find();
            if (font != null) return font;
            if (!_missingLogged)
            {
                _missingLogged = true;
                Plugin.Log.LogWarning($"[UI] The game's {Name} font is not loaded, using the default font for now");
            }
            return TMP_Settings.defaultFontAsset;
        }

        /// <summary>The exit door's label uses the font too, in scenes where the search below might miss it.</summary>
        public static void CaptureFrom(Component label)
        {
            if (label == null) return;
            var text = label.GetComponent<TMP_Text>();
            if (text != null && IsGameFont(text.font)) _doorFont = text.font;
        }

        private static bool IsGameFont(TMP_FontAsset font) =>
            font != null && font.name.IndexOf(Name, StringComparison.OrdinalIgnoreCase) >= 0;

        private static TMP_FontAsset Find()
        {
            if (_font != null) return _font;
            foreach (var loaded in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (!IsGameFont(loaded)) continue;
                _font = loaded;
                break;
            }
            if (_font == null) _font = _doorFont;
            if (_font != null) AddFallback(_font);
            return _font;
        }

        /// <summary>Lets the pixel font borrow the characters it lacks, such as accents in player names.</summary>
        private static void AddFallback(TMP_FontAsset font)
        {
            try
            {
                var fallback = FindFallback();
                if (fallback == null) return;

                var table = font.fallbackFontAssetTable;
                if (table == null)
                {
#if QUEST
                    table = new Il2CppSystem.Collections.Generic.List<TMP_FontAsset>();
#else
                    table = new List<TMP_FontAsset>();
#endif
                    font.fallbackFontAssetTable = table;
                }
                if (!table.Contains(fallback)) table.Insert(0, fallback);

                // It ships with one small atlas. Allow more for names that use many different characters.
                fallback.isMultiAtlasTexturesEnabled = true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"[UI] Could not set up the fallback font: {e.GetType().Name}: {e.Message}");
            }
        }

        private static TMP_FontAsset FindFallback()
        {
            if (_fallback != null || _fallbackSearched) return _fallback;
            _fallbackSearched = true;
            foreach (var loaded in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
                if (loaded != null && loaded.name.IndexOf(FallbackName, StringComparison.OrdinalIgnoreCase) >= 0)
                    return _fallback = loaded;

            _fallback = Resources.Load<TMP_FontAsset>("fonts & materials/" + FallbackName);
            if (_fallback == null)
                Plugin.Log.LogWarning("[UI] The game's fallback font was not found, so some characters in names may be missing");
            return _fallback;
        }
    }
}
