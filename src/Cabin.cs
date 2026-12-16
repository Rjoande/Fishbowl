using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Fishbowl
{
    /// <summary>
    /// The lamps of one crewed part: a copy of each light of its interior, placed
    /// in the cabin ShineFix draws behind the windows.
    /// </summary>
    internal sealed class Cabin
    {
        private sealed class Lamp
        {
            internal Light source;
            internal Light proxy;
            internal bool on;
            internal float intensity;
            internal Color color;
            internal bool tinted;
            internal float appliedIntensity = -1f;
            internal Color appliedColor;
        }

        private const float GlassCheckInterval = 2f;
        private const float FarReadInterval = 0.5f;

        // A lamp found outside the hull is brought this far inside it, in metres.
        private const float HullMargin = 0.2f;
        private const float HullStep = 0.05f;

        // ShineFix stands the interior in the part with this turn.
        private static readonly Quaternion InteriorTurn = Quaternion.Euler(90f, 0f, 180f);

        private static readonly List<Renderer> rendererBuffer = new List<Renderer>();
        private static readonly List<Material> materialBuffer = new List<Material>();
        private static readonly List<Collider> hullBuffer = new List<Collider>();

        private readonly Part part;
        private readonly LightSettings settings;
        private readonly List<Lamp> lamps = new List<Lamp>();
        private readonly PartSwitch control;
        private readonly List<Renderer> twoSided = new List<Renderer>();
        private readonly Matrix4x4 correction = Matrix4x4.identity;
        private readonly LightSettings.LampTuning tuning;

        private InternalModel model;
        private bool built;
        private bool live;
        private bool glass;
        private float nextGlassCheck;
        private bool lit;
        private InteriorLink link;
        private float nextFarRead;
        private Color glow = Color.black;

        internal float Distance { get; private set; }

        internal bool Glowing => glow.maxColorComponent > 0f && Level() > 0f;

        internal Cabin(Part part, LightSettings settings)
        {
            this.part = part;
            this.settings = settings;
            control = new PartSwitch(part);
            correction = InteriorCorrection(part);
            tuning = settings.Tuning(part.partInfo.name);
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
            Distance = part == null ? float.MaxValue : Vector3.Distance(part.transform.position, eye);
        }

        /// <summary>
        /// Brings the lamps up to date and returns how many are lit, at most
        /// <paramref name="budget"/>.
        /// </summary>
        internal int Update(bool exterior, int budget)
        {
            if (part == null)
            {
                return 0;
            }

            InternalModel current = part.internalModel;
            Follow(current);

            // How much of the cabin ShineFix shows: all of it up close, then less and
            // less, as its windows turn opaque.
            float near = 0f;
            if (Distance < settings.distance)
            {
                if (Time.unscaledTime >= nextGlassCheck)
                {
                    nextGlassCheck = Time.unscaledTime + GlassCheckInterval;
                    glass = HasShineFixGlass();
                }
                if (glass)
                {
                    float t = Mathf.InverseLerp(settings.distance * 0.8f, settings.distance, Distance);
                    near = 1f - t * t * (3f - 2f * t);
                }
            }
            UpdateGlow(current, 1f - near);

            float fade = exterior && budget > 0 ? near : 0f;
            if (fade <= 0f)
            {
                SetLit(false);
                return 0;
            }

            Prepare(current);
            float level = Level() * fade * settings.intensity * tuning.intensity;
            int count = 0;
            for (int i = 0; i < lamps.Count; i++)
            {
                Lamp lamp = lamps[i];
                if (live && lamp.source != null)
                {
                    Read(lamp);
                }
                float intensity = lamp.on && count < budget ? lamp.intensity * level : 0f;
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
            return count;
        }

        internal void Dispose()
        {
            link?.Release();
            link = null;
            SetLit(false);
            ClearLamps();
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

        // Where the cabin is not drawn the windows glow instead, in the colour of its
        // lamps and dimmed as they are.
        private void UpdateGlow(InternalModel current, float far)
        {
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
                wanted = LampColor() * (far * settings.glow * tuning.glow);
            }
            if (Mathf.Abs(wanted.r - glow.r) + Mathf.Abs(wanted.g - glow.g) + Mathf.Abs(wanted.b - glow.b) < 0.005f
                && (wanted.maxColorComponent > 0f || glow.maxColorComponent <= 0f))
            {
                return;
            }
            glow = wanted;
            control.Glow(wanted);
        }

        // The mix of the lit lamps, as bright as the knobs of the cabin are set.
        private Color LampColor()
        {
            Color sum = Color.black;
            for (int i = 0; i < lamps.Count; i++)
            {
                Lamp lamp = lamps[i];
                if (lamp.on)
                {
                    sum += lamp.color * (lamp.intensity * lamp.proxy.range);
                }
            }
            float top = sum.maxColorComponent;
            return top <= 0f ? Color.black : sum * ((link == null ? 1f : link.Brightness) / top);
        }

        // The state of a light of the interior, as its props left it. One that only
        // follows the part is read as its author left it: Level fades it.
        private void Read(Lamp lamp)
        {
            Light source = lamp.source;
            bool native = false;
            bool free = link != null && link.IsFree(source, out native);
            lamp.on = (free ? native : source.enabled) && ActiveBelow(source.transform, model.transform);
            lamp.intensity = source.intensity;
            lamp.color = lamp.tinted ? tuning.color.Value : source.color;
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
        private bool HasShineFixGlass()
        {
            Transform root = part.transform.Find("model");
            if (root == null)
            {
                return false;
            }
            root.GetComponentsInChildren(true, rendererBuffer);
            bool found = false;
            for (int i = 0; i < rendererBuffer.Count && !found; i++)
            {
                rendererBuffer[i].GetSharedMaterials(materialBuffer);
                for (int j = 0; j < materialBuffer.Count; j++)
                {
                    Material material = materialBuffer[j];
                    if (material != null && material.shader != null && material.shader.name.StartsWith("ShineFix/", StringComparison.Ordinal))
                    {
                        found = true;
                        break;
                    }
                }
            }
            rendererBuffer.Clear();
            materialBuffer.Clear();
            return found;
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
            if (model == null)
            {
                return;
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
                Lamp lamp = AddLamp(pose * PoseInModel(source.transform), source.type, source.range);
                lamp.source = source;
                lamp.proxy.spotAngle = source.spotAngle;
                lamp.proxy.cookie = source.cookie;
                lamp.proxy.cookieSize = source.cookieSize;
                // Lights inside a prop keep their colour: they are its own display.
                lamp.tinted = tuning.color.HasValue && !InteriorLink.InProp(source.transform);
                if (lamp.tinted && live && settings.interiorView)
                {
                    source.color = tuning.color.Value;
                }
                Read(lamp);
                if (bounded && PullInside(lamp.proxy.transform, centre))
                {
                    moved++;
                }
            }
            hullBuffer.Clear();

            bool fallback = lamps.Count == 0 && settings.fallbackLamp;
            if (fallback && bounded)
            {
                Lamp lamp = AddLamp(pose * Matrix4x4.Translate(bounds.center), LightType.Point, Mathf.Max(1f, bounds.extents.magnitude));
                lamp.on = true;
                lamp.intensity = settings.fallbackIntensity;
                lamp.color = tuning.color ?? settings.fallbackColor;
            }

            if (settings.log)
            {
                Debug.Log("[Fishbowl] Cabin lights: " + part.partInfo.name + ", " + lamps.Count + " lamps from the "
                    + (live ? "living interior" : "interior prefab") + (fallback ? " (none of its own)" : "")
                    + (moved > 0 ? " (" + moved + " brought inside the hull)" : "")
                    + ", " + control.Count + " light controls");
            }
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
            light.range = range * tuning.range;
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
                if (settings.shadowResolution > 0)
                {
                    light.shadowCustomResolution = settings.shadowResolution;
                }
            }
            else
            {
                light.shadows = LightShadows.None;
            }

            Lamp lamp = new Lamp { proxy = light };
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
            built = false;
        }
    }
}
