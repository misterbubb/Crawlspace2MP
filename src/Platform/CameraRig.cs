using UnityEngine;

namespace Crawlspace2MP
{
    /// <summary>Finds the Oculus camera rig's head and hand anchors, when the scene has one.</summary>
    internal static class CameraRig
    {
        public static bool TryFind(out Transform head, out Transform leftHand, out Transform rightHand)
        {
            head = leftHand = rightHand = null;
#if QUEST
            // IL2CPP returns every component as its base type, so the PC name search below cannot match here.
            var rig = Object.FindObjectOfType<OVRCameraRig>();
            if (rig == null) return false;
            head = rig.centerEyeAnchor;
            leftHand = rig.leftHandAnchor;
            rightHand = rig.rightHandAnchor;
            return true;
#else
            foreach (var behaviour in Object.FindObjectsOfType<MonoBehaviour>())
            {
                var type = behaviour.GetType();
                if (type.Name != "OVRCameraRig") continue;
                head = type.GetProperty("centerEyeAnchor")?.GetValue(behaviour) as Transform;
                leftHand = type.GetProperty("leftHandAnchor")?.GetValue(behaviour) as Transform;
                rightHand = type.GetProperty("rightHandAnchor")?.GetValue(behaviour) as Transform;
                return true;
            }
            return false;
#endif
        }
    }
}
