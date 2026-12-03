using System.Collections.Generic;
using System.Text;
using KSP.Localization;
using UnityEngine;

namespace Fishbowl
{
    // LOCAL TEST ONLY: keys for comparing the glass in flight. One swaps the split
    // and single layers, one steps Real Windows' own glass through three states,
    // one steps the use of its window map through three states and times the frames
    // that follow, one switches an interior's lights off and on and lists them in
    // the log, two step through the tint presets and through a few interior exposures.
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal class GlassTestKeys : MonoBehaviour
    {
        private const float MessageTime = 4f;
        private const float TimingWindow = 5f;
        private static readonly float[] Exposures = { 1f, 0.5f, 0.2f };

        // The feather to go back to after the one-sample state
        private float feather = 1f;
        // Frames counted since the window map key was pressed, null when not timing
        private string timedState;
        private float timedSince;
        private int timedFrames;

        private struct SavedLight
        {
            public Light Light;
            public bool Enabled;
        }

        // Interiors whose lights are off now, with the state to put back
        private readonly Dictionary<InternalModel, List<SavedLight>> dimmed = new Dictionary<InternalModel, List<SavedLight>>();

        private void Start()
        {
            GlassConfig.EnsureLoaded();
            if (GlassConfig.RealWindowsMaskFeather > 0f)
                feather = GlassConfig.RealWindowsMaskFeather;
            // Looked up once per flight so the log says whether Real Windows is there
            bool present = RealWindowsBridge.Present;
            Log.Info("Test keys: layers " + GlassConfig.LayersKey + ", Real Windows glass " + GlassConfig.RealWindowsGlassKey
                + ", Real Windows map " + GlassConfig.RealWindowsMaskKey
                + ", interior lights " + GlassConfig.InteriorLightKey + ", tint " + GlassConfig.TintKey
                + ", exposure " + GlassConfig.ExposureKey + (present ? "" : " (Real Windows absent)"));
        }

        private void OnDestroy()
        {
            foreach (KeyValuePair<InternalModel, List<SavedLight>> pair in dimmed)
                Restore(pair.Value);
            dimmed.Clear();
            RealWindowsBridge.RestoreGlass();
        }

        private void Update()
        {
            if (Pressed(GlassConfig.LayersKey))
                ToggleLayers();
            if (Pressed(GlassConfig.RealWindowsGlassKey))
                CycleRealWindowsGlass();
            TimeFrames();
            if (Pressed(GlassConfig.RealWindowsMaskKey))
                CycleRealWindowsMap();
            if (Pressed(GlassConfig.InteriorLightKey))
                InteriorLights();
            if (Pressed(GlassConfig.TintKey))
                NextTint();
            if (Pressed(GlassConfig.ExposureKey))
                NextExposure();
        }

        private static bool Pressed(KeyCode key)
        {
            return key != KeyCode.None && Input.GetKeyDown(key);
        }

        private static void Say(string message)
        {
            ScreenMessages.PostScreenMessage(message, MessageTime, ScreenMessageStyle.UPPER_CENTER);
        }

        private static void ToggleLayers()
        {
            GlassConfig.Split = !GlassConfig.Split;
            GlassConfig.RaiseChanged();
            string layers = GlassConfig.Split ? "split" : "single";
            Log.Info("Layers set to " + layers);
            Say(Localizer.Format("#LOC_Fishbowl_Test_Layers", layers));
        }

        private static void NextTint()
        {
            string tint = GlassConfig.NextTint();
            GlassConfig.RaiseChanged();
            Log.Info("Tint set to " + tint);
            Say(Localizer.Format("#LOC_Fishbowl_Test_Tint", tint));
        }

        // The next value of the list below the current one, wrapping to the first
        private static void NextExposure()
        {
            int next = 0;
            for (int i = 0; i < Exposures.Length; i++)
            {
                if (Exposures[i] < GlassConfig.InteriorExposure - 0.001f)
                {
                    next = i;
                    break;
                }
            }
            GlassConfig.InteriorExposure = Exposures[next];
            Log.Info("Interior exposure set to " + Exposures[next]);
            Say(Localizer.Format("#LOC_Fishbowl_Test_Exposure", Exposures[next].ToString("0.##")));
        }

        private static void CycleRealWindowsGlass()
        {
            if (!RealWindowsBridge.Present)
            {
                Say(Localizer.Format("#LOC_Fishbowl_Test_RWMissing"));
                return;
            }
            int glass = RealWindowsBridge.CycleGlass();
            string key = glass == RealWindowsBridge.Hole ? "#LOC_Fishbowl_Test_RWGlass_Hole"
                : glass == RealWindowsBridge.NoSunGlint ? "#LOC_Fishbowl_Test_RWGlass_NoGlint"
                : "#LOC_Fishbowl_Test_RWGlass_AsIs";
            Say(Localizer.Format("#LOC_Fishbowl_Test_RWGlass", Localizer.Format(key)));
        }

        // Steps through: the map with its outline softened, with one sample, not used.
        // Each press starts a few seconds of frame timing, for the log
        private void CycleRealWindowsMap()
        {
            if (!RealWindowsBridge.Present)
            {
                Say(Localizer.Format("#LOC_Fishbowl_Test_RWMissing"));
                return;
            }

            string state, key;
            if (!GlassConfig.RealWindowsMask)
            {
                GlassConfig.RealWindowsMask = true;
                GlassConfig.RealWindowsMaskFeather = feather;
                state = "soft outline (feather " + feather + " px)";
                key = "#LOC_Fishbowl_Test_RWMap_Soft";
            }
            else if (GlassConfig.RealWindowsMaskFeather > 0f)
            {
                feather = GlassConfig.RealWindowsMaskFeather;
                GlassConfig.RealWindowsMaskFeather = 0f;
                state = "one sample";
                key = "#LOC_Fishbowl_Test_RWMap_OneSample";
            }
            else
            {
                GlassConfig.RealWindowsMask = false;
                state = "off";
                key = "#LOC_Fishbowl_Test_RWMap_Off";
            }
            Log.Info("Real Windows window map set to " + state);
            Say(Localizer.Format("#LOC_Fishbowl_Test_RWMap", Localizer.Format(key)));

            timedState = state;
            timedSince = Time.realtimeSinceStartup;
            timedFrames = 0;
        }

        // The average frame time over the seconds after the window map key
        private void TimeFrames()
        {
            if (timedState == null)
                return;
            timedFrames++;
            float elapsed = Time.realtimeSinceStartup - timedSince;
            if (elapsed < TimingWindow)
                return;
            Log.Info("Frame time with Real Windows window map " + timedState + ": "
                + (elapsed * 1000f / timedFrames).ToString("0.000") + " ms average over " + timedFrames
                + " frames (" + (timedFrames / elapsed).ToString("0.0") + " FPS)");
            timedState = null;
        }

        // Over a part with an interior: its lights off, or back as they were. Anywhere
        // else: every loaded interior's lights go to the log
        private void InteriorLights()
        {
            Part part = Mouse.HoveredPart;
            if (part == null)
            {
                int count = 0;
                List<Vessel> vessels = FlightGlobals.VesselsLoaded;
                for (int v = 0; v < vessels.Count; v++)
                {
                    List<Part> parts = vessels[v].parts;
                    for (int p = 0; p < parts.Count; p++)
                    {
                        if (parts[p].internalModel == null)
                            continue;
                        Census(parts[p]);
                        count++;
                    }
                }
                LogSurroundings();
                Say(Localizer.Format("#LOC_Fishbowl_Test_Census", count.ToString()));
                return;
            }

            InternalModel interior = part.internalModel;
            string title = part.partInfo != null ? part.partInfo.title : part.name;
            if (interior == null)
            {
                Log.Info("Interior lights: " + part.name + " has no interior loaded");
                Say(Localizer.Format("#LOC_Fishbowl_Test_NoInterior", title));
                return;
            }

            if (dimmed.TryGetValue(interior, out List<SavedLight> saved))
            {
                Restore(saved);
                dimmed.Remove(interior);
                Log.Info("Interior lights: " + part.name + " restored");
                Say(Localizer.Format("#LOC_Fishbowl_Test_LightsOn", title));
            }
            else
            {
                Census(part);
                saved = new List<SavedLight>();
                foreach (Light light in interior.GetComponentsInChildren<Light>(true))
                {
                    saved.Add(new SavedLight { Light = light, Enabled = light.enabled });
                    light.enabled = false;
                }
                dimmed[interior] = saved;
                Log.Info("Interior lights: " + part.name + " switched off (" + saved.Count + " light(s))");
                Say(Localizer.Format("#LOC_Fishbowl_Test_LightsOff", title, saved.Count.ToString()));
            }
            LogSurroundings();
            RealWindowsBridge.RequestRedraw();
        }

        private static void Restore(List<SavedLight> saved)
        {
            for (int i = 0; i < saved.Count; i++)
                if (saved[i].Light != null)
                    saved[i].Light.enabled = saved[i].Enabled;
        }

        // One line per light of the part's interior
        private static void Census(Part part)
        {
            InternalModel interior = part.internalModel;
            Light[] lights = interior.GetComponentsInChildren<Light>(true);
            var text = new StringBuilder();
            text.Append("Interior lights: ").Append(part.name).Append(" (interior '").Append(interior.internalName)
                .Append("'): ").Append(lights.Length).Append(" light(s)");
            foreach (Light light in lights)
            {
                InternalProp prop = light.GetComponentInParent<InternalProp>();
                text.Append("\n  ").Append(PathBelow(light.transform, interior.transform))
                    .Append(" | ").Append(light.type)
                    .Append(" | colour ").Append(light.color)
                    .Append(" | intensity ").Append(light.intensity.ToString("0.###"))
                    .Append(" | range ").Append(light.range.ToString("0.##"))
                    .Append(" | ").Append(light.enabled && light.gameObject.activeInHierarchy ? "on" : "off")
                    .Append(" | shadows ").Append(light.shadows)
                    .Append(" | ").Append(prop != null ? "prop '" + prop.propName + "'" : "model");
            }
            Log.Info(text.ToString());
        }

        private static string PathBelow(Transform transform, Transform root)
        {
            string path = transform.name;
            for (Transform parent = transform.parent; parent != null && parent != root; parent = parent.parent)
                path = parent.name + "/" + path;
            return path;
        }

        // What else lights an interior: the IVA's copy of the sun and the ambient light
        private static void LogSurroundings()
        {
            IVASun ivaSun = FindObjectOfType<IVASun>();
            Light sun = ivaSun != null ? ivaSun.GetComponent<Light>() : null;
            Log.Info("Interior lights: IVA sun " + (sun != null
                    ? "intensity " + sun.intensity.ToString("0.###") + ", colour " + sun.color + (sun.enabled ? "" : ", off")
                    : "not found")
                + "; ambient " + RenderSettings.ambientLight + " (mode " + RenderSettings.ambientMode + ")");
        }
    }
}
