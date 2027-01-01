using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// A light of the part's own model, from FISHBOWL_PART_LIGHT: the lamp in the nose
    /// of AirplanePlus's MK1 Viewer's Cockpit II, whose lens is one mesh and one glow
    /// texture with the windows. The light follows the cabin lights, or a switch of its
    /// own, and the glow of that mesh is painted here: the windows in the colour of
    /// the cabin lamps, the lens in its own, each as bright as its switch says.
    /// </summary>
    internal sealed class ModelLight
    {
        // The texels of a mask that are windows and those that are lens, and how
        // much of each they are.
        private sealed class Shapes
        {
            internal int width;
            internal int height;
            internal int[] windows;
            internal byte[] windowShare;
            internal int[] lens;
            internal byte[] lensShare;
        }

        // Below this a channel of the mask counts as empty: block compression
        // leaves traces around a shape.
        private const int MaskFloor = 8;

        private static readonly Dictionary<string, Shapes> masks = new Dictionary<string, Shapes>();

        private readonly LightSettings.ModelLightRule rule;
        // None where the lamp goes with the cabin lights.
        private readonly ModuleColorChanger toggle;
        private readonly List<Light> lights;
        private readonly Shapes shapes;
        // Where the part lets the player pick the colour; none, the rule has it.
        private readonly ModuleFishbowlLamp picker;
        private Color color;
        private readonly Color32[] texels;
        private Color32 paintedWindows;
        private Color32 paintedLens;
        private bool painted;
        private bool dark = true;

        /// <summary>The light a part is given, if any and if the switch it names is there.</summary>
        internal static ModelLight For(Part part, LightSettings settings)
        {
            LightSettings.ModelLightRule rule = settings.ModelLight(part.partInfo.name);
            if (rule == null)
            {
                return null;
            }
            if (string.IsNullOrEmpty(rule.toggle))
            {
                return new ModelLight(part, rule, null, settings.log);
            }
            foreach (PartModule module in part.Modules)
            {
                if (module is ModuleColorChanger changer && changer.moduleID == rule.toggle)
                {
                    return new ModelLight(part, rule, changer, settings.log);
                }
            }
            return null;
        }

        private ModelLight(Part part, LightSettings.ModelLightRule rule, ModuleColorChanger toggle, bool log)
        {
            this.rule = rule;
            this.toggle = toggle;
            lights = part.FindModelComponents<Light>(rule.light);
            for (int i = 0; i < lights.Count; i++)
            {
                if (rule.range > 0f)
                {
                    lights[i].range = rule.range;
                }
                lights[i].intensity = 0f;
                lights[i].enabled = false;
            }
            picker = part.Modules.GetModule<ModuleFishbowlLamp>();
            Tint(picker == null ? rule.color : picker.Color);
            shapes = string.IsNullOrEmpty(rule.mask) || string.IsNullOrEmpty(rule.renderer) ? null : Mask(rule.mask);
            if (shapes != null)
            {
                Glow = new Texture2D(shapes.width, shapes.height, TextureFormat.RGBA32, true)
                {
                    name = "Fishbowl lamp glow",
                    wrapMode = TextureWrapMode.Clamp,
                };
                texels = new Color32[shapes.width * shapes.height];
                Color32 black = new Color32(0, 0, 0, 255);
                for (int i = 0; i < texels.Length; i++)
                {
                    texels[i] = black;
                }
                Glow.SetPixels32(texels);
                Glow.Apply(true, false);
            }
            if (log)
            {
                Debug.Log("[Fishbowl] Cabin lights: " + part.partInfo.name + ", " + lights.Count + " lights of the model on "
                    + (toggle == null ? "the cabin lights" : "the switch " + rule.toggle) + (shapes == null ? ", glow not painted" : ", glow painted over " + shapes.windows.Length + " window and "
                    + shapes.lens.Length + " lens texels"));
            }
        }

        /// <summary>The mesh whose glow is painted here, if there is a mask for it.</summary>
        internal string Renderer => shapes == null ? null : rule.renderer;

        /// <summary>The glow texture of that mesh, for the materials that draw it.</summary>
        internal Texture2D Glow { get; }

        /// <summary>
        /// Lights the lamp as far as its switch is on and paints the glow.
        /// <paramref name="windows"/> is what the windows glow with now; with
        /// <paramref name="bound"/> the materials of the mesh carry the texture.
        /// </summary>
        internal void Update(Color windows, PartSwitch cabin, bool bound)
        {
            float level = toggle == null ? cabin.Level() : Mathf.Clamp01(toggle.GetScalar);
            bool on = level > 0f;
            if (picker != null && picker.Color != color)
            {
                Tint(picker.Color);
            }
            for (int i = 0; i < lights.Count; i++)
            {
                Light light = lights[i];
                if (light == null)
                {
                    continue;
                }
                // Down to nothing too: a beam drawn by Waterfall goes by the intensity.
                light.intensity = rule.intensity * level;
                if (light.enabled != on)
                {
                    light.enabled = on;
                }
            }

            Color lens = color * (rule.lens * level);
            if (windows.maxColorComponent <= 0f && !on)
            {
                if (!dark)
                {
                    dark = true;
                    cabin.Paint(Color.black);
                }
                return;
            }
            dark = false;
            if (!bound || Glow == null)
            {
                // Not drawn by ShineFix: one colour for all the glow texture shows.
                Color both = windows + lens;
                both.a = 1f;
                cabin.Paint(both);
                return;
            }
            // The texture carries the two colours; the part's own glow colour only
            // how far above full they go.
            float top = Mathf.Max(1f, Mathf.Max(windows.maxColorComponent, lens.maxColorComponent));
            Paint(windows / top, lens / top);
            cabin.Paint(new Color(top, top, top, 1f));
        }

        private void Tint(Color wanted)
        {
            color = wanted;
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].color = wanted;
                }
            }
        }

        internal void Dispose()
        {
            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].enabled = false;
                    lights[i].intensity = 0f;
                }
            }
            if (Glow != null)
            {
                UnityEngine.Object.Destroy(Glow);
            }
        }

        private void Paint(Color windows, Color lens)
        {
            Color32 window = windows;
            Color32 glass = lens;
            if (painted && Same(window, paintedWindows) && Same(glass, paintedLens))
            {
                return;
            }
            painted = true;
            paintedWindows = window;
            paintedLens = glass;
            Fill(shapes.windows, shapes.windowShare, window);
            Fill(shapes.lens, shapes.lensShare, glass);
            Glow.SetPixels32(texels);
            Glow.Apply(true, false);
        }

        private void Fill(int[] where, byte[] share, Color32 color)
        {
            for (int i = 0; i < where.Length; i++)
            {
                int part = share[i];
                texels[where[i]] = new Color32((byte)(color.r * part / 255), (byte)(color.g * part / 255), (byte)(color.b * part / 255), 255);
            }
        }

        private static bool Same(Color32 a, Color32 b)
        {
            return a.r == b.r && a.g == b.g && a.b == b.b;
        }

        // The shapes of a mask, read once: red is windows, green is lens.
        private static Shapes Mask(string url)
        {
            if (masks.TryGetValue(url, out Shapes found))
            {
                return found;
            }
            Shapes result = null;
            Texture2D source = GameDatabase.Instance.GetTexture(url, false);
            if (source == null)
            {
                Debug.LogWarning("[Fishbowl] Missing lamp mask " + url);
            }
            else
            {
                Color32[] read = Read(source);
                List<int> windows = new List<int>();
                List<byte> windowShare = new List<byte>();
                List<int> lens = new List<int>();
                List<byte> lensShare = new List<byte>();
                for (int i = 0; i < read.Length; i++)
                {
                    // A texel is one or the other: the stronger channel wins.
                    if (read[i].r > MaskFloor && read[i].r >= read[i].g)
                    {
                        windows.Add(i);
                        windowShare.Add(read[i].r);
                    }
                    else if (read[i].g > MaskFloor)
                    {
                        lens.Add(i);
                        lensShare.Add(read[i].g);
                    }
                }
                result = new Shapes
                {
                    width = source.width,
                    height = source.height,
                    windows = windows.ToArray(),
                    windowShare = windowShare.ToArray(),
                    lens = lens.ToArray(),
                    lensShare = lensShare.ToArray(),
                };
            }
            masks[url] = result;
            return result;
        }

        // The texels of a texture the game may have compressed and locked: drawn
        // onto a render texture and read back from there.
        private static Color32[] Read(Texture2D source)
        {
            if (source.isReadable)
            {
                try
                {
                    return source.GetPixels32();
                }
                catch (Exception)
                {
                    // A format that cannot be read in place: go by the render texture.
                }
            }
            RenderTexture target = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            Texture2D copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            copy.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            Color32[] read = copy.GetPixels32();
            UnityEngine.Object.Destroy(copy);
            return read;
        }
    }
}
