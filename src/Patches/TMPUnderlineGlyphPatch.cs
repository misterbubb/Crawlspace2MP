// Log and glyph polish for the PC build only.
#if !QUEST
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// TMP 3.0.6 resolves its underline glyph from the primary font only. Populate
    /// ARCADECLASSIC's dynamic atlas immediately before TMP performs that lookup.
    /// </summary>
    [HarmonyPatch(typeof(TMP_Text), "GetUnderlineSpecialCharacter")]
    internal static class TMPUnderlineGlyphPatch
    {
        private static bool _loggedSuccess;
        private static bool _loggedFailure;

        [HarmonyPrefix]
        private static void Prefix(TMP_FontAsset fontAsset)
        {
            if (fontAsset == null || fontAsset.name.IndexOf("ARCADECLASSIC", System.StringComparison.OrdinalIgnoreCase) < 0)
                return;

            if (fontAsset.characterLookupTable != null && fontAsset.characterLookupTable.ContainsKey(0x005Fu))
                return;

            if (fontAsset.sourceFontFile == null)
            {
                LogFailure("source font is unavailable");
                return;
            }

            try
            {
                if (fontAsset.atlasPopulationMode != AtlasPopulationMode.Dynamic)
                    fontAsset.atlasPopulationMode = AtlasPopulationMode.Dynamic;

                bool added = fontAsset.TryAddCharacters("_");
                bool available = fontAsset.characterLookupTable != null && fontAsset.characterLookupTable.ContainsKey(0x005Fu);
                if (added && available)
                {
                    if (!_loggedSuccess)
                    {
                        _loggedSuccess = true;
                        Plugin.LogDebug("[UI] Added the missing underscore to the dynamic ARCADECLASSIC font atlas");
                    }
                }
                else
                {
                    LogFailure("the font engine could not add the underscore glyph");
                }
            }
            catch (System.Exception e)
            {
                LogFailure(e.GetType().Name);
            }
        }

        private static void LogFailure(string reason)
        {
            if (_loggedFailure) return;
            _loggedFailure = true;
            // ARCADECLASSIC intentionally lacks some glyphs; TMP fallback handles
            // them. Keep this expected limitation out of ordinary warning logs.
            Plugin.LogDebug($"[UI] Could not add the ARCADECLASSIC underline glyph: {reason}");
        }
    }
}
#endif
