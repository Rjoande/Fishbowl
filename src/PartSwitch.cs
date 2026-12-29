using System;
using System.Collections.Generic;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// The light control of a part, the one in its menu and action groups: the stock
    /// light module, or else an animation named after lights or switched with them.
    /// </summary>
    internal sealed class PartSwitch
    {
        private const string LightProperty = "_EmissiveColor";

        private readonly List<ModuleColorChanger> changers = new List<ModuleColorChanger>();
        private readonly List<ModuleAnimateGeneric> animations = new List<ModuleAnimateGeneric>();
        private bool animationsOn;

        internal PartSwitch(Part part)
        {
            foreach (PartModule module in part.Modules)
            {
                if (module is ModuleColorChanger changer && changer.shaderProperty == LightProperty)
                {
                    changers.Add(changer);
                }
            }
            if (changers.Count > 0)
            {
                return;
            }
            foreach (PartModule module in part.Modules)
            {
                if (module is ModuleAnimateGeneric animation && !string.IsNullOrEmpty(animation.animationName)
                    && (animation.defaultActionGroup == KSPActionGroup.Light
                        || animation.animationName.IndexOf("light", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    animations.Add(animation);
                }
            }
        }

        internal int Count => changers.Count + animations.Count;

        /// <summary>How far the lights have faded in, 0 to 1.</summary>
        internal float Level()
        {
            float level = 0f;
            for (int i = 0; i < changers.Count; i++)
            {
                level = Mathf.Max(level, changers[i].GetScalar);
            }
            for (int i = 0; i < animations.Count; i++)
            {
                level = Mathf.Max(level, animations[i].GetScalar);
            }
            return Mathf.Clamp01(level);
        }

        /// <summary>What the lights were last told to be.</summary>
        internal bool On
        {
            get
            {
                for (int i = 0; i < changers.Count; i++)
                {
                    if (changers[i].animState)
                    {
                        return true;
                    }
                }
                // An animation only tells where it is, so wait for it to settle.
                bool moving = false;
                bool on = false;
                for (int i = 0; i < animations.Count; i++)
                {
                    moving |= animations[i].IsMoving();
                    on |= animations[i].GetScalar > 0.5f;
                }
                if (!moving)
                {
                    animationsOn = on;
                }
                return animationsOn;
            }
        }

        internal void Turn(bool on)
        {
            for (int i = 0; i < changers.Count; i++)
            {
                if (changers[i].animState != on)
                {
                    changers[i].ToggleEvent();
                }
            }
            if (animations.Count > 0 && On != on)
            {
                for (int i = 0; i < animations.Count; i++)
                {
                    animations[i].Toggle();
                }
                animationsOn = on;
            }
        }

        /// <summary>
        /// Sets the colour the windows glow with when the lights are on. The stock
        /// module fades it with the lights, but under KSPCommunityFixes it draws only
        /// while they fade: a new colour has to be drawn here.
        /// </summary>
        internal void Glow(Color color)
        {
            for (int i = 0; i < changers.Count; i++)
            {
                ModuleColorChanger changer = changers[i];
                if (changer.alphaOnly)
                {
                    continue;
                }
                changer.redCurve = Ramp(color.r);
                changer.greenCurve = Ramp(color.g);
                changer.blueCurve = Ramp(color.b);
                changer.SetState(changer.CurrentRateState);
            }
        }

        /// <summary>
        /// Sets the glow of the part outright, whatever its lights are doing: the
        /// stock module draws its own colour again only while the lights fade.
        /// </summary>
        internal void Paint(Color color)
        {
            for (int i = 0; i < changers.Count; i++)
            {
                if (!changers[i].alphaOnly)
                {
                    changers[i].SetState(color);
                }
            }
        }

        internal bool CanGlow => changers.Count > 0;

        private static FloatCurve Ramp(float top)
        {
            FloatCurve curve = new FloatCurve();
            curve.Add(0f, 0f, top, top);
            curve.Add(1f, top, top, top);
            return curve;
        }
    }
}
