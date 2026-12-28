using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>
    /// The face that marks a player on the minimap, in white. The game's own is yellow, and tinting that gives the wrong
    /// colors. A white one takes on any color, and its black lines stay black.
    /// </summary>
    internal static class Smiley
    {
        private const int Size = 64, Samples = 4;

        // Measured from the game's picture, relative to the radius of the face.
        private const float InnerRadius = 0.89f, EyeX = 0.27f, EyeY = 0.294f, EyeRadius = 0.096f;
        private const float MouthRadius = 0.517f, MouthThickness = 0.097f, MouthTop = -0.16f;

        private static Sprite _sprite;

        public static Sprite Sprite
        {
            get
            {
                if (_sprite == null) _sprite = Draw();
                return _sprite;
            }
        }

        private static Sprite Draw()
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    texture.SetPixel(x, y, Pixel(x, y));
            texture.Apply(true);
            return Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>The average of several points in the pixel, for smooth edges.</summary>
        private static Color Pixel(int x, int y)
        {
            float covered = 0f, white = 0f;
            for (int i = 0; i < Samples * Samples; i++)
            {
                float px = (x + (i % Samples + 0.5f) / Samples) / Size * 2f - 1f;
                float py = (y + (i / Samples + 0.5f) / Samples) / Size * 2f - 1f;
                float distance = Mathf.Sqrt(px * px + py * py);
                if (distance > 1f) continue;
                covered++;
                if (distance < InnerRadius && !IsFeature(px, py, distance)) white++;
            }
            float shade = covered > 0f ? white / covered : 0f;
            return new Color(shade, shade, shade, covered / (Samples * Samples));
        }

        private static bool IsFeature(float x, float y, float distance)
        {
            float eyeX = Mathf.Abs(x) - EyeX, eyeY = y - EyeY;
            if (eyeX * eyeX + eyeY * eyeY < EyeRadius * EyeRadius) return true;
            return y < MouthTop && Mathf.Abs(distance - MouthRadius) < MouthThickness / 2f;
        }
    }
}
