using System.Collections.Generic;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// Keeps the lights of a living interior and the light control of its part in
    /// the same state: whichever was used last wins.
    /// </summary>
    internal sealed class InteriorLink
    {
        // RPM and MAS set their props up over the first frames of an interior.
        private const float SettleTime = 1f;
        private const int SettleFrames = 10;

        private readonly InternalModel model;
        private readonly PartSwitch part;
        private readonly float readyTime;
        private readonly int readyFrame;

        private readonly List<PropSwitch> props = new List<PropSwitch>();
        private readonly Dictionary<Light, bool> free = new Dictionary<Light, bool>();
        private bool ready;
        private bool partOn;
        private bool propsOn;
        private bool freeOn;

        internal InteriorLink(InternalModel model, PartSwitch part)
        {
            this.model = model;
            this.part = part;
            readyTime = Time.time + SettleTime;
            readyFrame = Time.frameCount + SettleFrames;
            foreach (Light light in model.GetComponentsInChildren<Light>(true))
            {
                // Lights inside a prop are its own business: displays, sights, lamps
                // with their switch.
                if (!InProp(light.transform))
                {
                    free.Add(light, light.enabled);
                }
            }
        }

        // Walked by hand: Unity's own search skips inactive objects, as prefabs are.
        internal static bool InProp(Transform transform)
        {
            return PropOf(transform) != null;
        }

        internal static InternalProp PropOf(Transform transform)
        {
            while (transform != null)
            {
                InternalProp prop = transform.GetComponent<InternalProp>();
                if (prop != null)
                {
                    return prop;
                }
                transform = transform.parent;
            }
            return null;
        }

        internal bool Follows(InternalModel current)
        {
            return current == model;
        }

        /// <summary>
        /// For a light that just follows the part, how the interior's author left it.
        /// </summary>
        internal bool IsFree(Light light, out bool native)
        {
            return free.TryGetValue(light, out native);
        }

        /// <summary>
        /// How bright the cabin is set, 0 to 1: the highest of its knobs, or full when
        /// some of its lights have none.
        /// </summary>
        internal float Brightness
        {
            get
            {
                if (props.Count == 0 || free.Count > 0)
                {
                    return 1f;
                }
                double highest = 0.0;
                for (int i = 0; i < props.Count; i++)
                {
                    highest = System.Math.Max(highest, props[i].Value);
                }
                return Mathf.Clamp01((float)highest);
            }
        }

        internal string Describe()
        {
            return props.Count + " prop switches, " + free.Count + " lights following the part";
        }

        /// <summary>Returns true on the frame the link comes into force.</summary>
        internal bool Update()
        {
            if (!ready)
            {
                if (Time.time < readyTime || Time.frameCount < readyFrame)
                {
                    return false;
                }
                Begin();
                return true;
            }

            bool propNow = PollProps();
            bool partNow = part.On;
            if (props.Count > 0 && propNow != propsOn)
            {
                propsOn = propNow;
                if (!propNow)
                {
                    foreach (PropSwitch prop in props)
                    {
                        prop.Resume = prop.Dropped;
                    }
                }
                if (partNow != propNow)
                {
                    part.Turn(propNow);
                    partNow = propNow;
                }
            }
            else if (partNow != partOn && props.Count > 0 && propNow != partNow)
            {
                TurnProps(partNow);
            }
            partOn = partNow;
            SetFree(partOn);
            return false;
        }

        internal void Release()
        {
            foreach (KeyValuePair<Light, bool> pair in free)
            {
                if (pair.Key != null)
                {
                    pair.Key.enabled = pair.Value;
                }
            }
        }

        private void Begin()
        {
            ready = true;
            HashSet<Light> owned = new HashSet<Light>();
            RpmSwitch.Find(model, props, owned);
            MasSwitch.Find(model, props, owned);
            foreach (Light light in owned)
            {
                if (light != null)
                {
                    free.Remove(light);
                }
            }

            // The part may have been switched while there was no interior to follow.
            partOn = part.On;
            propsOn = PollProps();
            if (props.Count > 0 && propsOn != partOn)
            {
                TurnProps(partOn);
            }
            freeOn = !partOn;
            SetFree(partOn);
        }

        private bool PollProps()
        {
            bool any = false;
            for (int i = 0; i < props.Count; i++)
            {
                any |= props[i].Poll();
            }
            return any;
        }

        private void TurnProps(bool on)
        {
            propsOn = on;
            if (!on)
            {
                foreach (PropSwitch prop in props)
                {
                    prop.Resume = prop.Lit;
                }
                foreach (PropSwitch prop in props)
                {
                    if (prop.Lit)
                    {
                        prop.Remember();
                        prop.Write(0.0);
                    }
                }
                return;
            }

            // Light what was lit before; failing that, what was ever used; else all.
            bool resume = props.Exists(prop => prop.Resume);
            bool used = props.Exists(prop => prop.Memory > 0.0);
            foreach (PropSwitch prop in props)
            {
                double memory = prop.Memory;
                if (resume ? prop.Resume : !used || memory > 0.0)
                {
                    prop.Write(memory > 0.0 ? memory : 1.0);
                }
            }
        }

        private void SetFree(bool on)
        {
            if (freeOn == on)
            {
                return;
            }
            freeOn = on;
            foreach (KeyValuePair<Light, bool> pair in free)
            {
                if (pair.Key != null)
                {
                    pair.Key.enabled = on && pair.Value;
                }
            }
        }
    }
}
