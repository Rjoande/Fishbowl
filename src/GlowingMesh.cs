using System.Collections.Generic;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// A mesh of the part that glows by its own texture while the lights of the part
    /// are on, whatever the windows do: the tubes under the dome of a greenhouse. The
    /// curves of the light module are flat for every mesh, so its colour is set here.
    /// </summary>
    internal sealed class GlowingMesh
    {
        private static readonly int EmissiveColor = Shader.PropertyToID("_EmissiveColor");

        private readonly List<Renderer> renderers = new List<Renderer>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private readonly Color color;
        private bool dark = true;

        /// <summary>The glowing mesh a part is given, if any and if its model has it.</summary>
        internal static GlowingMesh For(Part part, LightSettings settings)
        {
            LightSettings.GlowMesh rule = settings.PartGlowMesh(part.partInfo.name);
            if (rule == null)
            {
                return null;
            }
            GlowingMesh mesh = new GlowingMesh(rule.color);
            foreach (Renderer renderer in part.FindModelComponents<Renderer>())
            {
                if (renderer.name == rule.renderer)
                {
                    mesh.renderers.Add(renderer);
                }
            }
            if (settings.log)
            {
                Debug.Log("[Fishbowl] Cabin lights: " + part.partInfo.name + ", " + mesh.renderers.Count + " glowing meshes " + rule.renderer);
            }
            return mesh.renderers.Count > 0 ? mesh : null;
        }

        private GlowingMesh(Color color)
        {
            this.color = color;
        }

        /// <summary>
        /// Glows as far as the lights are on. Set again on every frame while lit: the
        /// game writes the same block of each renderer whenever the part warms up.
        /// </summary>
        internal void Update(float level)
        {
            if (level <= 0f && dark)
            {
                return;
            }
            dark = level <= 0f;
            Color now = color * Mathf.Clamp01(level);
            now.a = 1f;
            for (int i = 0; i < renderers.Count; i++)
            {
                if (renderers[i] == null)
                {
                    continue;
                }
                renderers[i].GetPropertyBlock(block);
                block.SetColor(EmissiveColor, now);
                renderers[i].SetPropertyBlock(block);
            }
        }
    }
}
