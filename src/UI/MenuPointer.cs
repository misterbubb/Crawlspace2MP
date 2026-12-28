using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    /// <summary>The laser from the right hand that presses the menu's buttons.</summary>
    internal sealed class MenuPointer
    {
        private const float Range = 5f;

        private readonly MenuBoard _board;
        private readonly Action<int> _turnPage;
        private Transform _hand;
        private float _nextHandSearch;
        private GameObject _laser, _dot;
        private LineRenderer _line;
        private MenuButton _hovered;
        private bool _triggerWasDown = true, _stickWasPushed;

        public MenuPointer(MenuBoard board, Action<int> turnPage)
        {
            _board = board;
            _turnPage = turnPage;
            Build();
        }

        public void Update()
        {
            if (_hand == null && Time.realtimeSinceStartup >= _nextHandSearch)
            {
                _nextHandSearch = Time.realtimeSinceStartup + 1f;
                _hand = FindHand();
            }

            bool triggerDown = XrInput.TryGetRightTrigger(out float trigger) && trigger > 0.5f;
            bool pressed = triggerDown && !_triggerWasDown;
            _triggerWasDown = triggerDown;

            if (_hand == null || !TryHitBoard(out Vector3 point))
            {
                Hide();
                return;
            }

            _line.enabled = true;
            _line.SetPosition(0, _hand.position);
            _line.SetPosition(1, point);
            _dot.SetActive(true);
            _dot.transform.position = point - _board.Canvas.forward * 0.001f;

            Hover(ButtonAt(point));
            if (pressed && _hovered != null) _board.Press(_hovered);
            TurnPagesWithStick();
        }

        public void Hide()
        {
            Hover(null);
            if (_line != null) _line.enabled = false;
            if (_dot != null) _dot.SetActive(false);
        }

        public void Destroy()
        {
            if (_laser != null) Object.Destroy(_laser);
            if (_dot != null) Object.Destroy(_dot);
        }

        private void Hover(MenuButton button)
        {
            if (_hovered == button) return;
            if (_hovered != null) _hovered.Hovered = false;
            if (button != null) button.Hovered = true;
            _hovered = button;
        }

        private MenuButton ButtonAt(Vector3 point)
        {
            foreach (var button in _board.Buttons)
                if (button.Shown && button.Contains(point)) return button;
            return null;
        }

        private bool TryHitBoard(out Vector3 point)
        {
            point = Vector3.zero;
            var canvas = _board.Canvas;
            var ray = new Ray(_hand.position, _hand.forward);
            // Only from the front, not through the wall behind it.
            if (Vector3.Dot(ray.direction, canvas.forward) <= 0f) return false;
            if (!new Plane(canvas.forward, canvas.position).Raycast(ray, out float distance) || distance >= Range) return false;
            point = ray.origin + ray.direction * distance;
            var local = canvas.InverseTransformPoint(point);
            return canvas.rect.Contains(new Vector2(local.x, local.y));
        }

        private void TurnPagesWithStick()
        {
            if (!XrInput.TryGetRightStick(out Vector2 stick)) return;
            bool pushed = Mathf.Abs(stick.y) > 0.6f;
            if (pushed && !_stickWasPushed) _turnPage(stick.y > 0f ? -1 : 1);
            _stickWasPushed = pushed;
        }

        private void Build()
        {
            _laser = new GameObject("MP_Laser");
            _line = _laser.AddComponent<LineRenderer>();
            _line.startWidth = 0.003f;
            _line.endWidth = 0.0015f;
            _line.positionCount = 2;
            _line.useWorldSpace = true;
            _line.material = LaserMaterial();
            _line.startColor = _line.endColor = Color.white;
            _line.sortingOrder = MenuStyle.LaserOrder;

            _dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _dot.name = "MP_Dot";
            _dot.transform.localScale = Vector3.one * 0.007f;
            var collider = _dot.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            var dotRenderer = _dot.GetComponent<Renderer>();
            dotRenderer.material = LaserMaterial();
            dotRenderer.sortingOrder = MenuStyle.LaserOrder;

            Hide();
        }

        private static Material LaserMaterial()
        {
            var shader = Shader.Find("UI/Default");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            return new Material(shader) { color = Color.white };
        }

        private static Transform FindHand()
        {
            if (CameraRig.TryFind(out _, out _, out var rightHand) && rightHand != null) return rightHand;

            var backpack = Object.FindObjectOfType<BackpackControl>();
            if (backpack != null && backpack.rightHand != null) return backpack.rightHand.transform;

            foreach (var candidate in Object.FindObjectsOfType<Transform>())
            {
                string name = candidate.name.ToLowerInvariant();
                if (name.Contains("righthand") || name.Contains("rightcontroller")) return candidate;
            }
            return null;
        }
    }
}
