// ResponseInput.cs
// Quest Touch controllers: LEFT trigger = response option 0, RIGHT trigger = option 1,
// A/X = continue/confirm, B/Y = back, thumbstick = menu navigation and confidence ratings.
// Editor keyboard fallback: Left/Right arrows (responses and menu left/right), Up/Down arrows,
// Space = continue, Backspace = back.
// Presses are detected once per rendered frame (this script runs before the others), so RT
// resolution is one frame (~11 ms at 90 Hz). LastPressRealtime = frame time the press was seen.

using UnityEngine;
using UnityEngine.XR;

namespace AVMotion
{
    [DefaultExecutionOrder(-100)]
    public class ResponseInput : MonoBehaviour
    {
        /// 0 = left trigger, 1 = right trigger pressed this frame, -1 = none.
        public int OptionDown { get; private set; } = -1;
        public bool AnyResponseDown => OptionDown >= 0;
        public bool ContinueDown { get; private set; }
        public bool BackDown { get; private set; }
        public int StickXDown { get; private set; }   // -1 / +1 on a new deflection
        public int StickYDown { get; private set; }
        public double LastPressRealtime { get; private set; }

        bool prevL, prevR, prevCont, prevBack;
        int prevSx, prevSy;

        void Update()
        {
            bool l = Btn(XRNode.LeftHand, UnityEngine.XR.CommonUsages.triggerButton);
            bool r = Btn(XRNode.RightHand, UnityEngine.XR.CommonUsages.triggerButton);
            bool cont = Btn(XRNode.LeftHand, UnityEngine.XR.CommonUsages.primaryButton) || Btn(XRNode.RightHand, UnityEngine.XR.CommonUsages.primaryButton);
            bool back = Btn(XRNode.LeftHand, UnityEngine.XR.CommonUsages.secondaryButton) || Btn(XRNode.RightHand, UnityEngine.XR.CommonUsages.secondaryButton);
            Vector2 stick = Stick(XRNode.LeftHand) + Stick(XRNode.RightHand);
            bool kl = false, kr = false, ku = false, kd = false;
#if ENABLE_LEGACY_INPUT_MANAGER
            kl = Input.GetKey(KeyCode.LeftArrow); kr = Input.GetKey(KeyCode.RightArrow);
            ku = Input.GetKey(KeyCode.UpArrow); kd = Input.GetKey(KeyCode.DownArrow);
            cont |= Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.Return);
            back |= Input.GetKey(KeyCode.Backspace);
#endif
            l |= kl; r |= kr;

            bool lDown = l && !prevL, rDown = r && !prevR;
            OptionDown = -1;
            if (lDown && !rDown) OptionDown = 0;
            else if (rDown && !lDown) OptionDown = 1;   // both on the same frame: ambiguous, ignored
            if (OptionDown >= 0) LastPressRealtime = Time.realtimeSinceStartupAsDouble;

            ContinueDown = cont && !prevCont;
            BackDown = back && !prevBack;

            int sx = stick.x > 0.6f || kr ? 1 : stick.x < -0.6f || kl ? -1 : (Mathf.Abs(stick.x) < 0.3f ? 0 : prevSx);
            int sy = stick.y > 0.6f || ku ? 1 : stick.y < -0.6f || kd ? -1 : (Mathf.Abs(stick.y) < 0.3f ? 0 : prevSy);
            StickXDown = sx != 0 && sx != prevSx ? sx : 0;
            StickYDown = sy != 0 && sy != prevSy ? sy : 0;

            prevL = l; prevR = r; prevCont = cont; prevBack = back; prevSx = sx; prevSy = sy;
        }

        static bool Btn(XRNode node, InputFeatureUsage<bool> usage)
        {
            InputDevice d = InputDevices.GetDeviceAtXRNode(node);
            return d.isValid && d.TryGetFeatureValue(usage, out bool v) && v;
        }

        static Vector2 Stick(XRNode node)
        {
            InputDevice d = InputDevices.GetDeviceAtXRNode(node);
            return d.isValid && d.TryGetFeatureValue(UnityEngine.XR.CommonUsages.primary2DAxis, out Vector2 v) ? v : Vector2.zero;
        }
    }
}
