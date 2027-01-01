using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// Global cabin light options, read from the FISHBOWL_CABIN_LIGHTS node each
    /// time a flight scene starts.
    /// </summary>
    internal sealed class LightSettings
    {
        internal bool enabled = true;

        // Lamps are lit only where ShineFix draws the cabin: within this distance
        // of the camera, fading out over its last fifth. Defaults to ShineFix's
        // own interiorDistance.
        internal float distance = 35f;

        internal float intensity = 1f;

        // Shadows keep a lamp's light inside its own hull.
        internal bool shadows = true;
        internal bool softShadows;
        internal int shadowResolution;
        internal float shadowBias = 0.02f;
        internal float shadowNearPlane = 0.1f;

        // Most lamps lit at once over the whole scene, nearest cabins first;
        // 0 means no limit.
        internal int maxLamps;

        // Cabins whose part has no light control stay lit.
        internal bool litWithoutControl = true;

        // Interiors without lights of their own get one lamp at their centre.
        internal bool fallbackLamp = true;
        internal Color fallbackColor = new Color(1f, 0.96f, 0.84f);
        internal float fallbackIntensity = 1f;

        // Writes what each cabin found, and the cost per frame, to KSP.log.
        internal bool log;

        // The lights of the IVA view follow the part's light control, and the light
        // props of RPM and MAS move it.
        internal bool interiorView = true;

        // Windows glow with the colour of the cabin lamps where the cabin is not
        // drawn; 0 is no glow.
        internal float glow = 0.8f;

        // How much of that glow a colour keeps once it is as saturated as
        // coloredSaturation, 0 to 1; white keeps it all, colours in between less.
        internal float coloredGlow = 0.2f;
        internal float coloredSaturation = 0.6f;

        /// <summary>Corrections to the lamps of one part, from FISHBOWL_CABIN_LAMP.</summary>
        internal sealed class LampTuning
        {
            internal float intensity = 1f;
            internal float range = 1f;
            internal float glow = 1f;
            // What the lights of the living interior itself are dimmed by: the cabin
            // as its crew sees it, in the IVA view.
            internal float interiorIntensity = 1f;
            internal Color? color;
            internal string cabinClass;
            // A colour named for this very cabin repaints all its lamps; one that comes
            // from its class leaves alone those the author gave a colour.
            internal bool repaint;
        }

        // A cabin with more lamps than this has those of one kind that stand closer
        // than mergeDistance, in metres, made into one; 0 never merges.
        internal int mergeAbove = 10;
        internal float mergeDistance = 1.5f;

        // Most lamps of one cabin that cast shadows, the nearest to the camera; the
        // others stay lit without. 0 is no limit.
        internal int shadowLamps = 12;

        // How much of the cost of the lamps to give up, 0 to 3, at the least: see
        // CabinLights.Saving, which may ask for more.
        internal int saving;

        // Shows the test panel that sets CabinLights.Saving in flight.
        internal bool testPanel;

        /// <summary>
        /// A pane whose glow is held back, from FISHBOWL_WINDOW_GLOW: one that moves
        /// with an animation glows only while it stands in front of the cabin, one
        /// that glows by the part's own doing only where the cabin is not drawn.
        /// </summary>
        internal sealed class GlowGate
        {
            internal string renderer;
            internal string animation;
            internal float lit;
            internal float dark = 1f;
            internal bool distance;
        }

        /// <summary>
        /// A lamp of the part itself, from FISHBOWL_PART_LAMP: light for a space the
        /// interior does not reach, as the growing racks around the crew corridor of
        /// a greenhouse. Where a part has some, its windows glow in their colour.
        /// </summary>
        internal sealed class PartLamp
        {
            internal Vector3 position;
            internal float range;
            internal float intensity;
            internal Color color;
            // Off for lamps among plants, whose leaves would shade one another.
            internal bool shadows = true;
        }

        private static readonly List<PartLamp> NoPartLamps = new List<PartLamp>();
        private readonly Dictionary<string, List<PartLamp>> partLamps = new Dictionary<string, List<PartLamp>>();

        internal List<PartLamp> PartLamps(string part)
        {
            return partLamps.TryGetValue(part, out List<PartLamp> found) ? found : NoPartLamps;
        }

        // Most lamps of the part itself that cast shadows, the nearest to the camera:
        // shadowLamps of its FISHBOWL_PART_LAMP. 0, the default, is all of them; those
        // of a node with shadows = false never do, and are not counted.
        private readonly Dictionary<string, int> partShadowLamps = new Dictionary<string, int>();

        internal int PartShadowLamps(string part)
        {
            return partShadowLamps.TryGetValue(part, out int found) ? found : 0;
        }

        /// <summary>
        /// A mesh of the part that glows while its lights are on, from glowMesh and
        /// glowColor of its FISHBOWL_PART_LAMP: the fittings those lamps stand for.
        /// </summary>
        internal sealed class GlowMesh
        {
            internal string renderer;
            internal Color color;
        }

        private readonly Dictionary<string, GlowMesh> glowMeshes = new Dictionary<string, GlowMesh>();

        internal GlowMesh PartGlowMesh(string part)
        {
            return glowMeshes.TryGetValue(part, out GlowMesh found) ? found : null;
        }

        // Meshes of an interior not to draw from inside it, from FISHBOWL_INTERIOR_HIDE.
        private readonly Dictionary<string, HashSet<string>> hiddenMeshes = new Dictionary<string, HashSet<string>>();

        internal HashSet<string> HiddenMeshes(string interior)
        {
            return interior != null && hiddenMeshes.TryGetValue(interior, out HashSet<string> found) ? found : null;
        }

        /// <summary>
        /// A light of the part's own model, from FISHBOWL_PART_LIGHT: a lamp whose lens shares a mesh and a glow texture
        /// with the cabin windows.
        /// </summary>
        internal sealed class ModelLightRule
        {
            internal string light;
            // moduleID of the ModuleColorChanger that switches it; without, the cabin
            // lights of the part do.
            internal string toggle;
            internal float intensity = 1f;
            // 0 keeps the reach the model gives it.
            internal float range;
            // For a part without a ModuleFishbowlLamp, which has the colour otherwise.
            internal Color color = Color.white;
            // The mesh with the lens, and what of its glow texture is windows (red)
            // and what is lens (green).
            internal string renderer;
            internal string mask;
            // How bright the lens glows, against the colour of the light.
            internal float lens = 1f;
        }

        private readonly Dictionary<string, ModelLightRule> modelLights = new Dictionary<string, ModelLightRule>();

        internal ModelLightRule ModelLight(string part)
        {
            return modelLights.TryGetValue(part, out ModelLightRule found) ? found : null;
        }

        private static readonly List<GlowGate> NoGates = new List<GlowGate>();
        private readonly Dictionary<string, List<GlowGate>> gates = new Dictionary<string, List<GlowGate>>();

        internal List<GlowGate> Gates(string part)
        {
            return gates.TryGetValue(part, out List<GlowGate> found) ? found : NoGates;
        }

        private static readonly LampTuning Untouched = new LampTuning();
        private readonly Dictionary<string, LampTuning> byPart = new Dictionary<string, LampTuning>();
        private readonly Dictionary<string, LampTuning> byInterior = new Dictionary<string, LampTuning>();

        /// <summary>What is set for a part, else for the interior it has now.</summary>
        internal LampTuning Tuning(string part, string interior)
        {
            if (byPart.TryGetValue(part, out LampTuning found) || (interior != null && byInterior.TryGetValue(interior, out found)))
            {
                return found;
            }
            return Untouched;
        }

        internal static LightSettings Load()
        {
            LightSettings s = new LightSettings();

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("SHINEFIX_SETTINGS"))
            {
                Read(node, "interiorDistance", ref s.distance);
            }
            s.distance = Mathf.Clamp(s.distance, 1f, 100f);

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_CABIN_LIGHTS"))
            {
                Read(node, "enabled", ref s.enabled);
                Read(node, "distance", ref s.distance);
                Read(node, "intensity", ref s.intensity);
                Read(node, "shadows", ref s.shadows);
                Read(node, "softShadows", ref s.softShadows);
                Read(node, "shadowResolution", ref s.shadowResolution);
                Read(node, "shadowBias", ref s.shadowBias);
                Read(node, "shadowNearPlane", ref s.shadowNearPlane);
                Read(node, "maxLamps", ref s.maxLamps);
                Read(node, "litWithoutControl", ref s.litWithoutControl);
                Read(node, "fallbackLamp", ref s.fallbackLamp);
                Read(node, "fallbackIntensity", ref s.fallbackIntensity);
                Read(node, "interiorView", ref s.interiorView);
                Read(node, "glow", ref s.glow);
                Read(node, "coloredGlow", ref s.coloredGlow);
                Read(node, "coloredSaturation", ref s.coloredSaturation);
                Read(node, "mergeAbove", ref s.mergeAbove);
                Read(node, "mergeDistance", ref s.mergeDistance);
                Read(node, "shadowLamps", ref s.shadowLamps);
                Read(node, "saving", ref s.saving);
                Read(node, "testPanel", ref s.testPanel);
                Read(node, "log", ref s.log);
                if (node.HasValue("fallbackColor"))
                {
                    s.fallbackColor = ConfigNode.ParseColor(node.GetValue("fallbackColor"));
                }
            }

            // One colour for every cabin of a class, from FISHBOWL_CABIN_CLASS, and
            // if it names one, one light inside.
            Dictionary<string, Color> classes = new Dictionary<string, Color>();
            Dictionary<string, float> classInside = new Dictionary<string, float>();
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_CABIN_CLASS"))
            {
                if (node.HasValue("name") && node.HasValue("color"))
                {
                    classes[node.GetValue("name")] = ConfigNode.ParseColor(node.GetValue("color"));
                }
                if (node.HasValue("name") && node.HasValue("interiorIntensity"))
                {
                    float inside = 1f;
                    Read(node, "interiorIntensity", ref inside);
                    classInside[node.GetValue("name")] = inside;
                }
            }

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_CABIN_LAMP"))
            {
                string part = node.GetValue("part");
                string interior = node.GetValue("interior");
                if (string.IsNullOrEmpty(part) && string.IsNullOrEmpty(interior))
                {
                    continue;
                }
                LampTuning tuning = new LampTuning { cabinClass = node.GetValue("class") };
                Read(node, "intensity", ref tuning.intensity);
                Read(node, "range", ref tuning.range);
                Read(node, "glow", ref tuning.glow);
                if (!string.IsNullOrEmpty(tuning.cabinClass) && classInside.TryGetValue(tuning.cabinClass, out float sharedInside))
                {
                    tuning.interiorIntensity = sharedInside;
                }
                Read(node, "interiorIntensity", ref tuning.interiorIntensity);
                if (node.HasValue("color"))
                {
                    tuning.color = ConfigNode.ParseColor(node.GetValue("color"));
                    tuning.repaint = true;
                }
                else if (!string.IsNullOrEmpty(tuning.cabinClass))
                {
                    if (classes.TryGetValue(tuning.cabinClass, out Color shared))
                    {
                        tuning.color = shared;
                    }
                    else
                    {
                        Debug.LogWarning("[Fishbowl] No FISHBOWL_CABIN_CLASS named " + tuning.cabinClass + ", asked for by " + (part ?? interior));
                    }
                }
                tuning.intensity = Mathf.Max(0f, tuning.intensity);
                tuning.range = Mathf.Max(0.01f, tuning.range);
                // Never zero: the lamps outside are read back through it.
                tuning.interiorIntensity = Mathf.Max(0.01f, tuning.interiorIntensity);
                if (!string.IsNullOrEmpty(part))
                {
                    // KSP turns the underscores of part names into dots.
                    s.byPart[part.Replace('_', '.')] = tuning;
                }
                else
                {
                    s.byInterior[interior] = tuning;
                }
            }

            // One node gives every lamp of a kind: a position each, in the part's space.
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_PART_LAMP"))
            {
                string part = node.GetValue("part");
                if (string.IsNullOrEmpty(part) || !node.HasValue("position"))
                {
                    continue;
                }
                float range = 1f;
                float intensity = 1f;
                bool shadows = true;
                Read(node, "range", ref range);
                Read(node, "intensity", ref intensity);
                Read(node, "shadows", ref shadows);
                Color color = node.HasValue("color") ? ConfigNode.ParseColor(node.GetValue("color")) : s.fallbackColor;
                part = part.Replace('_', '.');
                if (node.HasValue("shadowLamps"))
                {
                    int shadowLamps = 0;
                    Read(node, "shadowLamps", ref shadowLamps);
                    s.partShadowLamps[part] = Mathf.Max(0, shadowLamps);
                }
                if (node.HasValue("glowMesh"))
                {
                    s.glowMeshes[part] = new GlowMesh
                    {
                        renderer = node.GetValue("glowMesh"),
                        color = node.HasValue("glowColor") ? ConfigNode.ParseColor(node.GetValue("glowColor")) : color,
                    };
                }
                if (!s.partLamps.TryGetValue(part, out List<PartLamp> list))
                {
                    s.partLamps.Add(part, list = new List<PartLamp>());
                }
                foreach (string position in node.GetValues("position"))
                {
                    list.Add(new PartLamp
                    {
                        position = ConfigNode.ParseVector3(position),
                        range = Mathf.Max(0.01f, range),
                        intensity = Mathf.Max(0f, intensity),
                        color = color,
                        shadows = shadows,
                    });
                }
            }

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_INTERIOR_HIDE"))
            {
                string interior = node.GetValue("interior");
                if (string.IsNullOrEmpty(interior))
                {
                    continue;
                }
                if (!s.hiddenMeshes.TryGetValue(interior, out HashSet<string> meshes))
                {
                    s.hiddenMeshes.Add(interior, meshes = new HashSet<string>());
                }
                meshes.UnionWith(node.GetValues("renderer"));
            }

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_PART_LIGHT"))
            {
                string part = node.GetValue("part");
                ModelLightRule rule = new ModelLightRule
                {
                    light = node.GetValue("light"),
                    toggle = node.GetValue("switch"),
                    renderer = node.GetValue("renderer"),
                    mask = node.GetValue("mask"),
                };
                if (string.IsNullOrEmpty(part) || string.IsNullOrEmpty(rule.light))
                {
                    continue;
                }
                Read(node, "intensity", ref rule.intensity);
                Read(node, "range", ref rule.range);
                Read(node, "lens", ref rule.lens);
                if (node.HasValue("color"))
                {
                    rule.color = ConfigNode.ParseColor(node.GetValue("color"));
                }
                rule.intensity = Mathf.Max(0f, rule.intensity);
                rule.range = Mathf.Max(0f, rule.range);
                rule.lens = Mathf.Max(0f, rule.lens);
                s.modelLights[part.Replace('_', '.')] = rule;
            }

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_WINDOW_GLOW"))
            {
                string part = node.GetValue("part");
                GlowGate gate = new GlowGate { renderer = node.GetValue("renderer"), animation = node.GetValue("animation") };
                Read(node, "distance", ref gate.distance);
                if (string.IsNullOrEmpty(part) || string.IsNullOrEmpty(gate.renderer)
                    || (string.IsNullOrEmpty(gate.animation) && !gate.distance))
                {
                    continue;
                }
                Read(node, "lit", ref gate.lit);
                Read(node, "dark", ref gate.dark);
                part = part.Replace('_', '.');
                if (!s.gates.TryGetValue(part, out List<GlowGate> list))
                {
                    s.gates.Add(part, list = new List<GlowGate>());
                }
                list.Add(gate);
            }

            s.distance = Mathf.Max(1f, s.distance);
            s.intensity = Mathf.Max(0f, s.intensity);
            s.glow = Mathf.Max(0f, s.glow);
            s.coloredGlow = Mathf.Clamp01(s.coloredGlow);
            // Above the saturation that still counts as white, or the ramp has no length.
            s.coloredSaturation = Mathf.Clamp(s.coloredSaturation, 0.3f, 1f);
            s.shadowNearPlane = Mathf.Max(0.1f, s.shadowNearPlane);
            s.saving = Mathf.Clamp(s.saving, 0, CabinLights.MaxSaving);
            return s;
        }

        private static void Read(ConfigNode node, string name, ref bool value)
        {
            if (node.HasValue(name) && bool.TryParse(node.GetValue(name), out bool parsed))
            {
                value = parsed;
            }
        }

        private static void Read(ConfigNode node, string name, ref float value)
        {
            if (node.HasValue(name) && float.TryParse(node.GetValue(name), NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            {
                value = parsed;
            }
        }

        private static void Read(ConfigNode node, string name, ref int value)
        {
            if (node.HasValue(name) && int.TryParse(node.GetValue(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                value = parsed;
            }
        }
    }
}
