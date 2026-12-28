using System;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
#if QUEST
using Text = Il2CppTMPro.TextMeshProUGUI;
#else
using Text = TMPro.TextMeshProUGUI;
#endif

namespace Crawlspace2MP
{
    /// <summary>The text on the front door at Home that shows how many players are ready.</summary>
    internal sealed class ReadyDoorSign
    {
        private const float Width = 700f, Height = 130f;

        private GameObject _root;
        private Text _count, _hint;
        private doorSceneChange _door;
        private string _scene;
        private float _nextDoorSearch;

        public void Update(MPManager manager)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != _scene)
            {
                // Place it again after every scene change, from where the player stands then.
                _scene = scene;
                _nextDoorSearch = 0f;
                Remove();
            }

            var sync = manager.PlayerSync;
            var network = manager.Network;
            bool shown = scene.Equals("Home", StringComparison.OrdinalIgnoreCase) && network != null && network.IsRunning &&
                network.IsInLobby && sync != null && !sync.GauntletWipeInProgress;
            if (!shown)
            {
                Remove();
                return;
            }

            if (_door == null && Time.realtimeSinceStartup >= _nextDoorSearch)
            {
                _nextDoorSearch = Time.realtimeSinceStartup + 1f;
                _door = Object.FindObjectOfType<doorSceneChange>();
            }
            if (_door == null) return;
            if (_root == null) Build();

            MenuKit.Write(_count, sync.AllPlayersReadyForNight ? "Everyone is ready" : $"{sync.ReadyPlayerCount} of {sync.ReadyPlayerTotal} ready");
            _count.color = sync.AllPlayersReadyForNight ? MenuStyle.Green : MenuStyle.White;
            MenuKit.Write(_hint, sync.AllPlayersReadyForNight ? ""
                : !sync.IsLocalReadyForNight ? "Touch the door when you are ready"
                : sync.IsLocalReadyConfirmed ? "Waiting for the others" : "One moment");
        }

        public void Remove()
        {
            if (_root != null) Object.Destroy(_root);
            _root = null;
            _door = null;
        }

        private void Build()
        {
            _root = UiObject.Create("MP_ReadyDoorSign");
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = MenuStyle.SignOrder;
            var rect = _root.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(Width, Height);
            rect.localScale = Vector3.one * 0.0011f;
            _count = MenuKit.Label(rect, "", 0f, 0f, Width, 70f, 56f, MenuStyle.White, TextAlignmentOptions.Midline);
            _hint = MenuKit.Label(rect, "", 0f, 80f, Width, 50f, MenuStyle.Body, MenuStyle.White, TextAlignmentOptions.Midline);
            PlaceOnDoor();
        }

        private void PlaceOnDoor()
        {
            var collider = _door.GetComponent<Collider>();
            if (collider == null) collider = _door.GetComponentInChildren<Collider>();
            var bounds = collider != null ? collider.bounds : new Bounds(_door.transform.position, Vector3.one);

            var head = GorillaPlayer.Instance != null ? GorillaPlayer.Instance.headCollider : null;
            var camera = Camera.main;
            Vector3 viewer = head != null ? head.transform.position
                : camera != null ? camera.transform.position : bounds.center - _door.transform.forward;

            // The trigger is turned sideways relative to the doorway, so face the side that the player is on instead.
            Vector3 side = TowardsViewer(viewer - bounds.center);
            float depth = Mathf.Abs(side.x) * bounds.extents.x + Mathf.Abs(side.y) * bounds.extents.y + Mathf.Abs(side.z) * bounds.extents.z;
            _root.transform.position = bounds.center + side * (depth + 0.15f);
            _root.transform.rotation = Quaternion.LookRotation(-side, Vector3.up);
            Plugin.LogDebug($"[Ready] Door sign at {_root.transform.position}, door {bounds.center} size {bounds.size}, player at {viewer}");
        }

        /// <summary>The direction along one axis, so that the sign stays square to the door.</summary>
        private Vector3 TowardsViewer(Vector3 offset)
        {
            offset.y = 0f;
            if (offset.sqrMagnitude < 0.01f)
            {
                Vector3 back = -_door.transform.forward;
                back.y = 0f;
                return back.sqrMagnitude < 0.01f ? Vector3.forward : back.normalized;
            }
            if (Mathf.Abs(offset.x) > Mathf.Abs(offset.z)) return offset.x >= 0f ? Vector3.right : Vector3.left;
            return offset.z >= 0f ? Vector3.forward : Vector3.back;
        }
    }
}
