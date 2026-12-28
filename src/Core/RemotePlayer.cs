using UnityEngine;

namespace Crawlspace2MP
{
    public class RemotePlayer
    {
        public int PeerId { get; }
        public GameObject Head { get; private set; }
        public GameObject FaceIndicator { get; private set; }
        public GameObject LeftHand { get; private set; }
        public GameObject RightHand { get; private set; }
        public Light Flashlight { get; private set; }
        public GameObject FlashlightCone { get; private set; }
        public GameObject LeftBattery { get; private set; }
        public GameObject RightBattery { get; private set; }

        private bool _usingRealHands = false;

        // Retry mechanism for hand mesh upgrade
        private float _handUpgradeRetryTime = 0f;
        private int _handUpgradeRetryCount = 0;
        private const int MAX_HAND_UPGRADE_RETRIES = 100; // About 10 seconds
        private const float HAND_UPGRADE_RETRY_INTERVAL = 0.1f;

        // Ghost state
        private const float GhostAlpha = 0.4f;
        private bool _isGhost = false;
        public bool IsGhost => _isGhost;

        private PlayerColor _color;
        public string ColorName => _color?.Name;
        public int PaintedParts { get; private set; }

        // Hand pose state (for animation)
        private float _targetLeftGrip = 0f;
        private float _targetLeftTrigger = 0f;
        private float _targetRightGrip = 0f;
        private float _targetRightTrigger = 0f;
        private Animator _leftHandAnimator;
        private Animator _rightHandAnimator;
        private int _animParamFlex = -1;
        private int _animParamPinch = -1;

        private Vector3 _targetHeadPos;
        private Quaternion _targetHeadRot;
        private Vector3 _targetLeftHandPos;
        private Quaternion _targetLeftHandRot;
        private Vector3 _targetRightHandPos;
        private Quaternion _targetRightHandRot;

        private float _lerpSpeed = 25f;
        private bool _hasReceivedData = false;
        private int _logCounter = 0;

        public RemotePlayer(int peerId)
        {
            PeerId = peerId;
            CreateVisual();
        }

        private void CreateVisual()
        {
            Plugin.LogDebug($"[Visual] Creating player {PeerId}, helmet={(Plugin.HelmetPrefab != null)}");
            if (Plugin.HelmetPrefab != null)
            {
                Head = Helmet.Create($"RemotePlayer_{PeerId}_Head");
                Head.transform.localScale = new Vector3(0.15f, 0.15f, 0.15f);
            }
            else
            {
                Head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Head.name = $"RemotePlayer_{PeerId}_Head";
                Head.transform.localScale = new Vector3(0.25f, 0.25f, 0.25f);
                Object.Destroy(Head.GetComponent<Collider>());
                SetColor(Head, Color.yellow);
            }

            var headTrigger = Head.AddComponent<SphereCollider>();
            headTrigger.radius = 0.5f;
            headTrigger.isTrigger = true;

            if (Plugin.HelmetPrefab == null)
            {
                FaceIndicator = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                FaceIndicator.name = "FaceIndicator";
                FaceIndicator.transform.SetParent(Head.transform);
                FaceIndicator.transform.localPosition = new Vector3(0, 0, 0.5f);
                FaceIndicator.transform.localScale = new Vector3(0.3f, 0.3f, 0.5f);
                Object.Destroy(FaceIndicator.GetComponent<Collider>());
                SetColor(FaceIndicator, Color.white);
            }

            SetupHandVisuals();
            SetupFlashlight();
            SetupBatteryVisuals();

            Head.transform.position = Vector3.zero;
            LeftHand.transform.position = Vector3.zero;
            RightHand.transform.position = Vector3.zero;
            Plugin.LogDebug($"[Visual] Player {PeerId} created, realHands={_usingRealHands}");
        }

