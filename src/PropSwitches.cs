using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Fishbowl
{
    /// <summary>
    /// One light control of an interior, knob or switch, whatever mod made it. Its
    /// value is 0 when off, else the brightness the knob is set to.
    /// </summary>
    internal abstract class PropSwitch
    {
        // The value to light up again with is kept beside the mod's own variable, on
        // the part, so it is saved with the vessel.
        private const string MemoryPrefix = "Fishbowl_level_";
        private const string ResumePrefix = "Fishbowl_resume_";

        // A knob turned down to zero passes through every level on its way: only one
        // it rests at this long, in seconds, is worth going back to.
        private const float RestTime = 1f;

        private readonly string variable;
        private double last;
        private float restedAt;
        private bool unsaved;

        protected PropSwitch(string variable)
        {
            this.variable = variable;
        }

        protected abstract double Get(string name);

        protected abstract void Set(string name, double value);

        // After the variable moved: whatever the mod does not update by itself.
        protected virtual void Follow(bool on)
        {
        }

        /// <summary>Reads the control, true when lit.</summary>
        internal bool Poll()
        {
            double value = Get(variable);
            Dropped = last > 0.0 && !(value > 0.0);
            if (value != last)
            {
                bool turned = value > 0.0 != last > 0.0;
                last = value;
                restedAt = Time.unscaledTime + RestTime;
                unsaved = value > 0.0;
                if (turned)
                {
                    Follow(value > 0.0);
                }
            }
            else if (unsaved && Time.unscaledTime >= restedAt)
            {
                Remember();
            }
            return value > 0.0;
        }

        /// <summary>Takes the present brightness as the one to go back to.</summary>
        internal void Remember()
        {
            unsaved = false;
            if (last > 0.0)
            {
                Set(MemoryPrefix + variable, last);
            }
        }

        internal bool Lit => last > 0.0;

        internal double Value => last;

        /// <summary>Whether the last poll found it just turned off.</summary>
        internal bool Dropped { get; private set; }

        /// <summary>The last brightness this control rested at, 0 if it never was lit.</summary>
        internal double Memory => Get(MemoryPrefix + variable);

        /// <summary>Whether it was lit when the cabin last went dark.</summary>
        internal bool Resume
        {
            get => Get(ResumePrefix + variable) > 0.0;
            set => Set(ResumePrefix + variable, value ? 1.0 : 0.0);
        }

        internal void Write(double value)
        {
            Set(variable, value);
            last = value;
            unsaved = false;
            Follow(value > 0.0);
        }
    }

    /// <summary>
    /// RasterPropMonitor: the JSIActionGroupSwitch modules with action "intlight"
    /// that share one variable.
    /// </summary>
    internal sealed class RpmSwitch : PropSwitch
    {
        private delegate double Getter(string name, double fallback, bool global);

        private delegate void Setter(string name, double value, bool global);

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static Type cachedType;
        private static FieldInfo action, variableName, globalFlag, group, state, lights, computer;

        private readonly List<InternalModule> modules = new List<InternalModule>();
        private readonly bool global;
        private readonly Getter getter;
        private readonly Setter setter;

        private RpmSwitch(string variable, bool global, Getter getter, Setter setter) : base(variable)
        {
            this.global = global;
            this.getter = getter;
            this.setter = setter;
        }

        protected override double Get(string name)
        {
            return getter(name, 0.0, global);
        }

        protected override void Set(string name, double value)
        {
            setter(name, value, global);
        }

        // The variable moves the knob, but RPM switches the lamps, and notes what the
        // next click has to do, only in the prop that was clicked.
        protected override void Follow(bool on)
        {
            foreach (InternalModule module in modules)
            {
                if (module == null)
                {
                    continue;
                }
                state.SetValue(module, on);
                foreach (Light light in (Light[])lights.GetValue(module))
                {
                    if (light != null)
                    {
                        light.enabled = on;
                    }
                }
            }
        }

        private static bool Bind(Type type)
        {
            if (cachedType != type)
            {
                cachedType = type;
                action = type.GetField("actionName", Any);
                variableName = type.GetField("persistentVarName", Any);
                globalFlag = type.GetField("perPodPersistenceIsGlobal", Any);
                group = type.GetField("switchGroupIdentifier", Any);
                state = type.GetField("customGroupState", Any);
                lights = type.GetField("lightObjects", Any);
                computer = type.GetField("rpmComp", Any);
            }
            return action != null && variableName != null && globalFlag != null && group != null && state != null
                && lights != null && computer != null;
        }

        internal static void Find(InternalModel model, List<PropSwitch> found, HashSet<Light> owned)
        {
            Dictionary<string, RpmSwitch> byVariable = new Dictionary<string, RpmSwitch>();
            foreach (InternalModule module in model.GetComponentsInChildren<InternalModule>(true))
            {
                Type type = module.GetType();
                if (type.Name != "JSIActionGroupSwitch" || !Bind(type) || action.GetValue(module) as string != "intlight"
                    || !(lights.GetValue(module) is Light[] lamps))
                {
                    continue;
                }
                owned.UnionWith(lamps);

                object comp = computer.GetValue(module);
                string variable = variableName.GetValue(module) as string;
                // One of a set of radio buttons is never plainly off: leave those be.
                if (comp == null || string.IsNullOrEmpty(variable) || (int)group.GetValue(module) >= 0)
                {
                    continue;
                }
                bool isGlobal = (bool)globalFlag.GetValue(module);
                string key = (isGlobal ? "*" : "") + variable;
                if (!byVariable.TryGetValue(key, out RpmSwitch control))
                {
                    MethodInfo get = comp.GetType().GetMethod("GetPersistentVariable", Any, null, new[] { typeof(string), typeof(double), typeof(bool) }, null);
                    MethodInfo set = comp.GetType().GetMethod("SetPersistentVariable", Any, null, new[] { typeof(string), typeof(double), typeof(bool) }, null);
                    if (get == null || set == null)
                    {
                        continue;
                    }
                    control = new RpmSwitch(variable, isGlobal,
                        (Getter)Delegate.CreateDelegate(typeof(Getter), comp, get),
                        (Setter)Delegate.CreateDelegate(typeof(Setter), comp, set));
                    byVariable.Add(key, control);
                    found.Add(control);
                }
                control.modules.Add(module);
            }
        }
    }

    /// <summary>
    /// MOARdV's Avionics Systems: the variable behind the INT_LIGHT nodes of the
    /// props. MAS itself moves knob, lamp and brightness when it changes.
    /// </summary>
    internal sealed class MasSwitch : PropSwitch
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Regex Plain = new Regex(
            "^(?:fc\\.Conditioned\\(\\s*)?fc\\.GetPersistentAsNumber\\(\\s*\"([^\"%]+)\"\\s*\\)\\s*\\)?$", RegexOptions.CultureInvariant);

        private readonly Func<string, double> getter;
        private readonly Func<string, object, object> setter;

        private MasSwitch(string variable, Func<string, double> getter, Func<string, object, object> setter) : base(variable)
        {
            this.getter = getter;
            this.setter = setter;
        }

        protected override double Get(string name)
        {
            return getter(name);
        }

        protected override void Set(string name, double value)
        {
            setter(name, value);
        }

        internal static void Find(InternalModel model, List<PropSwitch> found, HashSet<Light> owned)
        {
            PartModule computer = null;
            foreach (PartModule module in model.part.Modules)
            {
                if (module.GetType().FullName == "AvionicsSystems.MASFlightComputer")
                {
                    computer = module;
                    break;
                }
            }
            if (computer == null)
            {
                return;
            }
            MethodInfo get = computer.GetType().GetMethod("GetPersistentAsNumber", Any, null, new[] { typeof(string) }, null);
            MethodInfo set = computer.GetType().GetMethod("SetPersistent", Any, null, new[] { typeof(string), typeof(object) }, null);

            Light[] lights = model.GetComponentsInChildren<Light>(true);
            HashSet<string> variables = new HashSet<string>();
            HashSet<string> props = new HashSet<string>();
            foreach (InternalProp prop in model.props)
            {
                if (prop == null || !props.Add(prop.propName))
                {
                    continue;
                }
                ConfigNode config = PropConfig(prop.propName);
                if (config == null)
                {
                    continue;
                }
                foreach (ConfigNode module in config.GetNodes("MODULE"))
                {
                    foreach (ConfigNode node in module.GetNodes("INT_LIGHT"))
                    {
                        string names = node.GetValue("lightName");
                        Own(lights, names, owned);

                        Match match = Plain.Match((node.GetValue("variable") ?? "").Trim());
                        if (!match.Success || get == null || set == null)
                        {
                            continue;
                        }
                        string variable = match.Groups[1].Value;
                        // A head-up display is not a cabin light.
                        if (IsHud(variable) || IsHud(names) || !variables.Add(variable))
                        {
                            continue;
                        }
                        found.Add(new MasSwitch(variable,
                            (Func<string, double>)Delegate.CreateDelegate(typeof(Func<string, double>), computer, get),
                            (Func<string, object, object>)Delegate.CreateDelegate(typeof(Func<string, object, object>), computer, set)));
                    }
                }
            }
        }

        private static bool IsHud(string name)
        {
            return name != null && name.IndexOf("hud", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Without a name an INT_LIGHT drives every light of the interior.
        private static void Own(Light[] lights, string names, HashSet<Light> owned)
        {
            if (string.IsNullOrEmpty(names))
            {
                owned.UnionWith(lights);
                return;
            }
            foreach (string name in names.Split(','))
            {
                foreach (Light light in lights)
                {
                    if (light.name == name.Trim())
                    {
                        owned.Add(light);
                    }
                }
            }
        }

        private static Dictionary<string, ConfigNode> propConfigs;

        internal static ConfigNode PropConfig(string name)
        {
            if (propConfigs == null)
            {
                propConfigs = new Dictionary<string, ConfigNode>();
                foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes("PROP"))
                {
                    string key = node.GetValue("name");
                    if (key != null)
                    {
                        propConfigs[key] = node;
                    }
                }
            }
            return name != null && propConfigs.TryGetValue(name, out ConfigNode found) ? found : null;
        }
    }

    /// <summary>
    /// Which light control switches which light of an interior, told from the props
    /// alone: it is known before RPM and MAS have started them.
    /// </summary>
    internal static class LampOwners
    {
        internal const string Every = "*";

        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>Light name to control; under <see cref="Every"/> one that takes them all.</summary>
        internal static Dictionary<string, string> Of(InternalModel model)
        {
            Dictionary<string, string> owners = new Dictionary<string, string>();
            foreach (InternalModule module in model.GetComponentsInChildren<InternalModule>(true))
            {
                Type type = module.GetType();
                if (type.Name != "JSIActionGroupSwitch" || Field(module, type, "actionName") != "intlight")
                {
                    continue;
                }
                string names = Field(module, type, "internalLightName");
                string variable = Field(module, type, "perPodPersistenceName");
                foreach (string name in names.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    owners[name] = "rpm:" + (variable.Length > 0 ? variable : names);
                }
            }

            HashSet<string> seen = new HashSet<string>();
            foreach (InternalProp prop in model.props)
            {
                ConfigNode config = prop == null || !seen.Add(prop.propName) ? null : MasSwitch.PropConfig(prop.propName);
                if (config == null)
                {
                    continue;
                }
                foreach (ConfigNode module in config.GetNodes("MODULE"))
                {
                    foreach (ConfigNode node in module.GetNodes("INT_LIGHT"))
                    {
                        string names = node.GetValue("lightName");
                        string owner = "mas:" + (node.GetValue("variable") ?? "");
                        if (string.IsNullOrEmpty(names))
                        {
                            owners[Every] = owner;
                            continue;
                        }
                        foreach (string name in names.Split(','))
                        {
                            owners[name.Trim()] = owner;
                        }
                    }
                }
            }
            return owners;
        }

        private static string Field(InternalModule module, Type type, string name)
        {
            FieldInfo field = type.GetField(name, Any);
            return field == null ? "" : field.GetValue(module) as string ?? "";
        }
    }
}
