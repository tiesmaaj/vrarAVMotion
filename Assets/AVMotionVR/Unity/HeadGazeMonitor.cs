// HeadGazeMonitor.cs
// Head rotation (always available) and, optionally, Quest Pro eye gaze.
// Because the stimulus is head-locked, head rotation does not move the dots on the retina, but it
// still adds vestibular signals; trials with large head rotation during the stimulus are flagged.
//
// Eye tracking (optional, off by default): requires the OpenXR "Eye Gaze Interaction Profile"
// (or Meta's eye-tracking feature) enabled, the EYE_TRACKING permission granted, and eye tracking
// switched on in the headset settings. The gaze pose is read by usage name so no extra package is
// needed to compile. VERIFY on your headset that GazeAvailable becomes true before relying on it.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace AVMotion
{
    public class HeadGazeMonitor : MonoBehaviour
    {
        public Transform headCamera;
        public bool useEyeTracking = false;

        static readonly InputFeatureUsage<Quaternion> GazeRotation = new InputFeatureUsage<Quaternion>("gazeRotation");
        static readonly InputFeatureUsage<Quaternion> DeviceRotation = new InputFeatureUsage<Quaternion>("deviceRotation");
        readonly List<InputDevice> eyeDevices = new List<InputDevice>();

        public bool GazeAvailable { get; private set; }

        public Quaternion HeadRotation
        {
            get
            {
                InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
                if (head.isValid && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out Quaternion q)) return q;
                return headCamera != null ? headCamera.localRotation : Quaternion.identity;
            }
        }

        /// Angle (deg) between gaze and the head-locked fixation point (straight ahead).
        public bool TryGetGazeEccentricityDeg(out float deg)
        {
            deg = float.NaN;
            GazeAvailable = false;
            if (!useEyeTracking) return false;

            InputDevices.GetDevicesWithCharacteristics(InputDeviceCharacteristics.EyeTracking, eyeDevices);
            foreach (var dev in eyeDevices)
            {
                if (!dev.isValid) continue;
                Quaternion g;
                if (!dev.TryGetFeatureValue(GazeRotation, out g) && !dev.TryGetFeatureValue(DeviceRotation, out g)) continue;
                // Gaze and head poses are both in tracking space: express gaze relative to the head.
                Vector3 dirInHead = Quaternion.Inverse(HeadRotation) * (g * Vector3.forward);
                deg = Vector3.Angle(Vector3.forward, dirInHead);
                GazeAvailable = true;
                return true;
            }
            return false;
        }
    }
}