        private void SetupHandVisuals()
        {
            // Real hands if the game has loaded them, spheres until then

            GameObject leftHandSource = null;
            GameObject rightHandSource = null;

            var allTransforms = Object.FindObjectsOfType<Transform>(true);
            foreach (var t in allTransforms)
            {
                if (t.name == "CustomHandLeft" && leftHandSource == null)
                {
                    var parent = t.parent;
                    if (parent != null && parent.name.ToLower().Contains("offsettu"))
                        leftHandSource = parent.gameObject;
                    else
                        leftHandSource = t.gameObject;
                }
                else if (t.name == "CustomHandRight" && rightHandSource == null)
                {
                    var parent = t.parent;
                    if (parent != null && parent.name.ToLower().Contains("offsettu"))
                        rightHandSource = parent.gameObject;
                    else
                        rightHandSource = t.gameObject;
                }
            }

            if (leftHandSource != null && rightHandSource != null)
            {
                bool hasLeftRenderer = leftHandSource.GetComponentInChildren<Renderer>(true) != null;
                bool hasRightRenderer = rightHandSource.GetComponentInChildren<Renderer>(true) != null;

                if (hasLeftRenderer && hasRightRenderer)
                {
                    LeftHand = CloneHandMesh(leftHandSource, $"RemotePlayer_{PeerId}_LeftHand");
                    RightHand = CloneHandMesh(rightHandSource, $"RemotePlayer_{PeerId}_RightHand");
                    _usingRealHands = true;
                    TryFindHandAnimators();
                    return;
                }
            }

            CreateFallbackHands();
        }

        private GameObject CloneHandMesh(GameObject source, string newName)
        {
            var clone = Object.Instantiate(source);
            clone.name = newName;

            var handScript = clone.GetComponent<Hand>();
            if (handScript != null) Object.Destroy(handScript);

            // Remove scripts that might interfere. Animators are not MonoBehaviours, so
            // they stay, and the hand poses need them.
            foreach (var mb in clone.GetComponentsInChildren<MonoBehaviour>())
            {
                Object.Destroy(mb);
            }

            foreach (var col in clone.GetComponentsInChildren<Collider>())
                Object.Destroy(col);

            foreach (Transform child in clone.GetComponentsInChildren<Transform>(true))
            {
                string nameLower = child.name.ToLower();

                // Indicators, colliders and grab volumes (green dots)
                if (nameLower.Contains("indicator") || nameLower.Contains("tipindicator") ||
                    nameLower.Contains("fingertip") || nameLower.Contains("tip_") ||
                    nameLower.Contains("collidervisual") || nameLower.Contains("grabvolume") ||
                    nameLower.Contains("leftcollider") || nameLower.Contains("rightcollider") ||
                    nameLower.Contains("coll_hands"))
                {
                    child.gameObject.SetActive(false);
                }

                // The battery in the hand ("handEnergyCell"). SetupBatteryVisuals adds its own
                if (nameLower.Contains("battery") || nameLower.Contains("energycell"))
                {
                    Object.Destroy(child.gameObject);
                }

                // Minimap and icons
                if (nameLower == "canvas")
                {
                    Object.Destroy(child.gameObject);
                }
            }

            // Very small meshes are debug indicators
            foreach (var renderer in clone.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.bounds.size.magnitude < 0.05f)
                {
                    string nameLower = renderer.gameObject.name.ToLower();
                    if (!nameLower.Contains("hand") && !nameLower.Contains("geom"))
                    {
                        renderer.enabled = false;
                    }
                }
            }

            foreach (var renderer in clone.GetComponentsInChildren<Renderer>())
            {
                // Leave out what was disabled above
                if (renderer.gameObject.activeInHierarchy)
                    renderer.enabled = true;
            }

            return clone;
        }

        private void CreateFallbackHands()
        {
            // Left hand
            LeftHand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            LeftHand.name = $"RemotePlayer_{PeerId}_LeftHand";
            LeftHand.transform.localScale = new Vector3(0.08f, 0.08f, 0.08f);
            Object.Destroy(LeftHand.GetComponent<Collider>());
            SetColor(LeftHand, new Color(0f, 0.8f, 1f, 0.8f));

            // Right hand
            RightHand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            RightHand.name = $"RemotePlayer_{PeerId}_RightHand";
            RightHand.transform.localScale = new Vector3(0.08f, 0.08f, 0.08f);
            Object.Destroy(RightHand.GetComponent<Collider>());
            SetColor(RightHand, new Color(0f, 0.8f, 1f, 0.8f));

            _usingRealHands = false;
        }

