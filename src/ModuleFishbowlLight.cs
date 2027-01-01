using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// What the stock light module of a part has no keys for: how far and how wide its
    /// lights reach, and the colour they start with in each variant of the part. A lamp
    /// painted red or orange is a brake light or a turn signal: dimmer, and no beam. Goes
    /// after the ModuleLight it completes, which stays in charge of everything else.
    /// </summary>
    public class ModuleFishbowlLight : PartModule
    {
        /// <summary>Reach of the lights, in metres; 0 keeps that of the model.</summary>
        [KSPField]
        public float range;

        /// <summary>
        /// Reach of the lights while they are red or orange, in metres, without the beam
        /// Waterfall draws; 0 makes no difference between colours.
        /// </summary>
        [KSPField]
        public float signalRange;

        /// <summary>Width of the beam, in degrees; 0 keeps that of the model.</summary>
        [KSPField]
        public float spotAngle;

        /// <summary>
        /// For lights that turn around a middle: brings each this far from it, on the
        /// side it shines to, and makes it a spotlight. 0 leaves them where they are.
        /// </summary>
        [KSPField]
        public float lensDistance;

        // The variant whose colour the light was given: a light that no longer has that
        // colour was painted by the player, and keeps it.
        [KSPField(isPersistant = true)]
        public string colouredFor = "";

        // "variant, red, green, blue". Public to be copied from the prefab.
        public List<string> variantColors = new List<string>();

        private static readonly Color StockWhite = new Color(0.875f, 0.875f, 0.875f);

        // What Waterfall calls the object of the beam, one under each light. The flare is
        // another, and stays.
        private const string BeamObject = "Waterfall_FX_lightFx";
        private const float BeamCheckInterval = 0.25f;

        private ModuleLight stock;
        private readonly List<Light> lights = new List<Light>();
        private readonly List<float> reach = new List<float>();
        private Color seen = Color.clear;
        private bool signal;
        private float nextBeamCheck;

        public override void OnLoad(ConfigNode node)
        {
            if (node.HasValue("variantColor"))
            {
                variantColors = new List<string>(node.GetValues("variantColor"));
            }
        }

        public override void OnInitialize()
        {
            // Saved with each craft, and off in those built before.
            stock = part.Modules.GetModule<ModuleLight>();
            if (stock != null)
            {
                stock.disableColorPicker = false;
            }
        }

        public override void OnStart(StartState state)
        {
            stock = part.Modules.GetModule<ModuleLight>();
            if (stock == null)
            {
                return;
            }
            stock.disableColorPicker = false;
            stock.Fields["colorChanger"].guiActive = true;
            stock.Fields["colorChanger"].guiActiveEditor = true;
            Aim();
            if (part.variants != null)
            {
                Colour(part.variants.SelectedVariant);
                GameEvents.onVariantApplied.Add(OnVariant);
            }
        }

        private void OnDestroy()
        {
            GameEvents.onVariantApplied.Remove(OnVariant);
        }

        private void OnVariant(Part changed, PartVariant variant)
        {
            if (changed == part)
            {
                Colour(variant);
            }
        }

        private void Aim()
        {
            lights.Clear();
            reach.Clear();
            lights.AddRange(part.FindModelComponents<Light>(stock.lightName));
            if (lights.Count == 0)
            {
                Debug.LogWarning("[Fishbowl] " + part.partInfo.name + ": no light named " + stock.lightName + " in the model, ModuleLight cannot switch it");
                return;
            }
            if (lensDistance > 0f)
            {
                Vector3 middle = Vector3.zero;
                for (int i = 0; i < lights.Count; i++)
                {
                    middle += lights[i].transform.position / lights.Count;
                }
                // One may hang from another and be moved with it: the outermost go first.
                lights.Sort((a, b) => Depth(a.transform).CompareTo(Depth(b.transform)));
                for (int i = 0; i < lights.Count; i++)
                {
                    lights[i].transform.position = middle + lights[i].transform.forward * lensDistance;
                    lights[i].type = LightType.Spot;
                }
            }
            for (int i = 0; i < lights.Count; i++)
            {
                if (range > 0f)
                {
                    lights[i].range = range;
                }
                reach.Add(lights[i].range);
                if (spotAngle > 0f)
                {
                    lights[i].spotAngle = spotAngle;
                }
            }
        }

        private void Update()
        {
            if (signalRange <= 0f || stock == null || lights.Count == 0)
            {
                return;
            }
            Color now = stock.GetCurrentColor();
            if (now != seen)
            {
                seen = now;
                signal = IsSignal(now);
                nextBeamCheck = 0f;
                for (int i = 0; i < lights.Count; i++)
                {
                    if (lights[i] != null)
                    {
                        lights[i].range = signal ? signalRange : reach[i];
                    }
                }
            }
            // Waterfall makes its objects after this module starts, and again at times.
            if (Time.unscaledTime < nextBeamCheck)
            {
                return;
            }
            nextBeamCheck = Time.unscaledTime + BeamCheckInterval;
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    HideBeam(lights[i].transform, signal);
                }
            }
        }

        private static void HideBeam(Transform light, bool hide)
        {
            for (int i = 0; i < light.childCount; i++)
            {
                Transform child = light.GetChild(i);
                if (!child.name.StartsWith(BeamObject, System.StringComparison.Ordinal))
                {
                    continue;
                }
                foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>(true))
                {
                    renderer.forceRenderingOff = hide;
                }
            }
        }

        // Red to orange, and a full colour: pale and yellow lamps are headlights.
        private static bool IsSignal(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out float _);
            return saturation > 0.5f && (hue < 0.125f || hue > 0.94f);
        }

        private static int Depth(Transform transform)
        {
            int depth = 0;
            for (; transform.parent != null; transform = transform.parent)
            {
                depth++;
            }
            return depth;
        }

        private void Colour(PartVariant variant)
        {
            if (stock == null || variant == null || variant.Name == colouredFor)
            {
                return;
            }
            if (Near(stock.GetCurrentColor(), ColourOf(colouredFor)))
            {
                stock.OnColorChanged(ColourOf(variant.Name));
            }
            colouredFor = variant.Name;
        }

        private Color ColourOf(string variant)
        {
            for (int i = 0; i < variantColors.Count; i++)
            {
                string[] parts = variantColors[i].Split(',');
                if (parts.Length == 4 && parts[0].Trim() == variant
                    && Read(parts[1], out float r) && Read(parts[2], out float g) && Read(parts[3], out float b))
                {
                    return new Color(r, g, b);
                }
            }
            return StockWhite;
        }

        private static bool Read(string text, out float value)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool Near(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.02f;
        }
    }
}
