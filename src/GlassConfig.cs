using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Fishbowl
{
    internal sealed class GlassTint
    {
        public string Name;
        public Color Color = new Color(0.5f, 0.5f, 0.5f);

        public static GlassTint Parse(ConfigNode node)
        {
            var tint = new GlassTint { Name = node.GetValue("name") };
            GlassConfig.ReadColor(node, "color", ref tint.Color);
            return tint;
        }
    }

    // How a kind of glass behaves physically; the tint goes on top
    internal sealed class GlassProfile
    {
        private static readonly int BodyColorId = Shader.PropertyToID("_BodyColor");
        private static readonly int F0Id = Shader.PropertyToID("_F0");
        private static readonly int FresnelPowerId = Shader.PropertyToID("_FresnelPower");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int ReflectionStrengthId = Shader.PropertyToID("_ReflectionStrength");
        private static readonly int ReflectionTintId = Shader.PropertyToID("_ReflectionTint");
        private static readonly int SunStrengthId = Shader.PropertyToID("_SunStrength");
        private static readonly int CabinLightColorId = Shader.PropertyToID("_CabinLightColor");
        private static readonly int CabinLightIntensityId = Shader.PropertyToID("_CabinLightIntensity");
        private static readonly int CabinLightTintId = Shader.PropertyToID("_CabinLightTint");

        public string Name;
        public Color BodyColor = new Color(0.02f, 0.022f, 0.026f);
        public float F0 = 0.1f;
        public float FresnelPower = 5f;
        public float Smoothness = 0.95f;
        public float ReflectionStrength = 1f;
        public float ReflectionTint = 0.7f;
        public float SunStrength = 1f;
        public Color CabinLightColor = new Color(1f, 0.85f, 0.65f);
        public float CabinLightIntensity = 1f;
        public float CabinLightTint = 0.5f;

        public static GlassProfile Parse(ConfigNode node)
        {
            var profile = new GlassProfile { Name = node.GetValue("name") };
            GlassConfig.ReadColor(node, "bodyColor", ref profile.BodyColor);
            node.TryGetValue("f0", ref profile.F0);
            node.TryGetValue("fresnelPower", ref profile.FresnelPower);
            node.TryGetValue("smoothness", ref profile.Smoothness);
            node.TryGetValue("reflectionStrength", ref profile.ReflectionStrength);
            node.TryGetValue("reflectionTint", ref profile.ReflectionTint);
            node.TryGetValue("sunStrength", ref profile.SunStrength);
            GlassConfig.ReadColor(node, "cabinLightColor", ref profile.CabinLightColor);
            node.TryGetValue("cabinLightIntensity", ref profile.CabinLightIntensity);
            node.TryGetValue("cabinLightTint", ref profile.CabinLightTint);
            return profile;
        }

        public void Apply(Material material)
        {
            material.SetColor(BodyColorId, BodyColor);
            material.SetFloat(F0Id, F0);
            material.SetFloat(FresnelPowerId, FresnelPower);
            material.SetFloat(SmoothnessId, Smoothness);
            material.SetFloat(ReflectionStrengthId, ReflectionStrength);
            material.SetFloat(ReflectionTintId, ReflectionTint);
            material.SetFloat(SunStrengthId, SunStrength);
            material.SetColor(CabinLightColorId, CabinLightColor);
            material.SetFloat(CabinLightIntensityId, CabinLightIntensity);
            material.SetFloat(CabinLightTintId, CabinLightTint);
        }
    }

    // Fishbowl.cfg: global settings, tint presets and glass profiles
    internal static class GlassConfig
    {
        private const string SettingsNode = "FISHBOWL_SETTINGS";
        private const string TintNode = "FISHBOWL_TINT";
        private const string ProfileNode = "FISHBOWL_PROFILE";

        private static readonly Dictionary<string, GlassTint> tints = new Dictionary<string, GlassTint>();
        private static readonly Dictionary<string, GlassProfile> profiles = new Dictionary<string, GlassProfile>();
        private static bool loaded;

        public static string DefaultProfile = "capsule";
        public static string DefaultTint = "smoke";
        public static float MaskLow = 0.6f;
        public static float MaskHigh = 0.85f;
        public static bool HotReload;
        public static bool MaskDebug;
        public static bool ShadowDebug;
        public static bool EditorSynthetic;
        public static Color EnvSky = new Color(0.45f, 0.65f, 1f);
        public static Color EnvHorizon = new Color(0.85f, 0.88f, 0.92f);
        public static Color EnvGround = new Color(0.18f, 0.18f, 0.14f);
        public static Color EnvSpace = Color.black;
        public static Color EnvPlanet = new Color(0.35f, 0.5f, 0.7f);

        // Raised after every reload so live overlays can refresh their materials
        public static event Action Changed;

        public static string FilePath =>
            Path.Combine(KSPUtil.ApplicationRootPath, "GameData", "Fishbowl", "Fishbowl.cfg");

        public static string OverlayShaderName => MaskDebug ? "Fishbowl/MaskDebug" : "Fishbowl/Glass";

        // First load: the ModuleManager-patched nodes held by the game database
        public static void EnsureLoaded()
        {
            if (loaded)
                return;
            loaded = true;
            Parse(GameDatabase.Instance.GetConfigNodes(SettingsNode),
                GameDatabase.Instance.GetConfigNodes(TintNode),
                GameDatabase.Instance.GetConfigNodes(ProfileNode));
            Log.Info("Loaded settings: " + Describe());
        }

        // Hot reload: the file as it is on disk now
        public static void ReloadFromFile()
        {
            ConfigNode root = ConfigNode.Load(FilePath);
            if (root == null)
            {
                Log.Warning("Could not read " + FilePath + ", settings unchanged");
                return;
            }
            loaded = true;
            Parse(root.GetNodes(SettingsNode), root.GetNodes(TintNode), root.GetNodes(ProfileNode));
            Log.Info("Reloaded " + FilePath + ": " + Describe());
            Changed?.Invoke();
        }

        public static GlassProfile Profile(string name)
        {
            if (!string.IsNullOrEmpty(name) && profiles.TryGetValue(name, out GlassProfile profile))
                return profile;
            if (profiles.TryGetValue(DefaultProfile, out profile))
                return profile;
            return new GlassProfile { Name = "built-in" };
        }

        public static GlassTint Tint(string name)
        {
            if (!string.IsNullOrEmpty(name) && tints.TryGetValue(name, out GlassTint tint))
                return tint;
            if (tints.TryGetValue(DefaultTint, out tint))
                return tint;
            return new GlassTint { Name = "built-in" };
        }

        private static void Parse(ConfigNode[] settingsNodes, ConfigNode[] tintNodes, ConfigNode[] profileNodes)
        {
            // Later nodes win, field by field
            foreach (ConfigNode node in settingsNodes)
            {
                node.TryGetValue("profile", ref DefaultProfile);
                node.TryGetValue("tint", ref DefaultTint);
                node.TryGetValue("maskLow", ref MaskLow);
                node.TryGetValue("maskHigh", ref MaskHigh);
                node.TryGetValue("hotReload", ref HotReload);
                node.TryGetValue("maskDebug", ref MaskDebug);
                node.TryGetValue("shadowDebug", ref ShadowDebug);
                string editorEnvironment = null;
                if (node.TryGetValue("editorEnvironment", ref editorEnvironment))
                    EditorSynthetic = editorEnvironment.Trim().Equals("synthetic", StringComparison.OrdinalIgnoreCase);
                ReadColor(node, "envSky", ref EnvSky);
                ReadColor(node, "envHorizon", ref EnvHorizon);
                ReadColor(node, "envGround", ref EnvGround);
                ReadColor(node, "envSpace", ref EnvSpace);
                ReadColor(node, "envPlanet", ref EnvPlanet);
            }

            tints.Clear();
            foreach (ConfigNode node in tintNodes)
            {
                GlassTint tint = GlassTint.Parse(node);
                if (string.IsNullOrEmpty(tint.Name))
                    Log.Warning(TintNode + " without a name ignored");
                else
                    tints[tint.Name] = tint;
            }

            profiles.Clear();
            foreach (ConfigNode node in profileNodes)
            {
                GlassProfile profile = GlassProfile.Parse(node);
                if (string.IsNullOrEmpty(profile.Name))
                    Log.Warning(ProfileNode + " without a name ignored");
                else
                    profiles[profile.Name] = profile;
            }

            if (!profiles.ContainsKey(DefaultProfile))
                Log.Warning("Default profile '" + DefaultProfile + "' not defined, using built-in values");
            if (!tints.ContainsKey(DefaultTint))
                Log.Warning("Default tint '" + DefaultTint + "' not defined, using neutral grey");
        }

        public static void ReadColor(ConfigNode node, string key, ref Color color)
        {
            string text = node.GetValue(key);
            if (string.IsNullOrEmpty(text))
                return;
            string[] parts = text.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || parts.Length > 4)
            {
                Log.Warning("'" + key + " = " + text + "' is not an 'r, g, b' colour, ignored");
                return;
            }
            color = ConfigNode.ParseColor(text);
        }

        private static string Describe()
        {
            return "profile '" + DefaultProfile + "', tint '" + DefaultTint + "', "
                + profiles.Count + " profile(s), " + tints.Count + " tint(s), hot reload "
                + (HotReload ? "on" : "off") + (MaskDebug ? ", mask debug" : "") + (ShadowDebug ? ", shadow debug" : "")
                + ", editor environment " + (EditorSynthetic ? "synthetic" : "unity");
        }
    }

    // Lives for the whole game: sets the environment globals every frame and
    // watches Fishbowl.cfg for changes when hot reload is on
    [KSPAddon(KSPAddon.Startup.MainMenu, true)]
    internal class GlassRuntime : MonoBehaviour
    {
        private const float PollInterval = 1f;
        // Kerbin sea-level air density: full sky colour from here down
        private const double SeaLevelDensity = 1.225;

        private static readonly int EnvSyntheticId = Shader.PropertyToID("_FishbowlEnvSynthetic");
        private static readonly int UpId = Shader.PropertyToID("_FishbowlUp");
        private static readonly int HorizonDipId = Shader.PropertyToID("_FishbowlHorizonDip");
        private static readonly int SkyColorId = Shader.PropertyToID("_FishbowlSkyColor");
        private static readonly int HorizonColorId = Shader.PropertyToID("_FishbowlHorizonColor");
        private static readonly int GroundColorId = Shader.PropertyToID("_FishbowlGroundColor");

        private DateTime lastWrite;
        private float nextPoll;

        private void Start()
        {
            DontDestroyOnLoad(this);
            GlassConfig.EnsureLoaded();
            lastWrite = WriteTime();
        }

        private void Update()
        {
            if (GlassConfig.HotReload && Time.realtimeSinceStartup >= nextPoll)
            {
                nextPoll = Time.realtimeSinceStartup + PollInterval;
                DateTime write = WriteTime();
                if (write != lastWrite)
                {
                    lastWrite = write;
                    GlassConfig.ReloadFromFile();
                }
            }
            SetEnvironmentGlobals();
        }

        private static DateTime WriteTime()
        {
            try
            {
                return File.GetLastWriteTimeUtc(GlassConfig.FilePath);
            }
            catch (Exception)
            {
                return DateTime.MinValue;
            }
        }

        private static void SetEnvironmentGlobals()
        {
            bool synthetic;
            Vector3 up = Vector3.up;
            float atmosphere = 1f;
            float horizonDip = 0f;

            if (HighLogic.LoadedSceneIsFlight)
            {
                // The stock reflection probe only exists when its refresh setting is on
                synthetic = GameSettings.REFLECTION_PROBE_REFRESH_MODE == 0;
                Vessel vessel = FlightGlobals.ActiveVessel;
                if (vessel != null && vessel.mainBody != null)
                {
                    up = ((Vector3)(vessel.CoMD - vessel.mainBody.position)).normalized;
                    atmosphere = Mathf.Sqrt(Mathf.Clamp01((float)(vessel.atmDensity / SeaLevelDensity)));
                    // The planet's limb sits below the horizontal by acos(R / (R + altitude)),
                    // the same angle KSP's Sun uses to fade the sunlight at night
                    double radius = vessel.mainBody.Radius;
                    double ratio = radius / (radius + Math.Max(vessel.altitude, 0.0));
                    horizonDip = (float)Math.Sqrt(Math.Max(0.0, 1.0 - ratio * ratio));
                }
            }
            else
            {
                synthetic = GlassConfig.EditorSynthetic;
            }

            Shader.SetGlobalFloat(EnvSyntheticId, synthetic ? 1f : 0f);
            Shader.SetGlobalVector(UpId, up);
            Shader.SetGlobalFloat(HorizonDipId, horizonDip);
            Shader.SetGlobalColor(SkyColorId, Color.Lerp(GlassConfig.EnvSpace, GlassConfig.EnvSky, atmosphere));
            Shader.SetGlobalColor(HorizonColorId, Color.Lerp(GlassConfig.EnvSpace, GlassConfig.EnvHorizon, atmosphere));
            // Thinning air: the ground below becomes the planet as seen from orbit
            Shader.SetGlobalColor(GroundColorId, Color.Lerp(GlassConfig.EnvPlanet, GlassConfig.EnvGround, atmosphere));
        }
    }
}
