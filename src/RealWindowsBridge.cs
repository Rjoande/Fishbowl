using System;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace Fishbowl
{
    // The little Fishbowl needs from Real Windows, reached by reflection so that the
    // mod is neither required nor referenced: its public glass settings (statics it
    // hands to its composite every frame), the public request to redraw its cached
    // interiors, the two public settings that shape its window masks, and the map
    // of hull and windows it renders for the flight camera (private: read only, and
    // done without whenever a version of it names things differently).
    internal static class RealWindowsBridge
    {
        public const int AsIs = 0, NoSunGlint = 1, Hole = 2;

        private const string AssemblyName = "RealWindows";
        private const float SearchInterval = 2f;
        private static readonly string[] GlassFields = { "transmission", "glassReflection", "glassDirt", "glassSpecular" };
        // Its interiors and nothing else: no reflection, no dirt, no sun glint of its own
        private static readonly float[] HoleValues = { 1f, 0f, 0f, 0f };
        // The lightmap level that counts as lit and how far a window region may spread
        // over paint of its own colour, with the values Real Windows ships
        private static readonly string[] MaskFields = { "lightThreshold", "growLimit" };
        private static readonly float[] MaskDefaults = { 0.5f, 0.75f };

        private static bool searched;
        private static Assembly assembly;
        private static FieldInfo[] fields;
        private static float[] original;
        private static MethodInfo requestRedraw;
        private static FieldInfo[] maskFields;
        private static bool maskSettingsDone;

        private static Type flightType;
        private static FieldInfo pipelineField;
        private static FieldInfo mapField;
        private static FieldInfo renderedField;
        private static FieldInfo flipField;
        private static Func<object, bool> renderedGetter;
        // Its flight addon and render pipeline in this scene, looked up again in the next
        private static UnityEngine.Object flight;
        private static object pipeline;
        private static float nextSearch;

        public static int Glass { get; private set; }

        // True when its settings ask for its textures to be sampled upside down
        public static bool MapFlipped { get; private set; }

        public static bool MapReachable
        {
            get
            {
                Find();
                return pipelineField != null && mapField != null && renderedField != null;
            }
        }

        public static bool Present
        {
            get
            {
                Find();
                return assembly != null;
            }
        }

        private static void Find()
        {
            if (searched)
                return;
            searched = true;

            foreach (Assembly candidate in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (candidate.GetName().Name == AssemblyName)
                {
                    assembly = candidate;
                    break;
                }
            }
            if (assembly == null)
            {
                Log.Info("Real Windows not found");
                return;
            }

            Type settings = assembly.GetType("RealWindows.RWSettings");
            fields = new FieldInfo[GlassFields.Length];
            int found = 0;
            for (int i = 0; i < GlassFields.Length; i++)
            {
                FieldInfo field = settings != null
                    ? settings.GetField(GlassFields[i], BindingFlags.Public | BindingFlags.Static)
                    : null;
                if (field != null && field.FieldType == typeof(float))
                {
                    fields[i] = field;
                    found++;
                }
            }

            Type api = assembly.GetType("RealWindows.RealWindowsApi");
            requestRedraw = api != null
                ? api.GetMethod("RequestRedraw", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null)
                : null;

            maskFields = new FieldInfo[MaskFields.Length];
            int maskFound = 0;
            for (int i = 0; i < MaskFields.Length; i++)
            {
                maskFields[i] = FloatField(settings, MaskFields[i]);
                if (maskFields[i] != null)
                    maskFound++;
            }

            FindMap(settings);

            Log.Info("Real Windows " + assembly.GetName().Version + " found: " + found + " of " + GlassFields.Length
                + " glass settings reachable, redraw request " + (requestRedraw != null ? "reachable" : "missing")
                + ", " + maskFound + " of " + MaskFields.Length + " mask settings reachable, window map "
                + (pipelineField != null && mapField != null && renderedField != null ? "reachable" : "not reachable"));
        }

        private static FieldInfo FloatField(Type settings, string name)
        {
            FieldInfo field = settings != null ? settings.GetField(name, BindingFlags.Public | BindingFlags.Static) : null;
            return field != null && field.FieldType == typeof(float) ? field : null;
        }

        // The private fields that lead to its hull map; any of them missing or of
        // another type and the map is left alone
        private static void FindMap(Type settings)
        {
            const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            flightType = assembly.GetType("RealWindows.RealWindowsFlight");
            Type pipelineType = assembly.GetType("RealWindows.PortalPipeline");
            if (flightType == null || pipelineType == null || !typeof(MonoBehaviour).IsAssignableFrom(flightType))
                return;

            FieldInfo toPipeline = flightType.GetField("pipeline", Instance);
            FieldInfo map = pipelineType.GetField("idRT", Instance);
            FieldInfo rendered = pipelineType.GetField("renderedThisFrame", Instance);
            if (toPipeline == null || toPipeline.FieldType != pipelineType
                || map == null || map.FieldType != typeof(RenderTexture)
                || rendered == null || rendered.FieldType != typeof(bool))
                return;

            pipelineField = toPipeline;
            mapField = map;
            renderedField = rendered;
            flipField = FloatField(settings, "flipY");
            renderedGetter = BoolGetter(rendered);
        }

        // Read every frame: a compiled getter does not box the value as FieldInfo does
        private static Func<object, bool> BoolGetter(FieldInfo field)
        {
            try
            {
                ParameterExpression target = Expression.Parameter(typeof(object), "target");
                return Expression.Lambda<Func<object, bool>>(
                    Expression.Field(Expression.Convert(target, field.DeclaringType), field), target).Compile();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool Rendered(object target)
        {
            if (renderedGetter != null)
            {
                try
                {
                    return renderedGetter(target);
                }
                catch (Exception e)
                {
                    renderedGetter = null;
                    Log.Warning("Real Windows: compiled field getter failed (" + e.GetType().Name + "), using reflection");
                }
            }
            return (bool)renderedField.GetValue(target);
        }

        // Its map of the hulls in view, as rendered for the frame the flight camera is
        // about to draw: R part id, G eye depth, B 2 on a window it trusts, A 4 on real
        // transparent glass. Null when there is none for this frame: the texture then
        // still holds an older one
        public static RenderTexture HullMap()
        {
            Find();
            if (pipelineField == null || mapField == null || renderedField == null)
                return null;

            if (flight == null)
            {
                pipeline = null;
                if (Time.unscaledTime < nextSearch)
                    return null;
                nextSearch = Time.unscaledTime + SearchInterval;
                flight = UnityEngine.Object.FindObjectOfType(flightType);
                if (flight == null)
                    return null;
                MapFlipped = flipField != null && (float)flipField.GetValue(null) > 0.5f;
            }
            if (pipeline == null)
            {
                pipeline = pipelineField.GetValue(flight);
                if (pipeline == null)
                    return null;
            }

            if (!Rendered(pipeline))
                return null;
            RenderTexture map = mapField.GetValue(pipeline) as RenderTexture;
            return map != null && map.IsCreated() ? map : null;
        }

        // Real Windows bakes each window mask the first time it sees the part and keeps
        // it for the whole game: the two settings are moved once, before the first
        // flight renders, and never put back. A value its player changed is left alone.
        public static void AlignMaskSettings()
        {
            Find();
            if (assembly == null || maskSettingsDone)
                return;
            // Also when switched off: switching it on later would mix masks baked either way
            maskSettingsDone = true;
            if (!GlassConfig.RealWindowsMaskSettings)
            {
                Log.Info("Real Windows mask settings left as they are (realWindowsMaskSettings = false)");
                return;
            }

            float[] wanted = { GlassConfig.RealWindowsLightThreshold, GlassConfig.RealWindowsGrowLimit };
            string report = "";
            for (int i = 0; i < MaskFields.Length; i++)
            {
                string line;
                if (maskFields[i] == null)
                {
                    line = MaskFields[i] + " missing";
                }
                else
                {
                    float current = (float)maskFields[i].GetValue(null);
                    if (Mathf.Abs(current - MaskDefaults[i]) > 0.0001f)
                    {
                        line = MaskFields[i] + " " + current + " kept (not its default " + MaskDefaults[i] + ")";
                    }
                    else
                    {
                        maskFields[i].SetValue(null, wanted[i]);
                        line = MaskFields[i] + " " + current + " -> " + wanted[i];
                    }
                }
                report += (report.Length > 0 ? ", " : "") + line;
            }
            Log.Info("Real Windows mask settings: " + report);
        }

        // Steps through: its glass as configured, without its sun glint, interiors only
        public static int CycleGlass()
        {
            SetGlass((Glass + 1) % 3);
            return Glass;
        }

        public static void SetGlass(int glass)
        {
            Find();
            if (assembly == null)
                return;

            if (original == null)
            {
                original = new float[fields.Length];
                for (int i = 0; i < fields.Length; i++)
                    original[i] = fields[i] != null ? (float)fields[i].GetValue(null) : 0f;
            }

            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i] == null)
                    continue;
                float value = original[i];
                if (glass == Hole)
                    value = HoleValues[i];
                else if (glass == NoSunGlint && GlassFields[i] == "glassSpecular")
                    value = 0f;
                fields[i].SetValue(null, value);
            }
            Glass = glass;

            string values = "";
            for (int i = 0; i < fields.Length; i++)
                if (fields[i] != null)
                    values += (values.Length > 0 ? ", " : "") + GlassFields[i] + " " + fields[i].GetValue(null);
            Log.Info("Real Windows glass set to " + (glass == Hole ? "hole" : glass == NoSunGlint ? "no sun glint" : "as is")
                + " (" + values + ")");
        }

        // Puts its settings back as they were read
        public static void RestoreGlass()
        {
            if (original != null && Glass != AsIs)
                SetGlass(AsIs);
        }

        // Its cabin walls and props are cached between redraws: ask for a fresh image
        public static void RequestRedraw()
        {
            Find();
            if (requestRedraw == null)
                return;
            try
            {
                requestRedraw.Invoke(null, null);
            }
            catch (Exception e)
            {
                Log.Warning("Real Windows redraw request failed: " + e.Message);
            }
        }
    }
}
