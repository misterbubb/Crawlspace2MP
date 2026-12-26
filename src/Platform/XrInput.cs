using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Crawlspace2MP
{
    /// <summary>Right-hand controller input on both builds.</summary>
    internal static class XrInput
    {
#if QUEST
        // GetDevicesAtXRNode was stripped from the Quest game and cannot be restored; the single-device call works.
        public static bool TryGetRightTrigger(out float value)
        {
            var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            value = 0f;
            return device.isValid && device.TryGetFeatureValue(CommonUsages.trigger, out value);
        }

        public static bool TryGetRightStick(out Vector2 value)
        {
            var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            value = Vector2.zero;
            return device.isValid && device.TryGetFeatureValue(CommonUsages.primary2DAxis, out value);
        }
#else
        private static readonly List<InputDevice> Devices = new List<InputDevice>();

        public static bool TryGetRightTrigger(out float value)
        {
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, Devices);
            foreach (var device in Devices)
                if (device.TryGetFeatureValue(CommonUsages.trigger, out value)) return true;
            value = 0f;
            return false;
        }

        public static bool TryGetRightStick(out Vector2 value)
        {
            InputDevices.GetDevicesAtXRNode(XRNode.RightHand, Devices);
            foreach (var device in Devices)
                if (device.TryGetFeatureValue(CommonUsages.primary2DAxis, out value)) return true;
            value = Vector2.zero;
            return false;
        }
#endif
    }
}
