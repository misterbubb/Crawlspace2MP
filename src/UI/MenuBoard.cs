using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Crawlspace2MP
{
    /// <summary>
    /// A wooden board that hangs on the wall between the two windows at Home. The menu and the Night 0 sign are both one.
    /// </summary>
    internal sealed class MenuBoard
    {
        public const float Width = 720f, Margin = 36f, Inner = Width - Margin * 2f;

        // Between the window frames, and level with their fronts.
        private const float WallX = -0.207f, WallZ = -3.916f, FrontZ = -3.80f;
        private const float Scale = 0.00095f, FrameWidth = 0.026f, Recess = 0.012f;

        public readonly List<MenuButton> Buttons = new List<MenuButton>();
        public readonly GameObject Root;
        public readonly RectTransform Canvas;
        private readonly AudioSource _sound;

        public MenuBoard(string name, float height, float centerY)
        {
            Root = new GameObject(name);
            Root.transform.position = new Vector3(WallX, centerY, FrontZ);
            Root.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

            Canvas = UiObject.Create("Canvas").GetComponent<RectTransform>();
            Canvas.SetParent(Root.transform, false);
            Canvas.localPosition = new Vector3(0f, 0f, Recess);
            Canvas.localScale = Vector3.one * Scale;
            Canvas.sizeDelta = new Vector2(Width, height);
            var canvas = Canvas.gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = MenuStyle.SignOrder;
            var scaler = Canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 12f;
            scaler.referencePixelsPerUnit = 100f;
            Canvas.gameObject.AddComponent<GraphicRaycaster>();
            MenuKit.Block(Canvas, 0f, 0f, Width, height, MenuStyle.Board);

            BuildFrame(Width * Scale, height * Scale);
            _sound = FindClickSound();
        }

        /// <summary>Where a point on the canvas is, in meters from the middle of the board.</summary>
        public Vector3 Position(float x, float y) =>
            new Vector3((x - Canvas.sizeDelta.x / 2f) * Scale, (Canvas.sizeDelta.y / 2f - y) * Scale, 0f);

        public bool Shown => Root != null && Root.activeSelf;

        public void Press(MenuButton button)
        {
            if (!button.Enabled || !button.Shown) return;
            if (_sound != null) _sound.Play();
            button.Click();
        }

        /// <summary>Four planks around the board, from the wardrobe's wood.</summary>
        private void BuildFrame(float width, float height)
        {
            Material wood = null;
            foreach (var renderer in Object.FindObjectsOfType<MeshRenderer>())
            {
                var material = renderer.sharedMaterial;
                if (material != null && material.name == "wood_3") { wood = material; break; }
            }
            if (wood == null)
            {
                Plugin.LogDebug("[UI] No wood in this scene, the board goes without a frame");
                return;
            }

            float depth = FrontZ - WallZ, outerWidth = width + FrameWidth * 2f;
            float sideX = (width + FrameWidth) / 2f, sideY = (height + FrameWidth) / 2f;
            Plank(wood, new Vector3(0f, sideY, depth / 2f), outerWidth, depth, false);
            Plank(wood, new Vector3(0f, -sideY, depth / 2f), outerWidth, depth, false);
            Plank(wood, new Vector3(sideX, 0f, depth / 2f), height, depth, true);
            Plank(wood, new Vector3(-sideX, 0f, depth / 2f), height, depth, true);
        }

        private void Plank(Material wood, Vector3 position, float length, float depth, bool upright)
        {
            var plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plank.name = "Plank";
            var collider = plank.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider);
            plank.transform.SetParent(Root.transform, false);
            plank.transform.localPosition = position;
            // Turned rather than stretched, so that the grain follows the plank.
            plank.transform.localRotation = Quaternion.Euler(0f, 0f, upright ? 90f : 0f);
            plank.transform.localScale = new Vector3(length, FrameWidth, depth);
            plank.GetComponent<Renderer>().sharedMaterial = wood;
        }

        /// <summary>Buttons click like the arrows on the calendar.</summary>
        private AudioSource FindClickSound()
        {
            var calendar = Object.FindObjectOfType<calenderControl>();
            if (calendar == null || calendar.clickSound == null || calendar.clickSound.clip == null) return null;
            var sound = Root.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.clip = calendar.clickSound.clip;
            sound.volume = calendar.clickSound.volume;
            sound.spatialBlend = 1f;
            return sound;
        }

        /// <summary>Clicking with the mouse in the PC window needs one of these in the scene.</summary>
        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var events = new GameObject("MP_EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<StandaloneInputModule>();
        }
    }
}
