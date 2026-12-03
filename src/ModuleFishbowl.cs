using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Fishbowl
{
    // Adds the window overlay material to the renderers lit by the part's cabin lights.
    // The mask is the cabin-light emissive texture of the material underneath.
    public class ModuleFishbowl : PartModule
    {
        private const string ShaderPrefix = "Fishbowl/";
        private const string CabinLightProperty = "_EmissiveColor";

        private static readonly int EmissiveId = Shader.PropertyToID("_Emissive");
        private static readonly int MaskLowId = Shader.PropertyToID("_MaskLow");
        private static readonly int MaskHighId = Shader.PropertyToID("_MaskHigh");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int ShadowDebugId = Shader.PropertyToID("_ShadowDebug");
        private static readonly int SplitId = Shader.PropertyToID("_Split");

        // Each part type is described in the log once, not once per instance
        private static readonly HashSet<string> reportedParts = new HashSet<string>();

        private readonly List<Material> overlays = new List<Material>();
        private readonly List<Renderer> overlaidRenderers = new List<Renderer>();
        // Flight only: the outer face of the glass, drawn by GlassOverPass
        private readonly List<OverEntry> overEntries = new List<OverEntry>();

        public override void OnStart(StartState state)
        {
            if (!HighLogic.LoadedSceneIsFlight && !HighLogic.LoadedSceneIsEditor)
                return;

            GlassConfig.EnsureLoaded();
            Shader shader = ShaderLibrary.Get(GlassConfig.OverlayShaderName);
            if (shader == null)
                return;

            bool report = reportedParts.Add(part.partInfo?.name ?? part.name);
            var notes = new List<string>();

            Shader overShader = HighLogic.LoadedSceneIsFlight ? ShaderLibrary.Get(GlassConfig.OverShaderName) : null;
            if (HighLogic.LoadedSceneIsFlight && overShader == null)
                notes.Add("shader '" + GlassConfig.OverShaderName + "' missing: single layer only");

            HashSet<Renderer> lightRenderers = FindModuleLightRenderers();
            foreach (Renderer renderer in FindCabinLightRenderers())
            {
                if (lightRenderers.Contains(renderer))
                {
                    notes.Add("'" + renderer.name + "' skipped: also a ModuleLight renderer");
                    continue;
                }
                notes.Add(AddOverlay(renderer, shader, overShader));
            }

            if (overlays.Count > 0)
                GlassConfig.Changed += OnConfigChanged;

            if (report)
            {
                string name = part.partInfo?.name ?? part.name;
                if (notes.Count == 0)
                    Log.Info(name + ": no cabin-light renderer, no overlay");
                else
                    Log.Info(name + ":\n  " + string.Join("\n  ", notes));
            }
        }

        private void OnDestroy()
        {
            GlassConfig.Changed -= OnConfigChanged;

            foreach (OverEntry entry in overEntries)
            {
                GlassOverPass.Unregister(entry);
                if (entry.Material != null)
                    Destroy(entry.Material);
            }
            overEntries.Clear();

            // The renderer may hold a copy of our material if another module instanced
            // renderer.materials after us: destroy whatever overlay it carries now
            foreach (Renderer renderer in overlaidRenderers)
            {
                if (renderer == null)
                    continue;
                foreach (Material material in renderer.sharedMaterials)
                    if (IsOverlay(material) && !overlays.Contains(material))
                        Destroy(material);
            }
            foreach (Material material in overlays)
                if (material != null)
                    Destroy(material);
            overlays.Clear();
            overlaidRenderers.Clear();
        }

        // Hot reload of Fishbowl.cfg: new values, and the debug shader swapped in or out
        private void OnConfigChanged()
        {
            Shader shader = ShaderLibrary.Get(GlassConfig.OverlayShaderName);
            foreach (Material overlay in overlays)
            {
                if (overlay == null)
                    continue;
                if (shader != null && overlay.shader != shader)
                    overlay.shader = shader;
                ApplyConfig(overlay, overEntries.Count > 0);
            }
            foreach (OverEntry entry in overEntries)
                if (entry.Material != null)
                    ApplyConfig(entry.Material, false);
        }

        // hasOver: this part's glass has its outer face drawn by GlassOverPass, so the
        // overlay keeps to the body whenever that pass is running
        private static void ApplyConfig(Material overlay, bool hasOver)
        {
            overlay.SetFloat(MaskLowId, GlassConfig.MaskLow);
            overlay.SetFloat(MaskHighId, GlassConfig.MaskHigh);
            overlay.SetColor(TintId, GlassConfig.Tint(null).Color);
            overlay.SetFloat(ShadowDebugId, GlassConfig.ShadowDebug ? 1f : 0f);
            overlay.SetFloat(SplitId, hasOver && GlassConfig.SplitActive ? 1f : 0f);
            GlassConfig.Profile(null).Apply(overlay);
        }

        // Mirrors ModuleColorChanger.Start: every model renderer, then its
        // excludedRenderer / includedRenderer / materialsNames filters
        private IEnumerable<Renderer> FindCabinLightRenderers()
        {
            var result = new List<Renderer>();
            foreach (ModuleColorChanger changer in part.FindModulesImplementing<ModuleColorChanger>())
            {
                if (changer.shaderProperty != CabinLightProperty)
                    continue;

                List<Renderer> renderers = part.FindModelComponents<Renderer>();
                if (changer.excludedRenderers.Count > 0)
                    renderers.RemoveAll(r => changer.excludedRenderers.Contains(r.name));
                else if (changer.includedRenderers.Count > 0)
                    renderers.RemoveAll(r => !changer.includedRenderers.Contains(r.name));

                if (changer.useMaterialsList)
                {
                    string[] names = changer.materialsNames.Split(',');
                    renderers.RemoveAll(r => !r.sharedMaterials.Any(m => m != null && names.Any(n => m.name.Contains(n))));
                }

                foreach (Renderer renderer in renderers)
                    if ((renderer is MeshRenderer || renderer is SkinnedMeshRenderer) && !result.Contains(renderer))
                        result.Add(renderer);
            }
            return result;
        }

        // Mirrors ModuleLight: the named light mesh renderer, or else the part's first renderer
        private HashSet<Renderer> FindModuleLightRenderers()
        {
            var result = new HashSet<Renderer>();
            foreach (ModuleLight light in part.FindModulesImplementing<ModuleLight>())
            {
                Renderer renderer = null;
                if (!string.IsNullOrEmpty(light.lightMeshRendererName))
                    renderer = part.FindModelComponent<MeshRenderer>(light.lightMeshRendererName);
                if (renderer == null)
                {
                    Renderer[] all = part.GetPartRenderers();
                    if (all.Length > 0)
                        renderer = all[0];
                }
                if (renderer != null)
                    result.Add(renderer);
            }
            return result;
        }

        // Returns a one-line description of what was done, for the log
        private string AddOverlay(Renderer renderer, Shader shader, Shader overShader)
        {
            // A part copied in the editor carries the original's overlay: drop it, ours is made fresh
            List<Material> materials = renderer.sharedMaterials.Where(m => !IsOverlay(m)).ToList();

            Mesh mesh = renderer is SkinnedMeshRenderer skinned
                ? skinned.sharedMesh
                : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            int subMeshes = mesh != null ? mesh.subMeshCount : 1;

            // An extra material is drawn over the last submesh only, so the
            // masked material must be the one on that submesh
            int target = materials.Count - 1;
            string where = "'" + renderer.name + "' (" + subMeshes + " submesh, " + materials.Count + " material)";
            if (materials.Count != subMeshes)
            {
                renderer.sharedMaterials = materials.ToArray();
                return where + " skipped: material and submesh counts differ";
            }

            Material source = materials[target];
            Texture mask = source != null && source.HasProperty(EmissiveId) ? source.GetTexture(EmissiveId) : null;
            if (mask == null)
            {
                int other = materials.FindIndex(m => m != null && m.HasProperty(EmissiveId) && m.GetTexture(EmissiveId) != null);
                renderer.sharedMaterials = materials.ToArray();
                return other >= 0
                    ? where + " skipped: emissive on submesh " + other + ", not on the last one"
                    : where + " skipped: no _Emissive texture";
            }

            var overlay = new Material(shader) { name = "Fishbowl overlay (" + source.name + ")" };
            overlay.SetTexture(EmissiveId, mask);
            overlay.SetTextureScale(EmissiveId, source.GetTextureScale(EmissiveId));
            overlay.SetTextureOffset(EmissiveId, source.GetTextureOffset(EmissiveId));
            ApplyConfig(overlay, overShader != null);

            if (overShader != null)
            {
                var over = new Material(overShader) { name = "Fishbowl glass (" + source.name + ")" };
                over.SetTexture(EmissiveId, mask);
                over.SetTextureScale(EmissiveId, source.GetTextureScale(EmissiveId));
                over.SetTextureOffset(EmissiveId, source.GetTextureOffset(EmissiveId));
                ApplyConfig(over, false);
                // The extra material is drawn over the last submesh: the same one goes to the pass
                var entry = new OverEntry { Part = part, Renderer = renderer, SubMesh = target, Material = over };
                overEntries.Add(entry);
                GlassOverPass.Register(entry);
            }

            materials.Add(overlay);
            renderer.sharedMaterials = materials.ToArray();
            overlays.Add(overlay);
            overlaidRenderers.Add(renderer);

            return where + " overlaid: material '" + source.name + "', shader '" + source.shader.name
                + "', mask '" + mask.name + "' scale " + source.GetTextureScale(EmissiveId)
                + " offset " + source.GetTextureOffset(EmissiveId);
        }

        private static bool IsOverlay(Material material)
        {
            return material != null && material.shader != null && material.shader.name.StartsWith(ShaderPrefix);
        }
    }
}
