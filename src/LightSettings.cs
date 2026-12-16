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

        /// <summary>Corrections to the lamps of one part, from FISHBOWL_CABIN_LAMP.</summary>
        internal sealed class LampTuning
        {
            internal float intensity = 1f;
            internal float range = 1f;
            internal float glow = 1f;
            internal Color? color;
        }

        private static readonly LampTuning Untouched = new LampTuning();
        private readonly Dictionary<string, LampTuning> tunings = new Dictionary<string, LampTuning>();

        internal LampTuning Tuning(string part)
        {
            return tunings.TryGetValue(part, out LampTuning found) ? found : Untouched;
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
                Read(node, "log", ref s.log);
                if (node.HasValue("fallbackColor"))
                {
                    s.fallbackColor = ConfigNode.ParseColor(node.GetValue("fallbackColor"));
                }
            }

            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("FISHBOWL_CABIN_LAMP"))
            {
                string part = node.GetValue("part");
                if (string.IsNullOrEmpty(part))
                {
                    continue;
                }
                LampTuning tuning = new LampTuning();
                Read(node, "intensity", ref tuning.intensity);
                Read(node, "range", ref tuning.range);
                Read(node, "glow", ref tuning.glow);
                if (node.HasValue("color"))
                {
                    tuning.color = ConfigNode.ParseColor(node.GetValue("color"));
                }
                tuning.intensity = Mathf.Max(0f, tuning.intensity);
                tuning.range = Mathf.Max(0.01f, tuning.range);
                // KSP turns the underscores of part names into dots.
                s.tunings[part.Replace('_', '.')] = tuning;
            }

            s.distance = Mathf.Max(1f, s.distance);
            s.intensity = Mathf.Max(0f, s.intensity);
            s.glow = Mathf.Max(0f, s.glow);
            s.shadowNearPlane = Mathf.Max(0.1f, s.shadowNearPlane);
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
