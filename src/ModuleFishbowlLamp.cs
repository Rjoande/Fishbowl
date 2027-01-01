using System.Collections.Generic;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// The colour of the lamp of a part (FISHBOWL_PART_LIGHT), picked in the part's menu
    /// with the game's own colour window and saved with the craft. The light, its lens
    /// and the beam Waterfall draws all take it.
    /// </summary>
    public class ModuleFishbowlLamp : PartModule
    {
        // The white of the stock lights, unless the part's config says otherwise.
        [KSPField(isPersistant = true)]
        public float lightR = 0.875f;

        [KSPField(isPersistant = true)]
        public float lightG = 0.875f;

        [KSPField(isPersistant = true)]
        public float lightB = 0.875f;

        // Only the place of the picker in the menu: it holds nothing.
        [UI_ColorPicker]
        [KSPField(guiActive = true, guiActiveEditor = true, guiActiveUnfocused = true, unfocusedRange = 10f, guiName = "#autoLOC_8003454")]
        public string lampColor;

        internal Color Color => new Color(lightR, lightG, lightB, 1f);

        public override Color GetCurrentColor()
        {
            return Color;
        }

        public override Color GetCurrentColor(string fieldName)
        {
            return Color;
        }

        public override List<Color> PresetColors()
        {
            return GameSettings.GetLightPresetColors();
        }

        // The game calls this on every module of the parts in symmetry, whichever
        // picker was used.
        public override void OnColorChanged(Color color, string pickerID = "")
        {
            if (pickerID != nameof(lampColor))
            {
                return;
            }
            lightR = color.r;
            lightG = color.g;
            lightB = color.b;
        }
    }
}