        private void SetupFlashlight()
        {
            // The game has the flashlight on the head, not in a hand
            var flashlightObj = new GameObject("Flashlight");
            flashlightObj.transform.SetParent(Head.transform);
            flashlightObj.transform.localPosition = new Vector3(0, 0, 0.15f);
            flashlightObj.transform.localRotation = Quaternion.identity;

            Flashlight = flashlightObj.AddComponent<Light>();
            Flashlight.type = LightType.Spot;
            Flashlight.color = new Color(1f, 0.95f, 0.8f); // Warm white
            Flashlight.intensity = 0.8f;
            Flashlight.range = 8f;
            Flashlight.spotAngle = 35f;
            Flashlight.innerSpotAngle = 20f;
            Flashlight.shadows = LightShadows.None;
            Flashlight.enabled = false;

            // Visual cone for flashlight - attached to head
            FlashlightCone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            FlashlightCone.name = "FlashlightCone";
            FlashlightCone.transform.SetParent(Head.transform);
            FlashlightCone.transform.localPosition = new Vector3(0, 0, 0.4f);
            FlashlightCone.transform.localRotation = Quaternion.Euler(90, 0, 0);
            FlashlightCone.transform.localScale = new Vector3(0.15f, 0.25f, 0.15f);
            Object.Destroy(FlashlightCone.GetComponent<Collider>());
            SetColor(FlashlightCone, new Color(1f, 1f, 0.7f, 0.15f));
            FlashlightCone.SetActive(false);
        }

