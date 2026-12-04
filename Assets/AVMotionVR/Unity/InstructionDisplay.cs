// InstructionDisplay.cs
// Head-locked instruction text (TextMeshPro, world space). Put on a child of the XR camera.

using TMPro;
using UnityEngine;

namespace AVMotion
{
    public class InstructionDisplay : MonoBehaviour
    {
        public float distanceM = 1.2f;
        public float widthM = 0.9f;
        public float fontSize = 0.45f;   // TMP world units; tune for legibility on the headset
        public Color color = Color.white;

        TextMeshPro tmp;

        void Awake()
        {
            tmp = gameObject.GetComponent<TextMeshPro>();
            if (tmp == null) tmp = gameObject.AddComponent<TextMeshPro>();
            transform.localPosition = new Vector3(0f, 0f, distanceM);
            transform.localRotation = Quaternion.identity;
            tmp.rectTransform.sizeDelta = new Vector2(widthM, 0.8f * widthM);
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableWordWrapping = true;
            tmp.color = color;
            tmp.text = "";
        }

        public void Show(string text) { tmp.text = text; tmp.enabled = true; }
        public void Hide() { tmp.text = ""; tmp.enabled = false; }
    }
}
