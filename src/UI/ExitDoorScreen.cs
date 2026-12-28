using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Crawlspace2MP
{
    /// <summary>
    /// The small screen on the exit door while the players charge it. It keeps the look it has in single player, with
    /// the number at the top and the sign in the middle, whose red turns green while it charges. Below them is a smiley for
    /// everyone who is alive, which lights up once that player has charged their share.
    /// </summary>
    internal sealed class ExitDoorScreen
    {
        internal struct Player
        {
            public ulong Id;
            public bool Ready;
        }

        // The screen is 153 units wide and high, measured from the middle.
        private const float ScreenSize = 153f, NumberY = 49f, NumberSize = 36f, SignY = -1f, SignScale = 0.62f, FacesY = -57f;
        private const float FaceSize = 26f, FaceGap = 8f, FacesWidth = 140f;

        private readonly LeaveDoorControl _door;
        private readonly RectTransform _faces;
        private readonly List<Image> _images = new List<Image>();
        private int _count = -1;

        public ExitDoorScreen(LeaveDoorControl door)
        {
            _door = door;
            var number = door.puzzleCount;
            var canvas = number.transform.parent;
            GameFont.CaptureFrom(number);
            number.fontSize = NumberSize;
            number.enableWordWrapping = false;
            Place(number.transform, NumberY);
            foreach (var sign in new[] { door.redIcon, door.greenIcon, door.fillIcon })
            {
                if (sign == null) continue;
                Place(sign.transform, SignY);
                sign.transform.localScale = Vector3.one * SignScale;
            }

            // The game fills a plain white circle. The green sign over the red one shows the same and looks better.
            var green = door.greenIcon != null ? door.greenIcon.GetComponent<Image>() : null;
            if (green != null && door.fillImg != null)
            {
                door.fillImg.sprite = green.sprite;
                door.fillImg.fillClockwise = true;
            }

            var row = UiObject.Create("MP_ExitFaces");
            row.layer = canvas.gameObject.layer;
            _faces = row.GetComponent<RectTransform>();
            _faces.SetParent(canvas, false);
            _faces.sizeDelta = new Vector2(ScreenSize, FaceSize);
            Place(_faces, FacesY);
            // The door is not as wide as it is high, which stretches everything on this screen.
            Vector3 stretch = canvas.lossyScale;
            if (stretch.y > 0.00001f) _faces.localScale = new Vector3(1f, Mathf.Abs(stretch.x / stretch.y), 1f);
        }

        public bool IsOn(LeaveDoorControl door) => _door == door && _faces != null;

        private static void Place(Transform part, float y)
        {
            var rect = part.GetComponent<RectTransform>();
            if (rect != null) rect.anchoredPosition = new Vector2(0f, y);
        }

        /// <summary>The sign is filled from 0 to 1. The door is open when everyone is ready.</summary>
        public void Show(string number, float charge, bool open, List<Player> players, PlayerSync sync)
        {
            MenuKit.Write(_door.puzzleCount, number);
            _door.puzzleCount.color = open ? MenuStyle.Green : MenuStyle.White;
            if (_door.fillImg != null) _door.fillImg.fillAmount = charge;
            SetActive(_door.fillIcon, !open && charge > 0f);
            SetActive(_door.greenIcon, open);
            SetActive(_door.redIcon, !open);

            if (_count != players.Count) Arrange(players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                Color color = sync.ColorOf(players[i].Id).Bright;
                _images[i].color = players[i].Ready ? color : Color.Lerp(Color.black, color, 0.28f);
            }
        }

        private void Arrange(int count)
        {
            _count = count;
            while (_images.Count < count) _images.Add(MenuKit.Face(_faces, 0f, 0f, FaceSize, Color.white));
            float step = count == 0 ? 0f : Mathf.Min(FaceSize + FaceGap, FacesWidth / count);
            float size = Mathf.Min(FaceSize, step - 1f);
            for (int i = 0; i < _images.Count; i++)
            {
                SetActive(_images[i].gameObject, i < count);
                if (i >= count) continue;
                float x = ScreenSize / 2f + (i - (count - 1) / 2f) * step - size / 2f;
                _images[i].rectTransform.sizeDelta = new Vector2(size, size);
                _images[i].rectTransform.anchoredPosition = new Vector2(x, -(FaceSize - size) / 2f);
                _images[i].gameObject.layer = _faces.gameObject.layer;
            }
        }

        private static void SetActive(GameObject part, bool active)
        {
            if (part != null && part.activeSelf != active) part.SetActive(active);
        }
    }
}