        private void SetupBatteryVisuals()
        {
            var backpack = Object.FindObjectOfType<BackpackControl>();

            if (backpack != null && backpack.batteryLeft != null && backpack.batteryRight != null)
            {
                LeftBattery = Object.Instantiate(backpack.batteryLeft);
                LeftBattery.name = $"RemotePlayer_{PeerId}_LeftBattery";
                LeftBattery.transform.SetParent(LeftHand.transform, false);
                foreach (var col in LeftBattery.GetComponentsInChildren<Collider>())
                    Object.Destroy(col);
                foreach (var mb in LeftBattery.GetComponentsInChildren<MonoBehaviour>())
                    Object.Destroy(mb);

                RightBattery = Object.Instantiate(backpack.batteryRight);
                RightBattery.name = $"RemotePlayer_{PeerId}_RightBattery";
                RightBattery.transform.SetParent(RightHand.transform, false);
                foreach (var col in RightBattery.GetComponentsInChildren<Collider>())
                    Object.Destroy(col);
                foreach (var mb in RightBattery.GetComponentsInChildren<MonoBehaviour>())
                    Object.Destroy(mb);

                // Both start hidden
                LeftBattery.SetActive(false);
                RightBattery.SetActive(false);

                foreach (var renderer in LeftBattery.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = false;
            }
            else
            {
                // Fall back to plain cubes
                LeftBattery = GameObject.CreatePrimitive(PrimitiveType.Cube);
                LeftBattery.name = $"RemotePlayer_{PeerId}_LeftBattery";
                LeftBattery.transform.SetParent(LeftHand.transform);
                LeftBattery.transform.localPosition = new Vector3(0, 0, 0.05f);
                LeftBattery.transform.localScale = new Vector3(0.04f, 0.06f, 0.08f);
                Object.Destroy(LeftBattery.GetComponent<Collider>());
                SetColor(LeftBattery, new Color(1f, 0.5f, 0f));
                LeftBattery.SetActive(false);

                RightBattery = GameObject.CreatePrimitive(PrimitiveType.Cube);
                RightBattery.name = $"RemotePlayer_{PeerId}_RightBattery";
                RightBattery.transform.SetParent(RightHand.transform);
                RightBattery.transform.localPosition = new Vector3(0, 0, 0.05f);
                RightBattery.transform.localScale = new Vector3(0.04f, 0.06f, 0.08f);
                Object.Destroy(RightBattery.GetComponent<Collider>());
                SetColor(RightBattery, new Color(1f, 0.5f, 0f));
                RightBattery.SetActive(false);
            }
        }

        public void TryUpgradeVisuals()
        {
            _handUpgradeRetryCount = 0;
            _handUpgradeRetryTime = Time.time;

            TryUpgradeHandVisuals();
        }

        private void TryHandUpgradeWithRetry()
        {
            if (_usingRealHands) return;

            if (_handUpgradeRetryCount >= MAX_HAND_UPGRADE_RETRIES)
            {
                return;
            }

            if (Time.time - _handUpgradeRetryTime < HAND_UPGRADE_RETRY_INTERVAL) return;

            _handUpgradeRetryTime = Time.time;
            _handUpgradeRetryCount++;

            TryUpgradeHandVisuals();
        }

        private void TryFindHandAnimators()
        {
            if (LeftHand != null && _leftHandAnimator == null)
            {
                _leftHandAnimator = LeftHand.GetComponentInChildren<Animator>();
            }

            if (RightHand != null && _rightHandAnimator == null)
            {
                _rightHandAnimator = RightHand.GetComponentInChildren<Animator>();
            }

            if ((_leftHandAnimator != null || _rightHandAnimator != null) && _animParamFlex == -1)
            {
                _animParamFlex = Animator.StringToHash("Flex");
                _animParamPinch = Animator.StringToHash("Pinch");
            }
        }

        private void TryUpgradeHandVisuals()
        {
            if (_usingRealHands) return;

            GameObject leftHandSource = null;
            GameObject rightHandSource = null;

            // The hands are at offsettu/CustomHandLeft/(unnamed)/l_hand_skeletal_lowres,
            // which is not always below BackpackControl.leftHand. Search by name first.

            var allTransforms = Object.FindObjectsOfType<Transform>(true);
            foreach (var t in allTransforms)
            {
                if (t.name == "CustomHandLeft" && leftHandSource == null)
                {
                    var parent = t.parent;
                    if (parent != null && parent.name.ToLower().Contains("offsettu"))
                        leftHandSource = parent.gameObject;
                    else
                        leftHandSource = t.gameObject;
                }
                else if (t.name == "CustomHandRight" && rightHandSource == null)
                {
                    var parent = t.parent;
                    if (parent != null && parent.name.ToLower().Contains("offsettu"))
                        rightHandSource = parent.gameObject;
                    else
                        rightHandSource = t.gameObject;
                }
            }

            // Fallback: search for l_hand_skeletal_lowres / r_hand_skeletal_lowres
            if (leftHandSource == null || rightHandSource == null)
            {
                foreach (var t in allTransforms)
                {
                    string nameLower = t.name.ToLower();
                    if (nameLower.Contains("l_hand_skeletal") && leftHandSource == null)
                        leftHandSource = t.gameObject;
                    else if (nameLower.Contains("r_hand_skeletal") && rightHandSource == null)
                        rightHandSource = t.gameObject;
                }
            }

            // Fallback: try BackpackControl path
            if (leftHandSource == null || rightHandSource == null)
            {
                var backpack = Object.FindObjectOfType<BackpackControl>();
                if (backpack != null)
                {
                    if (leftHandSource == null && backpack.leftHand != null)
                    {
                        var offsettu = backpack.leftHand.transform.Find("offsettu");
                        if (offsettu != null)
                            leftHandSource = offsettu.gameObject;
                        else
                        {
                            var smr = backpack.leftHand.GetComponentInChildren<SkinnedMeshRenderer>(true);
                            if (smr != null)
                                leftHandSource = smr.gameObject;
                        }
                    }
                    if (rightHandSource == null && backpack.rightHand != null)
                    {
                        var offsettu = backpack.rightHand.transform.Find("offsettu");
                        if (offsettu != null)
                            rightHandSource = offsettu.gameObject;
                        else
                        {
                            var smr = backpack.rightHand.GetComponentInChildren<SkinnedMeshRenderer>(true);
                            if (smr != null)
                                rightHandSource = smr.gameObject;
                        }
                    }
                }
            }

            // Last resort: find any HandAnim components in the scene
            if (leftHandSource == null || rightHandSource == null)
            {
                var handAnims = Object.FindObjectsOfType<HandAnim>(true);
                foreach (var ha in handAnims)
                {
                    string nameLower = ha.gameObject.name.ToLower();
                    if ((nameLower.Contains("left") || nameLower.Contains("l_")) && leftHandSource == null)
                        leftHandSource = ha.gameObject;
                    else if ((nameLower.Contains("right") || nameLower.Contains("r_")) && rightHandSource == null)
                        rightHandSource = ha.gameObject;
                }
            }

            if (leftHandSource == null || rightHandSource == null)
                return;

            bool hasLeftRenderer = leftHandSource.GetComponentInChildren<Renderer>(true) != null;
            bool hasRightRenderer = rightHandSource.GetComponentInChildren<Renderer>(true) != null;
            if (!hasLeftRenderer || !hasRightRenderer)
                return;

            Vector3 leftPos = LeftHand.transform.position;
            Quaternion leftRot = LeftHand.transform.rotation;
            Vector3 rightPos = RightHand.transform.position;
            Quaternion rightRot = RightHand.transform.rotation;

            // Unparent batteries first
            if (LeftBattery != null) LeftBattery.transform.SetParent(null);
            if (RightBattery != null) RightBattery.transform.SetParent(null);

            Object.Destroy(LeftHand);
            Object.Destroy(RightHand);

            LeftHand = CloneHandMesh(leftHandSource, $"RemotePlayer_{PeerId}_LeftHand");
            RightHand = CloneHandMesh(rightHandSource, $"RemotePlayer_{PeerId}_RightHand");

            LeftHand.transform.position = leftPos;
            LeftHand.transform.rotation = leftRot;
            RightHand.transform.position = rightPos;
            RightHand.transform.rotation = rightRot;

            if (LeftBattery != null) LeftBattery.transform.SetParent(LeftHand.transform);
            if (RightBattery != null) RightBattery.transform.SetParent(RightHand.transform);

            _usingRealHands = true;

            TryFindHandAnimators();
        }

        private void SetColor(GameObject obj, Color color)
        {
            var renderer = obj.GetComponent<Renderer>();
            if (renderer != null)
            {
                Shader shader = Shader.Find("Standard");
                if (shader == null) shader = Shader.Find("Unlit/Color");
                if (shader == null) shader = Shader.Find("Diffuse");
                if (shader == null) shader = Shader.Find("Mobile/Diffuse");

                if (shader != null)
                {
                    renderer.material = new Material(shader);
                    renderer.material.color = color;
                }
                else
                {
                    renderer.material.color = color;
                }

                renderer.enabled = true;
            }
            else
            {
                // No renderer on this object
            }
        }

        public void SetTargets(bool isStanding, Vector3 bodyPos, Quaternion bodyRot,
                               Vector3 headPos, Quaternion headRot,
                               Vector3 leftHandPos, Quaternion leftHandRot,
                               Vector3 rightHandPos, Quaternion rightHandRot,
                               float leftGrip, float leftTrigger, float rightGrip, float rightTrigger)
        {
            _targetHeadPos = headPos;
            _targetHeadRot = headRot;
            _targetLeftHandPos = leftHandPos;
            _targetLeftHandRot = leftHandRot;
            _targetRightHandPos = rightHandPos;
            _targetRightHandRot = rightHandRot;

            _targetLeftGrip = leftGrip;
            _targetLeftTrigger = leftTrigger;
            _targetRightGrip = rightGrip;
            _targetRightTrigger = rightTrigger;

            if (!_hasReceivedData)
            {
                _hasReceivedData = true;

                // Snap to position immediately on first data
                Head.transform.position = headPos;
                Head.transform.rotation = headRot;
                LeftHand.transform.position = leftHandPos;
                LeftHand.transform.rotation = leftHandRot;
                RightHand.transform.position = rightHandPos;
                RightHand.transform.rotation = rightHandRot;
            }
        }

        public void UpdateInterpolation()
        {
            if (Head == null) return;
            if (!_hasReceivedData) return;

            _logCounter++;

            // Try to upgrade hand visuals if still using placeholders
            TryHandUpgradeWithRetry();

            // Try to find hand animators if we haven't yet
            if (_animParamFlex == -1 && _usingRealHands)
            {
                TryFindHandAnimators();
            }

            // Apply hand poses to animators
            if (_leftHandAnimator != null && _animParamFlex != -1)
            {
                _leftHandAnimator.SetFloat(_animParamFlex, _targetLeftGrip);
                _leftHandAnimator.SetFloat(_animParamPinch, _targetLeftTrigger);
            }
            if (_rightHandAnimator != null && _animParamFlex != -1)
            {
                _rightHandAnimator.SetFloat(_animParamFlex, _targetRightGrip);
                _rightHandAnimator.SetFloat(_animParamPinch, _targetRightTrigger);
            }

            float t = Mathf.Clamp01(Time.deltaTime * _lerpSpeed);

            // Too far to glide there, so jump
            float headDist = Vector3.Distance(Head.transform.position, _targetHeadPos);
            if (headDist > 0.5f)
            {
                Head.transform.position = _targetHeadPos;
                Head.transform.rotation = _targetHeadRot;
                LeftHand.transform.position = _targetLeftHandPos;
                LeftHand.transform.rotation = _targetLeftHandRot;
                RightHand.transform.position = _targetRightHandPos;
                RightHand.transform.rotation = _targetRightHandRot;
                return;
            }

            Head.transform.position = Vector3.Lerp(Head.transform.position, _targetHeadPos, t);
            Head.transform.rotation = Quaternion.Slerp(Head.transform.rotation, _targetHeadRot, t);

            // Hands move faster than the head
            float handT = Mathf.Clamp01(Time.deltaTime * _lerpSpeed * 1.5f);
            LeftHand.transform.position = Vector3.Lerp(LeftHand.transform.position, _targetLeftHandPos, handT);
            LeftHand.transform.rotation = Quaternion.Slerp(LeftHand.transform.rotation, _targetLeftHandRot, handT);
            RightHand.transform.position = Vector3.Lerp(RightHand.transform.position, _targetRightHandPos, handT);
            RightHand.transform.rotation = Quaternion.Slerp(RightHand.transform.rotation, _targetRightHandRot, handT);
        }

        public void SetFlashlightState(bool isOn)
        {
            if (Flashlight != null)
            {
                Flashlight.enabled = isOn;
            }
            if (FlashlightCone != null)
            {
                FlashlightCone.SetActive(isOn);
            }
        }

        public void SetBatteryState(bool leftHolding, bool rightHolding)
        {
            if (LeftBattery != null)
            {
                LeftBattery.SetActive(leftHolding);
                foreach (var renderer in LeftBattery.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = leftHolding;
            }
            if (RightBattery != null)
            {
                RightBattery.SetActive(rightHolding);
                foreach (var renderer in RightBattery.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = rightHolding;
            }
        }

        /// <summary>Paints the helmet in the player's color, or the ball that stands in for it.</summary>
        public void Wear(PlayerColor color)
        {
            if (_color == color || Head == null) return;
            _color = color;
            var paint = color.Paint;
            paint.a = _isGhost ? GhostAlpha : 1f;
            if (Plugin.HelmetPrefab != null) PaintedParts = Helmet.Paint(Head, paint);
            else Head.GetComponent<Renderer>().material.color = paint;
        }

        public void SetGhostState(bool isGhost)
        {
            _isGhost = isGhost;

            // Ghosts are see-through
            float alpha = isGhost ? GhostAlpha : 1f;

            SetObjectTransparency(Head, alpha);
            SetObjectTransparency(FaceIndicator, alpha);
            SetObjectTransparency(LeftHand, alpha);
            SetObjectTransparency(RightHand, alpha);
        }

        private void SetObjectTransparency(GameObject obj, float alpha)
        {
            if (obj == null) return;

            foreach (var renderer in obj.GetComponentsInChildren<Renderer>())
            foreach (var material in renderer.materials)
            {
                if (material != null)
                {
                    Color color = material.color;
                    color.a = alpha;
                    material.color = color;

                    // Set rendering mode to transparent if needed
                    if (alpha < 1f)
                    {
                        material.SetFloat("_Mode", 3); // Transparent mode
                        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                        material.SetInt("_ZWrite", 0);
                        material.DisableKeyword("_ALPHATEST_ON");
                        material.EnableKeyword("_ALPHABLEND_ON");
                        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        material.renderQueue = 3000;
                    }
                    else
                    {
                        material.SetFloat("_Mode", 0); // Opaque mode
                        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                        material.SetInt("_ZWrite", 1);
                        material.DisableKeyword("_ALPHATEST_ON");
                        material.DisableKeyword("_ALPHABLEND_ON");
                        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                        material.renderQueue = -1;
                    }
                }
            }
        }

        public void Destroy()
        {
            if (Head != null) Object.Destroy(Head);
            if (FaceIndicator != null) Object.Destroy(FaceIndicator);
            if (LeftHand != null) Object.Destroy(LeftHand);
            if (RightHand != null) Object.Destroy(RightHand);
            if (LeftBattery != null) Object.Destroy(LeftBattery);
            if (RightBattery != null) Object.Destroy(RightBattery);
        }
    }
}
