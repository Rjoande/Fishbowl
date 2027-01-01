using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fishbowl
{
    /// <summary>
    /// The lamps of one crewed part: a copy of each light of its interior, placed
    /// in the cabin ShineFix draws behind the windows, and those given to the part
    /// itself.
    /// </summary>
    internal sealed class Cabin
    {
        // The panes of one gate on this part, and how open it was last set. One that
        // opens with the distance has no animation.
        private sealed class Gate
        {
            internal LightSettings.GlowGate rule;
            internal ModuleAnimateGeneric animation;
            internal readonly List<Material> panes = new List<Material>();
            // The same windows in the hull's own material, drawn where the pane is not.
            internal readonly List<Material> hulls = new List<Material>();
            internal float applied = -1f;
        }

        private sealed class Lamp
        {
            internal Light source;
            // A lamp of the part itself: it copies no light and takes no tuning.
            internal bool fixture;
            // The other lights of the interior this lamp stands for, once merged.
            internal List<Light> merged;
            // While merging: the lamp this one is folded into, and where that one ends up.
            internal Lamp owner;
            internal Vector3 middle;
            internal int members;
            internal float reach;
            // What a merged lamp is dimmed by, to light the seats as its lamps did.
            internal float gain = 1f;
            internal Light proxy;
            internal bool shadowed;
            // Never casts shadows, by its FISHBOWL_PART_LAMP.
            internal bool shadowless;
            internal bool on;
            internal float intensity;
            internal Color color;
            internal bool tinted;
            internal float appliedIntensity = -1f;
            internal Color appliedColor;
        }

        // A light of the living interior dimmed here: by how much, and what it was
        // left at, to tell when a prop has set it since.
        private struct Dimmed
        {
            internal float factor;
            internal float value;
        }

        private const float GlassCheckInterval = 2f;
        private const float FarReadInterval = 0.5f;

        // A lamp found outside the hull is brought this far inside it, in metres.
        private const float HullMargin = 0.2f;
        private const float HullStep = 0.05f;

        // Reach of the lamp given to interiors without any, in metres: some carry
        // scenery around them, which says nothing of the size of the cabin.
        private const float FallbackRange = 5f;

        // What ShineFix's glass shader needs to glow: a texture to glow with, and
        // the switches that let it through at the strength of ShineFix's own menu.
        private const string GlassShader = "ShineFix/Glass";
        private const string GlassPane = "ShineFixGlass ";

        // Where the cabin is not drawn ShineFix puts the pane away and the hull draws
        // the window again, in this shader: it glows by the same rule, less the scale.
        private const string HullShader = "ShineFix/DeferredHull";

        // Colours less saturated than this glow as white does: warm whites are white.
        private const float WhiteSaturation = 0.25f;

        // ShineFix takes a hull's glow for switched off below a half when it makes
        // its materials again: a hull dimmed here stays above that.
        private const float HullGlowFloor = 0.55f;
        private static readonly int UseEmissive = Shader.PropertyToID("_UseEmissive");
        private static readonly int Emissive = Shader.PropertyToID("_Emissive");
        private static readonly int EmissionScale = Shader.PropertyToID("_WindowEmissionScale");
        private static readonly int EmissionControl = Shader.PropertyToID("_WindowEmissionControl");
        private static readonly int WholeGlass = Shader.PropertyToID("_WholeGlass");
        private static readonly int GlassMask = Shader.PropertyToID("_GlassMask");
        private static readonly int MaskFromAlpha = Shader.PropertyToID("_MaskFromAlpha");

        // ShineFix stands the interior in the part with this turn.
        private static readonly Quaternion InteriorTurn = Quaternion.Euler(90f, 0f, 180f);

        private static readonly List<Renderer> rendererBuffer = new List<Renderer>();
        private static readonly List<Material> materialBuffer = new List<Material>();
        private static readonly List<Material> hullMaterialBuffer = new List<Material>();
        private static readonly List<Collider> hullBuffer = new List<Collider>();
        private static readonly List<Lamp> lampBuffer = new List<Lamp>();
        private static readonly List<Lamp> keptBuffer = new List<Lamp>();
        private static Vector3 sortEye;
        private static readonly Comparison<Lamp> NearestFirst = (a, b) =>
            (a.proxy.transform.position - sortEye).sqrMagnitude.CompareTo((b.proxy.transform.position - sortEye).sqrMagnitude);

        private readonly Part part;
        private readonly LightSettings settings;
        private readonly List<Lamp> lamps = new List<Lamp>();
        private readonly PartSwitch control;
        private readonly List<Renderer> twoSided = new List<Renderer>();
        private readonly Matrix4x4 correction = Matrix4x4.identity;
        private LightSettings.LampTuning tuning;
        private string builtInterior;
        private Vector3 eye;
        private readonly List<Gate> gates = new List<Gate>();
        private readonly Dictionary<Light, Dimmed> dimmed = new Dictionary<Light, Dimmed>();
        private InternalModel dimmedModel;

        private InternalModel model;
        private bool built;
        private bool live;
        private bool glass;
        private float nextGlassCheck;
        private bool lit;
        private InteriorLink link;
        private int fixtures;
        private int fixtureShadows;
        private float nextFarRead;
        private Color glow = Color.black;
        private bool gatedGlow;
        private bool coarse;

        // A light of the part's model with its own switch, and the materials of the
        // mesh whose glow it paints: the pane up close, the hull from afar.
        private readonly ModelLight partLight;
        private Material lightPane;
        private Material lightHull;

        private readonly GlowingMesh fittings;
        private InternalModel cleared;

        internal float Distance { get; private set; }

        internal bool Glowing => (glow.maxColorComponent > 0f || gatedGlow) && Level() > 0f;

        internal Cabin(Part part, LightSettings settings)
        {
            this.part = part;
            this.settings = settings;
            control = new PartSwitch(part);
            correction = InteriorCorrection(part);
            tuning = settings.Tuning(part.partInfo.name, InteriorName(part));
            partLight = ModelLight.For(part, settings);
            fittings = GlowingMesh.For(part, settings);
            foreach (LightSettings.GlowGate rule in settings.Gates(part.partInfo.name))
            {
                if (rule.distance)
                {
                    // Windows that glow by the curves of the light module are dimmed there.
                    if (!control.CanGlow)
                    {
                        gates.Add(new Gate { rule = rule });
                    }
                    continue;
                }
                foreach (PartModule module in part.Modules)
                {
                    if (module is ModuleAnimateGeneric animation && animation.animationName == rule.animation)
                    {
                        gates.Add(new Gate { rule = rule, animation = animation });
                        break;
                    }
                }
            }
        }

        internal static string InteriorName(Part part)
        {
            AvailablePart info = part.partInfo;
            if (info == null || info.internalConfig == null)
            {
                return null;
            }
            string name = info.internalConfig.GetValue("name");
            return string.IsNullOrEmpty(name) ? null : name;
        }

        internal void Measure(Vector3 eye)
        {
            this.eye = eye;
            Distance = part == null ? float.MaxValue : Vector3.Distance(part.transform.position, eye);
        }

        /// <summary>
        /// Brings the lamps up to date and returns how many are lit, at most
        /// <paramref name="budget"/>. <paramref name="saving"/> is how much of their
        /// cost to give up (CabinLights.Saving), <paramref name="shadows"/> how many
        /// lamps may still cast shadows over the whole scene.
        /// </summary>
        internal int Update(bool exterior, int budget, int saving, ref int shadows)
        {
            if (part == null)
            {
                return 0;
            }

            InternalModel current = part.internalModel;
            Follow(current);
            HideMeshes(current);
            fittings?.Update(Level());

            // How much of the cabin ShineFix shows: all of it up close, then less and
            // less, as its windows turn opaque.
            // Looked for far away too: the panes have to be ready to glow there.
            if (Time.unscaledTime >= nextGlassCheck)
            {
                nextGlassCheck = Time.unscaledTime + GlassCheckInterval + UnityEngine.Random.Range(0f, 0.5f);
                glass = FindGlass();
                // Reviva can give the part another interior while no one is aboard.
                if (built && !live && InteriorName(part) != builtInterior)
                {
                    built = false;
                }
            }
            float near = 0f;
            if (Distance < settings.distance && saving < CabinLights.MaxSaving)
            {
                if (glass)
                {
                    float t = Mathf.InverseLerp(settings.distance * 0.8f, settings.distance, Distance);
                    near = 1f - t * t * (3f - 2f * t);
                }
            }
            UpdateGates(1f - near);
            UpdateGlow(current, 1f - near);

            float fade = exterior && budget > 0 ? near : 0f;
            if (fade <= 0f)
            {
                SetLit(false);
                return 0;
            }

            Prepare(current);
            if (coarse != saving >= 1)
            {
                coarse = saving >= 1;
                for (int i = 0; i < lamps.Count; i++)
                {
                    Detail(lamps[i].proxy);
                }
            }
            float level = Level() * fade * settings.intensity;
            float tuned = level * tuning.intensity;
            int count = 0;
            for (int i = 0; i < lamps.Count; i++)
            {
                Lamp lamp = lamps[i];
                if (live && lamp.source != null)
                {
                    Read(lamp);
                }
                float intensity = lamp.on && count < budget ? lamp.intensity * (lamp.fixture ? level : tuned) : 0f;
                if (intensity <= 0f)
                {
                    if (lamp.proxy.enabled)
                    {
                        lamp.proxy.enabled = false;
                    }
                    continue;
                }
                if (intensity != lamp.appliedIntensity)
                {
                    lamp.proxy.intensity = lamp.appliedIntensity = intensity;
                }
                if (lamp.color != lamp.appliedColor)
                {
                    lamp.proxy.color = lamp.appliedColor = lamp.color;
                }
                if (!lamp.proxy.enabled)
                {
                    lamp.proxy.enabled = true;
                }
                count++;
            }
            SetLit(count > 0);
            if (count > 0)
            {
                ShareShadows(ref shadows);
            }
            return count;
        }

        internal void Dispose()
        {
            link?.Release();
            link = null;
            partLight?.Dispose();
            fittings?.Update(0f);
            SetLit(false);
            ClearLamps();
        }

        // Leaves out of a living interior the meshes that would shut a window ShineFix
        // opens in the hull. The game switches renderers on and off as it shows the
        // interior, so they are kept from drawing in another way.
        private void HideMeshes(InternalModel current)
        {
            if (current == cleared)
            {
                return;
            }
            cleared = current;
            HashSet<string> names = current == null ? null : settings.HiddenMeshes(current.internalName);
            if (names == null)
            {
                return;
            }
            int hidden = 0;
            foreach (Renderer renderer in current.GetComponentsInChildren<Renderer>(true))
            {
                if (names.Contains(renderer.name))
                {
                    renderer.forceRenderingOff = true;
                    hidden++;
                }
            }
            if (settings.log)
            {
                Debug.Log("[Fishbowl] Cabin lights: " + part.partInfo.name + ", " + hidden + " meshes of " + current.internalName + " not drawn");
            }
        }

        // In a cabin crowded with lamps only the nearest to the camera cast shadows:
        // each costs six views of the scene. The others stay lit, so no section of a
        // long cabin goes dark. The lamps of the part are counted apart, by its own
        // limit: they fill spaces of their own, and must not take the shadows from a
        // lamp of the interior, whose light would then pass the walls between.
        private void ShareShadows(ref int shadows)
        {
            if (!settings.shadows)
            {
                return;
            }
            int granted = ShareShadows(false, Mathf.Min(settings.shadowLamps > 0 ? settings.shadowLamps : int.MaxValue, shadows));
            if (shadows != int.MaxValue)
            {
                shadows -= granted;
            }
            if (fixtures > 0)
            {
                int own = Mathf.Min(fixtureShadows > 0 ? fixtureShadows : int.MaxValue, shadows);
                granted = ShareShadows(true, own);
                if (shadows != int.MaxValue)
                {
                    shadows -= granted;
                }
            }
        }

        // Gives shadows to the lit lamps of one kind, the nearest to the camera
        // first, up to limit, and tells how many got them.
        private int ShareShadows(bool fixture, int limit)
        {
            lampBuffer.Clear();
            for (int i = 0; i < lamps.Count; i++)
            {
                if (lamps[i].proxy.enabled && lamps[i].fixture == fixture && !lamps[i].shadowless)
                {
                    lampBuffer.Add(lamps[i]);
                }
            }
            bool all = lampBuffer.Count <= limit;
            if (!all)
            {
                sortEye = eye;
                lampBuffer.Sort(NearestFirst);
            }
            int granted = 0;
            for (int i = 0; i < lampBuffer.Count; i++)
            {
                Lamp lamp = lampBuffer[i];
                bool wanted = all || i < limit;
                if (wanted)
                {
                    granted++;
                }
                if (lamp.shadowed != wanted)
                {
                    lamp.shadowed = wanted;
                    lamp.proxy.shadows = !wanted ? LightShadows.None : settings.softShadows ? LightShadows.Soft : LightShadows.Hard;
                }
            }
            lampBuffer.Clear();
            return granted;
        }

        // How fine the shadows of a lamp are: as the settings say, or the coarsest
        // when asked to save.
        private void Detail(Light light)
        {
            if (light == null || !settings.shadows)
            {
                return;
            }
            if (coarse)
            {
                light.shadowCustomResolution = -1;
                light.shadowResolution = LightShadowResolution.Low;
            }
            else
            {
                light.shadowResolution = LightShadowResolution.FromQualitySettings;
                light.shadowCustomResolution = settings.shadowResolution > 0 ? settings.shadowResolution : -1;
            }
        }

        private void Prepare(InternalModel current)
        {
            if (!built || (current != null) != live || (live && current != model))
            {
                Rebuild(current);
            }
        }

        // Ties the lights of the IVA view to the part's light control, if it has one.
        private void Follow(InternalModel current)
        {
            if (!settings.interiorView || control.Count == 0)
            {
                return;
            }
            if (link != null && !link.Follows(current))
            {
                link.Release();
                link = null;
            }
            if (current == null)
            {
                return;
            }
            if (link == null)
            {
                link = new InteriorLink(current, control);
            }
            if (link.Update() && settings.log)
            {
                Debug.Log("[Fishbowl] Cabin lights: " + part.partInfo.name + ", " + link.Describe());
            }
        }

        // A pane that an animation moves away from the cabin glows less and less as
        // it goes: the visor of AirplanePlus's Droopnose Cockpit, down in the nose.
        // One that glows by the part's own doing, as where the lights animation of
        // Bluedog's Dona-LK217 lights its windows with the lenses of its spotlights,
        // glows only where the cabin is not drawn, as much as the other windows do.
        private void UpdateGates(float far)
        {
            gatedGlow = false;
            for (int i = 0; i < gates.Count; i++)
            {
                Gate gate = gates[i];
                float open;
                float hull;
                if (gate.rule.distance)
                {
                    float top = Mathf.Clamp01(settings.glow * tuning.glow);
                    open = far * top;
                    // The hull draws what is not window up close, at its full glow, and
                    // the windows far away, where it takes over from the pane.
                    hull = Mathf.Max(HullGlowFloor, 1f - far * (1f - top));
                    gatedGlow |= open > 0f && (gate.panes.Count > 0 || gate.hulls.Count > 0);
                }
                else
                {
                    open = hull = 1f - Mathf.InverseLerp(gate.rule.lit, gate.rule.dark, gate.animation.GetScalar);
                }
                if (Mathf.Abs(open - gate.applied) < 0.01f)
                {
                    continue;
                }
                gate.applied = open;
                for (int j = 0; j < gate.panes.Count; j++)
                {
                    if (gate.panes[j] != null)
                    {
                        gate.panes[j].SetFloat(EmissionScale, open);
                    }
                }
                // The hull's shader has no such scale: its emissive switch does it.
                for (int j = 0; j < gate.hulls.Count; j++)
                {
                    if (gate.hulls[j] != null)
                    {
                        gate.hulls[j].SetFloat(UseEmissive, hull);
                    }
                }
            }
        }

        // Where the cabin is not drawn the windows glow instead, in the colour of its
        // lamps and dimmed as they are.
        private void UpdateGlow(InternalModel current, float far)
        {
            if (partLight != null)
            {
                // Windows and lens glow by a texture painted for them, each by its
                // own switch: the curves of the light module stay flat.
                float level = Level();
                glow = control.CanGlow && settings.glow > 0f && far > 0f && level > 0f ? FarColor(current, far) * level : Color.black;
                partLight.Update(glow, control, lightHull != null);
                return;
            }
            if (!control.CanGlow || settings.glow <= 0f)
            {
                return;
            }
            Color wanted = Color.black;
            if (far > 0f)
            {
                if (Level() <= 0f)
                {
                    // Nothing shows: keep the colour for the next time.
                    return;
                }
                wanted = FarColor(current, far);
            }
            if (Mathf.Abs(wanted.r - glow.r) + Mathf.Abs(wanted.g - glow.g) + Mathf.Abs(wanted.b - glow.b) < 0.005f
                && (wanted.maxColorComponent > 0f || glow.maxColorComponent <= 0f))
            {
                return;
            }
            glow = wanted;
            control.Glow(wanted);
        }

        // The colour of the cabin lamps as the windows show it where the cabin is
        // not drawn.
        private Color FarColor(InternalModel current, float far)
        {
            Prepare(current);
            if (live && Time.unscaledTime >= nextFarRead)
            {
                nextFarRead = Time.unscaledTime + FarReadInterval;
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i].source != null)
                    {
                        Read(lamps[i]);
                    }
                }
            }
            return LampColor() * (far * settings.glow * tuning.glow);
        }

        // The mix of the lit lamps, as bright as the knobs of the cabin are set. A
        // part with lamps of its own glows by those alone: they light what its
        // windows show.
        private Color LampColor()
        {
            Color sum = Color.black;
            for (int i = 0; i < lamps.Count; i++)
            {
                Lamp lamp = lamps[i];
                if (lamp.on && lamp.fixture == (fixtures > 0))
                {
                    sum += lamp.color * (lamp.intensity * lamp.proxy.range);
                }
            }
            float top = sum.maxColorComponent;
            if (top <= 0f)
            {
                return Color.black;
            }
            // A saturated colour looks brighter than white at the same peak.
            float lowest = Mathf.Min(sum.r, Mathf.Min(sum.g, sum.b));
            float tamed = Mathf.Lerp(1f, settings.coloredGlow, Mathf.InverseLerp(WhiteSaturation, settings.coloredSaturation, (top - lowest) / top));
            return sum * (tamed * (link == null ? 1f : link.Brightness) / top);
        }

        // The state of a light of the interior, as its props left it. One that only
        // follows the part is read as its author left it: Level fades it.
        private void Read(Lamp lamp)
        {
            lamp.on = IsOn(lamp.source);
            lamp.intensity = lamp.on ? Native(lamp.source) : 0f;
            if (lamp.merged != null)
            {
                // A lamp that stands for several shines as all of them that are lit.
                for (int i = 0; i < lamp.merged.Count; i++)
                {
                    Light other = lamp.merged[i];
                    if (other != null && IsOn(other))
                    {
                        lamp.on = true;
                        lamp.intensity += Native(other);
                    }
                }
                lamp.intensity *= lamp.gain;
            }
            lamp.color = lamp.tinted ? tuning.color.Value : lamp.source.color;
        }

        // How bright the author made a light of the interior: what it shines at now,
        // less the dimming given here. One a prop has set since is the prop's again.
        private float Native(Light source)
        {
            if (dimmed.TryGetValue(source, out Dimmed mark) && mark.factor != 1f)
            {
                if (Mathf.Approximately(source.intensity, mark.value))
                {
                    return source.intensity / mark.factor;
                }
                dimmed[source] = new Dimmed { factor = 1f, value = source.intensity };
            }
            return source.intensity;
        }

        // The cabin as its crew sees it is lit by the interior's own lights: they are
        // dimmed once, those inside a prop left alone as its own display.
        private void DimInside(Light source)
        {
            if (dimmed.ContainsKey(source) || InteriorLink.InProp(source.transform))
            {
                return;
            }
            if (tuning.interiorIntensity != 1f)
            {
                source.intensity *= tuning.interiorIntensity;
            }
            dimmed.Add(source, new Dimmed { factor = tuning.interiorIntensity, value = source.intensity });
        }

        private bool IsOn(Light source)
        {
            bool native = false;
            bool free = link != null && link.IsFree(source, out native);
            return (free ? native : source.enabled) && ActiveBelow(source.transform, model.transform);
        }

        // A class colour is for plain lamps: white ones, and the usual warm white.
        // A lamp its author gave a colour of its own keeps it.
        private static bool IsPlain(Color color)
        {
            float top = color.maxColorComponent;
            float lowest = Mathf.Min(color.r, Mathf.Min(color.g, color.b));
            return top - lowest <= 0.06f || (color.r >= color.g && color.g >= color.b && color.b >= 0.68f);
        }

        // How far the part's own light control is switched on, 0 to 1.
        private float Level()
        {
            return control.Count > 0 ? control.Level() : settings.litWithoutControl ? 1f : 0f;
        }

        private static bool ActiveBelow(Transform transform, Transform root)
        {
            while (transform != null && transform != root)
            {
                if (!transform.gameObject.activeSelf)
                {
                    return false;
                }
                transform = transform.parent;
            }
            return true;
        }

        // ShineFix shifts some interiors to fit their windows; the lamps follow.
        private static Matrix4x4 InteriorCorrection(Part part)
        {
            Matrix4x4 result = Matrix4x4.identity;
            foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("SHINEFIX_INTERIOR_PROFILE"))
            {
                if ((node.GetValue("part") ?? "").Replace('_', '.') != part.partInfo.name)
                {
                    continue;
                }
                Vector3 position = node.HasValue("position") ? ConfigNode.ParseVector3(node.GetValue("position")) : Vector3.zero;
                Vector3 rotation = node.HasValue("rotation") ? ConfigNode.ParseVector3(node.GetValue("rotation")) : Vector3.zero;
                Vector3 scale = node.HasValue("scale") ? ConfigNode.ParseVector3(node.GetValue("scale")) : Vector3.one;
                result = Matrix4x4.TRS(position, Quaternion.Euler(rotation), scale);
            }
            return result;
        }

        // A window ShineFix has taken over shows in the shader of the part's model.
        // Its panes glow with the cabin-light texture of the part; one without any,
        // as the visor of AirplanePlus's Droopnose Cockpit, is given plain white.
        private bool FindGlass()
        {
            Transform root = part.transform.Find("model");
            if (root == null)
            {
                return false;
            }
            root.GetComponentsInChildren(true, rendererBuffer);
            bool found = false;
            bool light = control.CanGlow && settings.glow > 0f;
            for (int i = 0; i < gates.Count; i++)
            {
                gates[i].panes.Clear();
                gates[i].hulls.Clear();
            }
            lightPane = null;
            lightHull = null;
            string painted = partLight?.Renderer;
            for (int i = 0; i < rendererBuffer.Count; i++)
            {
                if (found && !light && gates.Count == 0 && painted == null)
                {
                    break;
                }
                Gate gate = GateOf(rendererBuffer[i].name);
                bool lens = painted != null && Named(rendererBuffer[i].name, painted);
                rendererBuffer[i].GetSharedMaterials(materialBuffer);
                for (int j = 0; j < materialBuffer.Count; j++)
                {
                    Material material = materialBuffer[j];
                    if (material == null || material.shader == null || !material.shader.name.StartsWith("ShineFix/", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    found = true;
                    if (lens)
                    {
                        // The mesh with the lamp: pane and hull glow by the texture
                        // painted for it, which says where and in what colour.
                        if (material.shader.name == GlassShader)
                        {
                            lightPane = material;
                            Dress(material);
                            material.SetFloat(EmissionScale, 1f);
                            lightHull = HullOf(rendererBuffer[i], j);
                            if (lightHull != null)
                            {
                                Dress(lightHull);
                            }
                        }
                        continue;
                    }
                    if (light && material.shader.name == GlassShader && material.HasProperty(UseEmissive)
                        && material.GetFloat(UseEmissive) < 0.5f)
                    {
                        material.SetTexture(Emissive, Texture2D.whiteTexture);
                        material.SetFloat(UseEmissive, 1f);
                        material.SetFloat(EmissionScale, 1f);
                        material.SetFloat(EmissionControl, 1f);
                    }
                    bool byDistance = gate != null && gate.rule.distance;
                    if (material.shader.name != GlassShader || !(light || byDistance))
                    {
                        continue;
                    }
                    if (gate != null)
                    {
                        gate.panes.Add(material);
                        gate.applied = -1f;
                    }
                    if (byDistance)
                    {
                        // Its glow is the part's own: the hull keeps its texture, and
                        // one ShineFix has left dark stays dark.
                        Material hull = HullOf(rendererBuffer[i], j);
                        if (hull != null && hull.GetFloat(UseEmissive) > 0f)
                        {
                            gate.hulls.Add(hull);
                        }
                    }
                    else if (material.HasProperty(UseEmissive) && material.GetFloat(UseEmissive) >= 0.5f
                        && material.GetTexture(Emissive) == Texture2D.whiteTexture)
                    {
                        LightHull(rendererBuffer[i], j, material, gate);
                    }
                    else if (gate != null)
                    {
                        // ShineFix has made its materials again from those lit here:
                        // pane and hull came back with the glow texture the hull was
                        // given, and the hull has to follow the pane as before.
                        Material hull = HullOf(rendererBuffer[i], j);
                        if (hull != null && hull.GetTexture(Emissive) != null)
                        {
                            gate.hulls.Add(hull);
                            gate.applied = -1f;
                        }
                    }
                }
            }
            rendererBuffer.Clear();
            materialBuffer.Clear();
            return found;
        }

        // Gives a material of the mesh with the lamp the glow texture painted for it.
        private void Dress(Material material)
        {
            if (!material.HasProperty(UseEmissive))
            {
                return;
            }
            if (material.GetTexture(Emissive) != partLight.Glow)
            {
                material.SetTexture(Emissive, partLight.Glow);
            }
            material.SetFloat(UseEmissive, 1f);
        }

        // A pane that glows plain white over a hull that does not is one lit here: far
        // away the hull stands in for it, so it is given the same glow. A window that
        // is a mesh of its own glows whole, one cut out of the hull only inside its mask.
        private void LightHull(Renderer pane, int index, Material glass, Gate gate)
        {
            Material hull = HullOf(pane, index);
            if (hull == null)
            {
                return;
            }
            if (hull.GetFloat(UseEmissive) < 0.5f)
            {
                Texture windows = WindowsOf(glass);
                if (windows == null)
                {
                    return;
                }
                hull.SetTexture(Emissive, windows);
                hull.SetTextureScale(Emissive, Vector2.one);
                hull.SetTextureOffset(Emissive, Vector2.zero);
                if (hull.HasProperty(EmissionControl))
                {
                    hull.SetFloat(EmissionControl, 1f);
                }
                if (gate == null)
                {
                    hull.SetFloat(UseEmissive, 1f);
                }
            }
            if (gate != null)
            {
                gate.hulls.Add(hull);
                gate.applied = -1f;
            }
        }

        // The hull's material under a pane, where ShineFix draws the hull: the pane is
        // a child of the hull's renderer, its materials in the same order.
        private static Material HullOf(Renderer pane, int index)
        {
            Transform parent = pane.transform.parent;
            Renderer source = parent == null || !pane.name.StartsWith(GlassPane, StringComparison.Ordinal) ? null : parent.GetComponent<Renderer>();
            if (source == null)
            {
                return null;
            }
            source.GetSharedMaterials(hullMaterialBuffer);
            Material hull = index < hullMaterialBuffer.Count ? hullMaterialBuffer[index] : null;
            hullMaterialBuffer.Clear();
            return hull == null || hull.shader == null || hull.shader.name != HullShader || !hull.HasProperty(UseEmissive) ? null : hull;
        }

        // What of a hull is window, as a texture to glow with: all of it, or the
        // pane's mask. A mask of one channel would glow red, one read from the alpha
        // of the hull's texture is not a texture of its own: those hulls stay dark.
        private static Texture WindowsOf(Material glass)
        {
            if (glass.HasProperty(WholeGlass) && glass.GetFloat(WholeGlass) > 0.5f)
            {
                return Texture2D.whiteTexture;
            }
            if (!glass.HasProperty(GlassMask) || (glass.HasProperty(MaskFromAlpha) && glass.GetFloat(MaskFromAlpha) > 0.5f))
            {
                return null;
            }
            Texture2D mask = glass.GetTexture(GlassMask) as Texture2D;
            if (mask == null || mask == Texture2D.blackTexture || mask.format == TextureFormat.R8 || mask.format == TextureFormat.Alpha8)
            {
                return null;
            }
            return mask;
        }

        // The gate a renderer belongs to: by its own name, or as the pane ShineFix
        // made of the renderer of that name.
        private Gate GateOf(string renderer)
        {
            for (int i = 0; i < gates.Count; i++)
            {
                if (Named(renderer, gates[i].rule.renderer))
                {
                    return gates[i];
                }
            }
            return null;
        }

        // Whether a renderer is the one of that name, or the pane ShineFix made of it.
        private static bool Named(string renderer, string name)
        {
            return renderer == name || (renderer.Length == GlassPane.Length + name.Length
                && renderer.StartsWith(GlassPane, StringComparison.Ordinal) && renderer.EndsWith(name, StringComparison.Ordinal));
        }

        // Copies the lights of the living interior when the part has one, else of
        // the interior's prefab, which is what ShineFix draws for an empty cabin.
        private void Rebuild(InternalModel current)
        {
            ClearLamps();
            built = true;
            live = current != null;
            // Asked each time: Reviva can give the part another interior.
            string interior = live ? null : InteriorName(part);
            model = live ? current : interior == null ? null : PartLoader.GetInternalPart(interior);
            builtInterior = interior;
            if (model == null)
            {
                AddFixtures();
                return;
            }
            string interiorNow = live && !string.IsNullOrEmpty(model.internalName) ? model.internalName : InteriorName(part);
            tuning = settings.Tuning(part.partInfo.name, interiorNow);
            if (model != dimmedModel)
            {
                dimmed.Clear();
                dimmedModel = model;
            }

            Transform root = model.transform;
            Vector3 scale = root.lossyScale;
            if (!live)
            {
                scale = Vector3.Scale(scale, Override("scaleAll", Vector3.one));
            }
            Matrix4x4 pose = correction * Matrix4x4.TRS(Vector3.zero, InteriorTurn, scale);

            bool bounded = ModelBounds(root, out Bounds bounds);
            Vector3 centre = pose.MultiplyPoint3x4(bounds.center);
            FindHull();
            int moved = 0;

            Light[] lights = model.GetComponentsInChildren<Light>(true);
            foreach (Light source in lights)
            {
                if (source.type != LightType.Point && source.type != LightType.Spot)
                {
                    continue;
                }
                Lamp lamp = AddLamp(pose * PoseInModel(source.transform), source.type, source.range * tuning.range);
                lamp.source = source;
                lamp.proxy.spotAngle = source.spotAngle;
                lamp.proxy.cookie = source.cookie;
                lamp.proxy.cookieSize = source.cookieSize;
                // Lights inside a prop keep their colour: they are its own display.
                lamp.tinted = tuning.color.HasValue && !InteriorLink.InProp(source.transform)
                    && (tuning.repaint || IsPlain(source.color) || source.color == tuning.color.Value);
                if (lamp.tinted && live && settings.interiorView)
                {
                    source.color = tuning.color.Value;
                }
                if (live && settings.interiorView)
                {
                    DimInside(source);
                }
                Read(lamp);
                if (bounded && PullInside(lamp.proxy.transform, centre))
                {
                    moved++;
                }
            }
            hullBuffer.Clear();
            int merged = Merge(pose);

            bool fallback = lamps.Count == 0 && settings.fallbackLamp;
            if (fallback && bounded)
            {
                Lamp lamp = AddLamp(pose * Matrix4x4.Translate(bounds.center), LightType.Point,
                    Mathf.Clamp(bounds.extents.magnitude, 1f, FallbackRange) * tuning.range);
                lamp.on = true;
                lamp.intensity = settings.fallbackIntensity;
                lamp.color = tuning.color ?? settings.fallbackColor;
            }
            int interiorLamps = lamps.Count;
            AddFixtures();

            if (settings.log)
            {
                Debug.Log("[Fishbowl] Cabin lights: " + part.partInfo.name + ", " + interiorLamps + " lamps from the "
                    + (live ? "living interior" : "interior prefab") + (fallback ? " (none of its own)" : "")
                    + (moved > 0 ? " (" + moved + " brought inside the hull)" : "")
                    + (merged > 0 ? " (" + merged + " merged into others)" : "")
                    + (fixtures > 0 ? " and " + fixtures + " of the part" : "")
                    + ", " + control.Count + " light controls; interior " + interiorNow
                    + ", light x" + tuning.intensity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + ", range x" + tuning.range.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + (tuning.interiorIntensity != 1f ? ", inside x" + tuning.interiorIntensity.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "")
                    + (tuning.color.HasValue ? ", colour " + ColorUtility.ToHtmlStringRGB(tuning.color.Value)
                        + (string.IsNullOrEmpty(tuning.cabinClass) ? "" : " of class " + tuning.cabinClass) : ", own colours"));
            }
        }

        // The lamps given to the part itself, where they were set: they are lit
        // whenever the part's lights are on.
        private void AddFixtures()
        {
            List<LightSettings.PartLamp> given = settings.PartLamps(part.partInfo.name);
            for (int i = 0; i < given.Count; i++)
            {
                Lamp lamp = AddLamp(Matrix4x4.Translate(given[i].position), LightType.Point, given[i].range);
                lamp.fixture = true;
                lamp.on = true;
                lamp.intensity = given[i].intensity;
                lamp.color = given[i].color;
                if (!given[i].shadows)
                {
                    lamp.shadowless = true;
                    lamp.shadowed = false;
                    lamp.proxy.shadows = LightShadows.None;
                }
            }
            fixtures = given.Count;
            fixtureShadows = settings.PartShadowLamps(part.partInfo.name);
        }

        // A cabin with a crowd of lamps is as bright with fewer: those of one kind
        // that stand close together become one, in their middle, as bright as all of
        // them. Lamps apart from the rest stay, so no section goes dark. Kinds are
        // told by colour and by the knob that switches them, so each knob keeps its own.
        private int Merge(Matrix4x4 pose)
        {
            if (settings.mergeAbove <= 0 || lamps.Count <= settings.mergeAbove)
            {
                return 0;
            }
            Dictionary<string, string> owners = LampOwners.Of(model);
            float before = SeatLight(pose, false);
            int gone = 0;
            for (int first = 0; first < lamps.Count; first++)
            {
                Lamp head = lamps[first];
                if (!Mergeable(head))
                {
                    continue;
                }
                // The lamps of this kind not looked at yet.
                lampBuffer.Clear();
                for (int i = first; i < lamps.Count; i++)
                {
                    if (Mergeable(lamps[i]) && lamps[i].source.color == head.source.color
                        && Owner(owners, lamps[i].source) == Owner(owners, head.source))
                    {
                        lampBuffer.Add(lamps[i]);
                    }
                }
                if (lampBuffer.Count < 2)
                {
                    continue;
                }

                // Keep the ones farthest from each other, until all the rest are close to one kept.
                keptBuffer.Clear();
                keptBuffer.Add(head);
                while (true)
                {
                    Lamp farthest = null;
                    float reach = settings.mergeDistance;
                    foreach (Lamp lamp in lampBuffer)
                    {
                        float distance = float.MaxValue;
                        foreach (Lamp kept in keptBuffer)
                        {
                            distance = Mathf.Min(distance, Vector3.Distance(lamp.proxy.transform.localPosition, kept.proxy.transform.localPosition));
                        }
                        if (distance > reach)
                        {
                            reach = distance;
                            farthest = lamp;
                        }
                    }
                    if (farthest == null)
                    {
                        break;
                    }
                    keptBuffer.Add(farthest);
                }

                // Each of the rest goes to the kept lamp nearest to it, chosen before any moves.
                foreach (Lamp kept in keptBuffer)
                {
                    kept.owner = null;
                    kept.middle = kept.proxy.transform.localPosition;
                    kept.members = 1;
                    kept.reach = 0f;
                }
                foreach (Lamp lamp in lampBuffer)
                {
                    if (!keptBuffer.Contains(lamp))
                    {
                        lamp.owner = Nearest(lamp);
                    }
                }
                foreach (Lamp lamp in lampBuffer)
                {
                    Lamp kept = lamp.owner;
                    if (kept == null)
                    {
                        continue;
                    }
                    kept.middle += lamp.proxy.transform.localPosition;
                    kept.members++;
                    (kept.merged ?? (kept.merged = new List<Light>())).Add(lamp.source);
                    kept.proxy.range = Mathf.Max(kept.proxy.range, lamp.proxy.range);
                    kept.reach = Mathf.Max(kept.reach, Vector3.Distance(kept.proxy.transform.localPosition, lamp.proxy.transform.localPosition));
                    UnityEngine.Object.Destroy(lamp.proxy.gameObject);
                    lamps.Remove(lamp);
                    gone++;
                }
                foreach (Lamp kept in keptBuffer)
                {
                    if (kept.members > 1)
                    {
                        // From the middle it has to reach as far as its lamps did.
                        kept.proxy.transform.localPosition = kept.middle / kept.members;
                        kept.proxy.range += kept.reach;
                        Read(kept);
                    }
                }
            }
            lampBuffer.Clear();
            keptBuffer.Clear();

            // Fewer lamps, nearer the seats, light them more: dim the merged ones until
            // the seats get, on average, what they got.
            if (gone > 0 && before > 0f)
            {
                float apart = SeatLight(pose, false, true);
                float together = SeatLight(pose, true, false);
                float gain = together > 0f ? Mathf.Clamp((before - apart) / together, 0.1f, 2f) : 1f;
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i].merged != null)
                    {
                        lamps[i].gain = gain;
                        Read(lamps[i]);
                    }
                }
            }
            return gone;
        }

        // The light the lamps give at the seats, on average, by Unity's falloff; of the
        // merged lamps alone, or of the others alone, when asked.
        private float SeatLight(Matrix4x4 pose, bool mergedOnly, bool singleOnly = false)
        {
            float sum = 0f;
            int seats = 0;
            foreach (InternalSeat seat in model.seats)
            {
                // A prefab has not looked its seats up yet.
                Transform place = seat == null ? null : seat.seatTransform != null ? seat.seatTransform
                    : string.IsNullOrEmpty(seat.seatTransformName) ? null : model.FindModelTransform(seat.seatTransformName);
                if (place == null)
                {
                    continue;
                }
                Vector3 at = (pose * PoseInModel(place)).GetColumn(3);
                seats++;
                for (int i = 0; i < lamps.Count; i++)
                {
                    Lamp lamp = lamps[i];
                    if (lamp.source == null || (mergedOnly && lamp.merged == null) || (singleOnly && lamp.merged != null))
                    {
                        continue;
                    }
                    float range = lamp.proxy.range;
                    float distance = Vector3.Distance(lamp.proxy.transform.localPosition, at);
                    if (distance < range)
                    {
                        float intensity = Native(lamp.source);
                        for (int j = 0; lamp.merged != null && j < lamp.merged.Count; j++)
                        {
                            intensity += Native(lamp.merged[j]);
                        }
                        sum += intensity / (1f + 25f * distance * distance / (range * range));
                    }
                }
            }
            return seats == 0 ? 0f : sum / seats;
        }

        // The knob a light answers to: one that names it, one that takes every light,
        // or the prop the light is built into, which then drives it by itself.
        private static string Owner(Dictionary<string, string> owners, Light light)
        {
            if (owners.TryGetValue(light.name, out string owner))
            {
                return owner;
            }
            InternalProp prop = InteriorLink.PropOf(light.transform);
            if (prop != null)
            {
                return "prop:" + prop.propName;
            }
            return owners.TryGetValue(LampOwners.Every, out owner) ? owner : "";
        }

        private static bool Mergeable(Lamp lamp)
        {
            return lamp.source != null && lamp.merged == null && lamp.proxy.type == LightType.Point;
        }

        private static Lamp Nearest(Lamp lamp)
        {
            Lamp nearest = null;
            float least = float.MaxValue;
            foreach (Lamp kept in keptBuffer)
            {
                float distance = Vector3.Distance(lamp.proxy.transform.localPosition, kept.proxy.transform.localPosition);
                if (distance < least)
                {
                    least = distance;
                    nearest = kept;
                }
            }
            return nearest;
        }

        private Lamp AddLamp(Matrix4x4 local, LightType type, float range)
        {
            GameObject holder = new GameObject("Fishbowl cabin lamp");
            holder.transform.SetParent(part.transform, false);
            holder.transform.localPosition = local.GetColumn(3);
            Vector3 forward = local.GetColumn(2);
            Vector3 up = local.GetColumn(1);
            if (forward.sqrMagnitude > 1e-8f && up.sqrMagnitude > 1e-8f)
            {
                holder.transform.localRotation = Quaternion.LookRotation(forward, up);
            }

            Light light = holder.AddComponent<Light>();
            light.enabled = false;
            light.type = type;
            light.range = range;
            light.cullingMask = 1;
            light.renderMode = LightRenderMode.Auto;
            light.bounceIntensity = 0f;
            if (settings.shadows)
            {
                light.shadows = settings.softShadows ? LightShadows.Soft : LightShadows.Hard;
                light.shadowStrength = 1f;
                light.shadowBias = settings.shadowBias;
                light.shadowNormalBias = 0f;
                light.shadowNearPlane = settings.shadowNearPlane;
                Detail(light);
            }
            else
            {
                light.shadows = LightShadows.None;
            }

            Lamp lamp = new Lamp { proxy = light, shadowed = settings.shadows };
            lamps.Add(lamp);
            return lamp;
        }

        // The solid colliders of the part's own model, all convex as KSP loads them.
        private void FindHull()
        {
            hullBuffer.Clear();
            Transform body = part.transform.Find("model");
            if (body == null)
            {
                return;
            }
            body.GetComponentsInChildren(false, hullBuffer);
            for (int i = hullBuffer.Count - 1; i >= 0; i--)
            {
                Collider collider = hullBuffer[i];
                bool solid = collider.enabled && !collider.isTrigger
                    && (collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                        || (collider is MeshCollider mesh && mesh.convex && mesh.sharedMesh != null));
                if (!solid)
                {
                    hullBuffer.RemoveAt(i);
                }
            }
        }

        // Some interiors keep a lamp outside the hull, as daylight for the IVA view
        // (stock Mk3 Cockpit). In the scene it would light the hull from outside:
        // slide it towards the middle of the cabin until it is in.
        private bool PullInside(Transform lamp, Vector3 centre)
        {
            Vector3 start = lamp.position;
            if (hullBuffer.Count == 0 || InHull(start))
            {
                return false;
            }
            Vector3 path = part.transform.TransformPoint(centre) - start;
            float length = path.magnitude;
            for (float travelled = HullStep; travelled < length; travelled += HullStep)
            {
                if (InHull(start + path * (travelled / length)))
                {
                    lamp.position = start + path * (Mathf.Min(travelled + HullMargin, length) / length);
                    return true;
                }
            }
            return false;
        }

        // Tested against the colliders' transforms, which the physics engine's own
        // copy may trail while the vessel is being placed.
        private static bool InHull(Vector3 point)
        {
            for (int i = 0; i < hullBuffer.Count; i++)
            {
                Transform body = hullBuffer[i].transform;
                Vector3 closest = Physics.ClosestPoint(point, hullBuffer[i], body.position, body.rotation);
                if ((closest - point).sqrMagnitude < 1e-6f)
                {
                    return true;
                }
            }
            return false;
        }

        // Where a light sits in its interior. On the prefab the part's own offset
        // and scale are still to be applied, to the model or to the prop above it.
        private Matrix4x4 PoseInModel(Transform source)
        {
            Transform root = model.transform;
            Matrix4x4 pose = root.worldToLocalMatrix * source.localToWorldMatrix;
            if (live)
            {
                return pose;
            }

            Transform body = model.FindModelTransform("model");
            Transform top = source;
            while (top.parent != null && top.parent != root && top != body)
            {
                top = top.parent;
            }
            bool adjusted = top == body;
            if (!adjusted && model.props != null)
            {
                foreach (InternalProp prop in model.props)
                {
                    if (prop != null && prop.transform == top)
                    {
                        adjusted = true;
                        break;
                    }
                }
            }
            if (!adjusted)
            {
                return pose;
            }

            Matrix4x4 before = Matrix4x4.TRS(top.localPosition, top.localRotation, top.localScale);
            Matrix4x4 after = Matrix4x4.TRS(top.localPosition + Override("offset", Vector3.zero), top.localRotation,
                Vector3.Scale(top.localScale, Override("scale", Vector3.one)));
            Matrix4x4 topPose = root.worldToLocalMatrix * top.localToWorldMatrix;
            return topPose * before.inverse * after * topPose.inverse * pose;
        }

        private Vector3 Override(string name, Vector3 fallback)
        {
            ConfigNode node = part.partInfo.internalConfig;
            return node != null && node.HasValue(name) ? ConfigNode.ParseVector3(node.GetValue(name)) : fallback;
        }

        // The box around the interior's meshes, in the interior's own space.
        private static bool ModelBounds(Transform root, out Bounds bounds)
        {
            bounds = new Bounds();
            bool any = false;
            Matrix4x4 toRoot = root.worldToLocalMatrix;
            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null)
                {
                    continue;
                }
                Matrix4x4 local = toRoot * filter.transform.localToWorldMatrix;
                Bounds box = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = local.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, sign));
                    if (any)
                    {
                        bounds.Encapsulate(point);
                    }
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                }
            }
            return any;
        }

        // While lamps are lit the hull casts shadows from both faces, so their
        // light stops at the wall instead of reaching the parts around.
        private void SetLit(bool value)
        {
            if (lit == value)
            {
                return;
            }
            lit = value;

            if (!value)
            {
                for (int i = 0; i < lamps.Count; i++)
                {
                    if (lamps[i].proxy != null)
                    {
                        lamps[i].proxy.enabled = false;
                    }
                }
                for (int i = 0; i < twoSided.Count; i++)
                {
                    if (twoSided[i] != null && twoSided[i].shadowCastingMode == ShadowCastingMode.TwoSided)
                    {
                        twoSided[i].shadowCastingMode = ShadowCastingMode.On;
                    }
                }
                twoSided.Clear();
                return;
            }

            if (!settings.shadows || part == null)
            {
                return;
            }
            Transform root = part.transform.Find("model");
            if (root == null)
            {
                return;
            }
            root.GetComponentsInChildren(true, rendererBuffer);
            for (int i = 0; i < rendererBuffer.Count; i++)
            {
                Renderer renderer = rendererBuffer[i];
                if (renderer.shadowCastingMode == ShadowCastingMode.On)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.TwoSided;
                    twoSided.Add(renderer);
                }
            }
            rendererBuffer.Clear();
        }

        private void ClearLamps()
        {
            for (int i = 0; i < lamps.Count; i++)
            {
                if (lamps[i].proxy != null)
                {
                    UnityEngine.Object.Destroy(lamps[i].proxy.gameObject);
                }
            }
            lamps.Clear();
            fixtures = 0;
            built = false;
        }
    }
}
