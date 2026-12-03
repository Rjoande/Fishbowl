using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fishbowl
{
    // One window renderer and the material that draws the outer face of its glass
    internal sealed class OverEntry
    {
        public Part Part;
        public Renderer Renderer;
        public int SubMesh;
        public Material Material;
    }

    // Draws Fishbowl/GlassOver on every window in view from a command buffer on the
    // flight camera, once the opaque scene is finished. A material on the part would
    // do the same from the transparent queue, but Real Windows stops cutting its
    // see-through holes in a hull whose renderer carries a transparent material.
    // BeforeForwardAlpha comes after AfterForwardOpaque, where Real Windows composites
    // its interiors: the glass ends up over them.
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    internal class GlassOverPass : MonoBehaviour
    {
        private const CameraEvent Event = CameraEvent.BeforeForwardAlpha;
        private const float ReportInterval = 5f;

        private static readonly int SunDirId = Shader.PropertyToID("_FishbowlSunDir");
        private static readonly int SunColorId = Shader.PropertyToID("_FishbowlSunColor");
        private static readonly int SunLitId = Shader.PropertyToID("_SunLit");
        private static readonly int MapId = Shader.PropertyToID("_FishbowlRWMap");
        private static readonly int MapSizeId = Shader.PropertyToID("_FishbowlRWMapSize");
        private static readonly int MapOnId = Shader.PropertyToID("_FishbowlRWMapOn");
        private static readonly int MapFeatherId = Shader.PropertyToID("_FishbowlRWMapFeather");
        private static readonly int MapFlipId = Shader.PropertyToID("_FishbowlRWMapFlip");
        private static readonly int MapToleranceId = Shader.PropertyToID("_FishbowlRWMapTolerance");

        // Share of the distance added to the depth tolerance: a surface seen at a
        // grazing angle changes depth quickly from one pixel to the next
        private const float RelativeTolerance = 0.01f;
        private const int MapUsed = 1, MapSwitchedOff = 2, MapSingleLayer = 3, MapUnreachable = 4, MapNotRendered = 5;

        private static readonly List<OverEntry> entries = new List<OverEntry>();

        private CommandBuffer buffer;
        private Camera attachedTo;
        private int reportedCount = -1;
        private float nextReport;
        private bool mapBound;
        private int reportedMap;
        private float reportedFeather = -1f;
        private float nextMapReport;

        public static void Register(OverEntry entry)
        {
            entries.Add(entry);
        }

        public static void Unregister(OverEntry entry)
        {
            entries.Remove(entry);
        }

        private void Start()
        {
            GlassConfig.EnsureLoaded();
            // Every flight addon is awake by now, Real Windows with its settings read,
            // and nothing has rendered yet: its masks are still to be baked
            RealWindowsBridge.AlignMaskSettings();
            buffer = new CommandBuffer { name = "Fishbowl glass" };
            Camera.onPreCull += OnPreCullAny;
            Camera.onPreRender += OnPreRenderAny;
        }

        private void OnDestroy()
        {
            Camera.onPreCull -= OnPreCullAny;
            Camera.onPreRender -= OnPreRenderAny;
            ReleaseMap();
            Detach();
            if (buffer != null)
                buffer.Release();
            buffer = null;
        }

        private void Detach()
        {
            if (attachedTo != null && buffer != null)
                attachedTo.RemoveCommandBuffer(Event, buffer);
            attachedTo = null;
        }

        // The buffer is rebuilt for every render of the flight camera: which windows
        // are in view changes from frame to frame
        private void OnPreCullAny(Camera camera)
        {
            Camera main = FlightCamera.fetch != null ? FlightCamera.fetch.mainCamera : null;
            if (camera != main || main == null || buffer == null)
                return;

            if (attachedTo != main)
            {
                Detach();
                main.AddCommandBuffer(Event, buffer);
                attachedTo = main;
            }

            buffer.Clear();
            int drawn = 0;
            if (GlassConfig.SplitActive)
            {
                SetSunGlobals();
                // Another mod's buffer may have left its own target bound
                buffer.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                for (int i = 0; i < entries.Count; i++)
                {
                    OverEntry entry = entries[i];
                    Renderer renderer = entry.Renderer;
                    if (renderer == null || entry.Material == null || !renderer.enabled
                        || !renderer.gameObject.activeInHierarchy || !renderer.isVisible)
                        continue;

                    // A planet's shadow: the sunlight stays on, the vessel knows better
                    Vessel vessel = entry.Part != null ? entry.Part.vessel : null;
                    entry.Material.SetFloat(SunLitId, vessel == null || vessel.directSunlight ? 1f : 0f);

                    buffer.DrawRenderer(renderer, entry.Material, entry.SubMesh, 0);
                    buffer.DrawRenderer(renderer, entry.Material, entry.SubMesh, 1);
                    drawn++;
                }
            }
            Report(drawn);
        }

        // Real Windows renders its hull map from its own onPreCull, in an order we do
        // not control: by onPreRender every onPreCull has run, so this is where we
        // learn whether the map belongs to the frame about to be drawn
        private void OnPreRenderAny(Camera camera)
        {
            if (attachedTo == null || camera != attachedTo || !RealWindowsBridge.Present)
                return;

            int state;
            RenderTexture map = null;
            if (!GlassConfig.SplitActive)
                state = MapSingleLayer;
            else if (!GlassConfig.RealWindowsMask)
                state = MapSwitchedOff;
            else if (!RealWindowsBridge.MapReachable)
                state = MapUnreachable;
            else
            {
                map = RealWindowsBridge.HullMap();
                state = map != null ? MapUsed : MapNotRendered;
            }

            float feather = Mathf.Max(GlassConfig.RealWindowsMaskFeather, 0f);
            if (map != null)
            {
                Shader.SetGlobalTexture(MapId, map);
                Shader.SetGlobalVector(MapSizeId, new Vector4(1f / map.width, 1f / map.height, map.width, map.height));
                Shader.SetGlobalFloat(MapFeatherId, feather);
                Shader.SetGlobalFloat(MapFlipId, RealWindowsBridge.MapFlipped ? 1f : 0f);
                Shader.SetGlobalVector(MapToleranceId,
                    new Vector4(Mathf.Max(GlassConfig.RealWindowsMaskTolerance, 0f), RelativeTolerance, 0f, 0f));
                Shader.SetGlobalFloat(MapOnId, 1f);
                mapBound = true;
            }
            else
            {
                ReleaseMap();
            }
            ReportMap(state, map, feather);
        }

        // Nothing of ours keeps pointing at a texture Real Windows may release
        private void ReleaseMap()
        {
            Shader.SetGlobalFloat(MapOnId, 0f);
            if (!mapBound)
                return;
            Shader.SetGlobalTexture(MapId, Texture2D.blackTexture);
            mapBound = false;
        }

        // One line when the use of Real Windows' map changes, at most every few seconds
        private void ReportMap(int state, RenderTexture map, float feather)
        {
            if ((state == reportedMap && (state != MapUsed || feather == reportedFeather)) || Time.unscaledTime < nextMapReport)
                return;
            reportedMap = state;
            reportedFeather = feather;
            nextMapReport = Time.unscaledTime + ReportInterval;
            string text;
            switch (state)
            {
                case MapUsed:
                    text = "in use (" + map.width + "x" + map.height + ", "
                        + (feather > 0f ? "feather " + feather + " px" : "one sample") + ")";
                    break;
                case MapSwitchedOff:
                    text = "not used: switched off (realWindowsMask)";
                    break;
                case MapSingleLayer:
                    text = "not used: no outer glass pass (single layer or mask debug)";
                    break;
                case MapUnreachable:
                    text = "not used: not reachable in this Real Windows version";
                    break;
                default:
                    text = "not used: Real Windows drew nothing this frame";
                    break;
            }
            Log.Info("Real Windows window map " + text);
        }

        private static void SetSunGlobals()
        {
            Light sun = Sun.Instance != null ? Sun.Instance.sunLight : null;
            Vector3 towardsSun = sun != null ? -sun.transform.forward : Vector3.up;
            Color colour = sun != null && sun.isActiveAndEnabled ? sun.color * sun.intensity : Color.black;
            Shader.SetGlobalVector(SunDirId, towardsSun);
            Shader.SetGlobalColor(SunColorId, colour);
        }

        // One line when the number of windows drawn changes, at most every few seconds
        private void Report(int drawn)
        {
            if (drawn == reportedCount || Time.unscaledTime < nextReport)
                return;
            reportedCount = drawn;
            nextReport = Time.unscaledTime + ReportInterval;
            Log.Info("Glass over pass: " + drawn + " window renderer(s) drawn of " + entries.Count
                + " (layers " + (GlassConfig.Split ? "split" : "single") + ")");
        }
    }
}
