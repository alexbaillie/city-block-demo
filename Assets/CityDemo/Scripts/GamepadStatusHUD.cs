using System.Text;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CityDemo
{
    /// <summary>
    /// Small on-screen panel showing the controls and any connected controllers,
    /// with live stick values so you can check your Xbox 360 pad is working.
    /// Press F1 to show or hide it.
    /// </summary>
    public class GamepadStatusHUD : MonoBehaviour
    {
        [SerializeField] private bool visible = true;

        private GUIStyle _style;
        private readonly StringBuilder _text = new StringBuilder(512);

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f1Key.wasPressedThisFrame) visible = !visible;
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.F1)) visible = !visible;
#endif
        }

        private void OnGUI()
        {
            if (!visible) return;

            float scale = Mathf.Max(1f, Screen.height / 1080f);
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
            }
            _style.fontSize = Mathf.RoundToInt(16 * scale);

            _text.Length = 0;
            _text.AppendLine("<b>City Block Demo</b>   <color=#aaaaaa>(F1 hides this)</color>");
            _text.AppendLine("Move: WASD / left stick     Look: mouse / right stick");
            _text.AppendLine("Jump: Space / A     Sprint: Left Shift     Respawn: R / Back");
            _text.AppendLine();
            AppendControllers(_text);

            float width = 520f * scale;
            float height = _style.CalcHeight(new GUIContent(_text.ToString()), width - 20f * scale) + 20f * scale;
            Rect box = new Rect(10f * scale, 10f * scale, width, height);
            GUI.Box(box, GUIContent.none);
            GUI.Label(new Rect(box.x + 10f * scale, box.y + 10f * scale, width - 20f * scale, height), _text.ToString(), _style);
        }

        private static void AppendControllers(StringBuilder sb)
        {
#if ENABLE_INPUT_SYSTEM
            if (Gamepad.all.Count == 0)
            {
                sb.AppendLine("<color=#ffcc66>No controller detected.</color> Plug in your Xbox 360 controller (USB).");
                return;
            }

            foreach (Gamepad pad in Gamepad.all)
            {
                Vector2 left = pad.leftStick.ReadValue();
                Vector2 right = pad.rightStick.ReadValue();
                sb.Append("<color=#88ff88>Controller:</color> ").AppendLine(pad.displayName);
                sb.AppendFormat("   Left stick ({0:0.00}, {1:0.00})   Right stick ({2:0.00}, {3:0.00})",
                                left.x, left.y, right.x, right.y);
                sb.AppendLine();
            }
#else
            sb.AppendLine("<color=#ffcc66>The Input System package is not active, so controllers can't be listed.</color>");
#endif
        }
    }
}
