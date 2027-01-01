using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// Temporary testing aid, shown by testPanel = true in FISHBOWL_CABIN_LIGHTS: one
    /// button for each level of CabinLights.Saving, to compare them without a restart.
    /// Hidden with the rest of the interface (F2).
    /// </summary>
    internal sealed class TestPanel : MonoBehaviour
    {
        // The level the settings ask for: the lower ones have no effect.
        internal int least;

        private Rect window = new Rect(300f, 60f, 190f, 0f);
        private string[] levels;
        private bool hidden;

        private void Awake()
        {
            levels = new string[CabinLights.MaxSaving + 1];
            for (int i = 0; i < levels.Length; i++)
            {
                levels[i] = i.ToString();
            }
            GameEvents.onHideUI.Add(Hide);
            GameEvents.onShowUI.Add(Show);
        }

        private void OnDestroy()
        {
            GameEvents.onHideUI.Remove(Hide);
            GameEvents.onShowUI.Remove(Show);
        }

        private void Hide()
        {
            hidden = true;
        }

        private void Show()
        {
            hidden = false;
        }

        private void OnGUI()
        {
            if (hidden)
            {
                return;
            }
            // Drawn for a screen 1080 pixels high, so it stays readable on larger ones.
            Matrix4x4 before = GUI.matrix;
            float scale = Mathf.Max(1f, Screen.height / 1080f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUI.skin = HighLogic.Skin;
            window = GUILayout.Window(GetInstanceID(), window, Draw, "Fishbowl");
            GUI.matrix = before;
        }

        private void Draw(int id)
        {
            int level = Mathf.Max(CabinLights.Saving, least);
            int chosen = GUILayout.Toolbar(level, levels);
            if (chosen != level)
            {
                CabinLights.Saving = chosen;
            }
            GUI.DragWindow();
        }
    }
}
