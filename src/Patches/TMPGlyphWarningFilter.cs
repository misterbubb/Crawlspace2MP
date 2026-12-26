// Log and glyph polish for the PC build only.
#if !QUEST
using System;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// Unsupported glyphs may still use TMP's normal fallback/replacement behavior.
    /// Keep only the repetitive ARCADECLASSIC glyph warnings out of BepInEx logs.
    /// </summary>
    [HarmonyPatch(typeof(Debug), nameof(Debug.LogWarning), new Type[] { typeof(object), typeof(UnityEngine.Object) })]
    internal static class TMPGlyphWarningFilter
    {
        [HarmonyPrefix]
        private static bool Prefix(object message, UnityEngine.Object context)
        {
            if (!(context is TMP_Text)) return true;

            var text = message as string;
            if (string.IsNullOrEmpty(text)) return true;

            bool arcadeUnderlineWarning =
                text.StartsWith("The character used for Underline is not available in font asset [ARCADECLASSIC", StringComparison.Ordinal);
            bool arcadeMissingGlyphWarning =
                text.StartsWith("The character with Unicode value", StringComparison.Ordinal) &&
                text.IndexOf("[ARCADECLASSIC SDF]", StringComparison.Ordinal) >= 0 &&
                text.IndexOf("font asset or any potential fallbacks", StringComparison.Ordinal) >= 0;

            return !arcadeUnderlineWarning && !arcadeMissingGlyphWarning;
        }
    }
}
#endif
