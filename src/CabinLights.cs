using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// Lights the cabins ShineFix shows through the windows: one lamp for every
    /// light of the interior, with or without crew aboard.
    /// </summary>
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public sealed class CabinLights : MonoBehaviour
    {
        private const float ScanInterval = 0.5f;
        private const float ReportInterval = 10f;

        // What is left when asked to save: see Saving.
        private const int SavedShadows = 8;
        private const int SavedLamps = 8;

        private static int saving;

        /// <summary>
        /// How much of the cost of the cabin lamps to give up, 0 to 4, for a mod that
        /// watches the frame rate: 0 nothing; 1 coarse shadows; 2 shadows only for
        /// the eight lamps nearest the camera; 3 no shadows for the lamps given to
        /// the parts themselves, and eight lamps lit at most; 4 no lamps, the windows
        /// glow as they do from afar. Back to 0 when the flight scene ends; the
        /// saving key of FISHBOWL_CABIN_LIGHTS sets the least it can be.
        /// </summary>
        public static int Saving
        {
            get => saving;
            set => saving = Mathf.Clamp(value, 0, 4);
        }

        private readonly Dictionary<Part, Cabin> cabins = new Dictionary<Part, Cabin>();
        private readonly HashSet<Part> seen = new HashSet<Part>();
        private readonly List<Cabin> order = new List<Cabin>();
        private readonly List<Part> gone = new List<Part>();
        private readonly Stopwatch watch = new Stopwatch();

        private LightSettings settings;
        private float nextScan;
        private float nextReport;
        private int frames;
        private int litLamps;

        private void Start()
        {
            settings = LightSettings.Load();
            if (!settings.enabled)
            {
                enabled = false;
                return;
            }
            if (settings.shadows && QualitySettings.shadows == ShadowQuality.Disable)
            {
                UnityEngine.Debug.LogWarning("[Fishbowl] Shadows are off in the graphics settings: cabin lamps will light nearby parts through the hull.");
            }
            nextReport = Time.unscaledTime + ReportInterval;
        }

        private void LateUpdate()
        {
            if (settings.log)
            {
                watch.Start();
            }

            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + ScanInterval;
                Scan();
            }

            Camera camera = FlightCamera.fetch == null ? null : FlightCamera.fetch.mainCamera;
            bool exterior = camera != null && !MapView.MapIsEnabled && ExteriorView();
            Vector3 eye = camera == null ? Vector3.zero : camera.transform.position;

            int level = Mathf.Max(saving, settings.saving);
            int lamps = level < 3 ? settings.maxLamps : settings.maxLamps > 0 ? Mathf.Min(settings.maxLamps, SavedLamps) : SavedLamps;
            int shadows = level >= 2 ? SavedShadows : int.MaxValue;
            int lit = 0;
            if (lamps > 0 || level >= 2)
            {
                // Nearest cabins first, so the lamps and the shadows left out are
                // the far ones.
                order.Clear();
                foreach (Cabin cabin in cabins.Values)
                {
                    cabin.Measure(eye);
                    order.Add(cabin);
                }
                order.Sort((a, b) => a.Distance.CompareTo(b.Distance));
                int budget = lamps > 0 ? lamps : int.MaxValue;
                foreach (Cabin cabin in order)
                {
                    int count = cabin.Update(exterior, budget, level, ref shadows);
                    if (budget != int.MaxValue)
                    {
                        budget -= count;
                    }
                    lit += count;
                }
            }
            else
            {
                foreach (Cabin cabin in cabins.Values)
                {
                    cabin.Measure(eye);
                    lit += cabin.Update(exterior, int.MaxValue, level, ref shadows);
                }
            }

            if (settings.log)
            {
                watch.Stop();
                frames++;
                litLamps = lit;
                if (Time.unscaledTime >= nextReport)
                {
                    double microseconds = watch.Elapsed.TotalMilliseconds * 1000.0 / Mathf.Max(1, frames);
                    UnityEngine.Debug.Log("[Fishbowl] Cabin lights: " + cabins.Count + " cabins, " + litLamps + " lamps lit, " + Glowing() + " glowing, " + microseconds.ToString("F1") + " us per frame");
                    watch.Reset();
                    frames = 0;
                    nextReport = Time.unscaledTime + ReportInterval;
                }
            }
        }

        private int Glowing()
        {
            int count = 0;
            foreach (Cabin cabin in cabins.Values)
            {
                if (cabin.Glowing)
                {
                    count++;
                }
            }
            return count;
        }

        private static bool ExteriorView()
        {
            if (CameraManager.Instance == null)
            {
                return true;
            }
            CameraManager.CameraMode mode = CameraManager.Instance.currentCameraMode;
            return mode == CameraManager.CameraMode.Flight || mode == CameraManager.CameraMode.External;
        }

        // Picks up the crewed parts of loaded vessels and drops the ones gone.
        private void Scan()
        {
            foreach (KeyValuePair<Part, Cabin> pair in cabins)
            {
                Part part = pair.Key;
                if (part == null || part.vessel == null || !part.vessel.loaded)
                {
                    gone.Add(part);
                }
            }
            foreach (Part part in gone)
            {
                cabins[part].Dispose();
                cabins.Remove(part);
                seen.Remove(part);
            }
            gone.Clear();
            seen.RemoveWhere(part => part == null);

            List<Vessel> vessels = FlightGlobals.VesselsLoaded;
            for (int i = 0; i < vessels.Count; i++)
            {
                List<Part> parts = vessels[i].parts;
                for (int j = 0; j < parts.Count; j++)
                {
                    Part part = parts[j];
                    if (part == null || part.CrewCapacity <= 0 || !seen.Add(part))
                    {
                        continue;
                    }
                    if (Cabin.InteriorName(part) != null)
                    {
                        cabins.Add(part, new Cabin(part, settings));
                    }
                }
            }
        }

        private void OnDestroy()
        {
            saving = 0;
            foreach (Cabin cabin in cabins.Values)
            {
                cabin.Dispose();
            }
            cabins.Clear();
        }
    }
}
