using UnityEngine;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    /// <summary>The player's own helmet in front of the menu, to see what a color looks like on it.</summary>
    internal sealed class HelmetPreview
    {
        private const float Size = 0.095f, CenterY = 0.09f, Distance = 0.13f;
        private const float Turn = 34f, TurnSpeed = 0.8f, Tilt = 8f;

        private readonly GameObject _stand, _helmet;
        private PlayerColor _color;

        /// <summary>The position is where the middle of the helmet goes, measured like everything else on the board.</summary>
        public HelmetPreview(MenuBoard board, float x, float y)
        {
            if (Plugin.HelmetPrefab == null) return;
            _stand = new GameObject("MP_HelmetPreview");
            _stand.transform.SetParent(board.Root.transform, false);
            _stand.transform.localPosition = board.Position(x, y) + Vector3.back * Distance;

            _helmet = Helmet.Create("Helmet");
            _helmet.transform.SetParent(_stand.transform, false);
            _helmet.transform.localScale = Vector3.one * Size;
            _helmet.transform.localPosition = new Vector3(0f, -CenterY * Size, 0f);

            // Home is dim. This is a small lamp that only reaches the board.
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(_stand.transform, false);
            lamp.transform.localPosition = new Vector3(0.12f, 0.16f, -0.2f);
            var light = lamp.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.96f, 0.9f);
            light.range = 0.8f;
            light.intensity = 2f;
            light.shadows = LightShadows.None;
        }

        public bool Shown { set { if (_stand != null && _stand.activeSelf != value) _stand.SetActive(value); } }

        /// <summary>Slowly turns from side to side, facing the player.</summary>
        public void Update(PlayerColor color)
        {
            if (_stand == null || !_stand.activeSelf) return;
            float angle = Mathf.Sin(Time.realtimeSinceStartup * TurnSpeed) * Turn;
            _helmet.transform.localRotation = Quaternion.Euler(Tilt, 180f + angle, 0f);
            if (_color == color) return;
            _color = color;
            Helmet.Paint(_helmet, color.Paint);
        }
    }
}
