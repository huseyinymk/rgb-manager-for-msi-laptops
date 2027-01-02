// RGB Manager for MSI Laptops - lighting for the keyboards, light bars and lid logos of MSI laptops
// Copyright (C) 2026, 2027 Hüseyin Yamakoğlu <huseyin@yamakoglu.com>
//
// This file is part of RGB Manager for MSI Laptops.
//
// RGB Manager for MSI Laptops is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, version 3.
//
// RGB Manager for MSI Laptops is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with RGB Manager for MSI Laptops.  If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections;
using System.Collections.Generic;

namespace RgbManagerForMsiLaptops.Engine
{
    public enum RenderMode { Auto = 0, Software = 1, Hardware = 2 }
    public enum BlendMode { Normal = 0, Add = 1 }

    /// <summary>
    /// One entry of a zone's layer stack (DeviceDesign.Layers), composited bottom → top: an effect instance, or
    /// a TRIGGER (EffectId = "trigger"): a layer that holds other layers (Children) and shows them
    /// only while its Conditions are met, for as long as its run policy says (Run / RunValue). A trigger renders
    /// nothing itself; its children take its place in the stack, in their own order, whenever it is active, and
    /// nothing is there while it is not - the layers below show through. Triggers nest.
    ///
    /// There is a second kind of layer that holds layers, the SEQUENCE (EffectId = "sequence"): it
    /// shows its children ONE AT A TIME, in their order in the list (the topmost row first), each for a step - one
    /// pass of its animation (Run = once) or a number of seconds (Run = seconds, RunValue; a child's own
    /// StepSeconds goes first) - and starts over after the last one (or stops: PlayOnce; or picks the order by
    /// chance: Shuffle). A step change is a change of what the zone shows like a trigger firing: the child that
    /// leaves plays its exit while the one that comes plays its entrance (both from the same
    /// frame). Groups nest freely: a trigger may hold a sequence
    /// that holds effects, a sequence may hold triggers and sequences. The clock of the steps lives in the
    /// TriggerEngine; the compositor is told which child has the step through the active set (StepKey).
    /// </summary>
    public class Layer
    {
        const string TriggerEffectId = "trigger";
        const string SequenceEffectId = "sequence";

        public string Id { get; set; }                       // unique within the design (Guid string)
        public string Name { get; set; }                     // optional user label
        public string EffectId { get; set; }
        public Dictionary<string, object> Params { get; set; }
        /// <summary>
        /// The LED ids this layer paints; null = all LEDs. An empty list = none: its page let
        /// all its keys go ("No key" - a click on the empty room of the picture, Esc, the last key taken away), and it lights
        /// nothing until LEDs are chosen for it again (PaintsNothing). Until then an empty list meant all LEDs as null did,
        /// and a layer could not be brought to no key at all: its keys came back.
        /// </summary>
        public List<int> Mask { get; set; }
        public double Opacity { get; set; }                  // 0..1
        public BlendMode Blend { get; set; }
        public bool Enabled { get; set; }
        /// <summary>Group layers: the layers a trigger shows while it is active, the steps of a sequence (null for an effect layer).</summary>
        public List<Layer> Children { get; set; }
        /// <summary>Trigger layers: the conditions (TriggerKinds) - any of the events, all of the states.</summary>
        public List<TriggerCondition> Conditions { get; set; }
        /// <summary>Trigger layers: the run policy (TriggerRun.*). Sequence layers: how long a step lasts - one pass of the child (TriggerRun.Once) or a number of seconds (TriggerRun.Seconds).</summary>
        public string Run { get; set; }
        /// <summary>Trigger layers: the number of passes (Run = times) or seconds (Run = seconds). Sequence layers: the seconds of a step (Run = seconds).</summary>
        public double RunValue { get; set; }
        /// <summary>Effect layers: how the layer comes into view when it starts to show - its trigger fires, its profile is applied, its step comes, a layer that covered it leaves, the lights go on (null = at once). What it replaces leaves at the same time.</summary>
        public LayerTransition Enter { get; set; }
        /// <summary>Effect layers: how the layer leaves when it stops showing (null = at once). What takes its place enters at the same time (it waited until this one had left).</summary>
        public LayerTransition Exit { get; set; }
        /// <summary>Sequence layers: the steps come in a random order (every child once per round).</summary>
        public bool Shuffle { get; set; }
        /// <summary>Sequence layers: after the last step the sequence shows nothing more (until what it sits in starts it again) instead of starting over.</summary>
        public bool PlayOnce { get; set; }
        /// <summary>A layer inside a sequence: the seconds of its own step; 0 = as the sequence says.</summary>
        public double StepSeconds { get; set; }

        public Layer()
        {
            Id = Guid.NewGuid().ToString("N");
            EffectId = "static";
            Params = new Dictionary<string, object>();
            Opacity = 1.0;
            Blend = BlendMode.Normal;
            Enabled = true;
            Run = TriggerRun.While;
            RunValue = 1;
        }

        /// <summary>A new, empty trigger layer with one condition.</summary>
        public static Layer NewTrigger(TriggerCondition first)
        {
            var l = new Layer();
            l.EffectId = TriggerEffectId;
            l.Params = new Dictionary<string, object>();
            l.Children = new List<Layer>();
            l.Conditions = new List<TriggerCondition>();
            if (first != null) l.Conditions.Add(first);
            return l;
        }

        /// <summary>A new, empty sequence: ten seconds a step, in order, over and over.</summary>
        public static Layer NewSequence()
        {
            var l = new Layer();
            l.EffectId = SequenceEffectId;
            l.Params = new Dictionary<string, object>();
            l.Children = new List<Layer>();
            l.Run = TriggerRun.Seconds;
            l.RunValue = 10;
            return l;
        }

        // The computed properties below carry [NotSaved]: the serializer writes every public getter,
        // so each saved layer had four extra fields, and ChildList wrote a group's children a second time beside Children -
        // every nesting level doubled the file (measured: a leaf 4 levels down was written 16 times; 14 levels made 12 million
        // characters that took 0.7 s to save and 1.1 s to read). A file that has them still reads: a property the serializer
        // cannot set is skipped when it reads, as before.
        [NotSaved]
        public bool IsTrigger { get { return EffectId == TriggerEffectId; } }
        [NotSaved]
        public bool IsSequence { get { return EffectId == SequenceEffectId; } }
        /// <summary>true for a layer that holds other layers (a trigger or a sequence) and renders nothing itself.</summary>
        [NotSaved]
        public bool IsGroup { get { return EffectId == TriggerEffectId || EffectId == SequenceEffectId; } }

        /// <summary>The entry of the active set that says "this child of a sequence has the step right now" (the trigger engine puts it there, the compositor reads it).</summary>
        public static string StepKey(string childId) { return "step:" + childId; }
        /// <summary>The entry a device page adds to show one child of a sequence whatever the engine's step is (the child being edited); it goes before every StepKey of that sequence.</summary>
        public static string PinKey(string childId) { return "pin:" + childId; }
        /// <summary>The child a PinKey names; false for any other entry of the active set. The one reading of that key: a device page parsed it with a literal of its own.</summary>
        public static bool TryPinned(string key, out string childId)
        {
            string prefix = PinKey("");
            childId = key != null && key.StartsWith(prefix, StringComparison.Ordinal) ? key.Substring(prefix.Length) : null;
            return childId != null;
        }

        /// <summary>
        /// The child of a sequence that shows under a set of active entries: the pinned one, else the one with the
        /// step, else - nothing said about this sequence (a design the engine does not run: an unsaved edit, a
        /// preview) - its first enabled child in playing order (the topmost row). null = none.
        /// </summary>
        public static Layer CurrentStep(Layer sequence, ICollection<string> active)
        {
            if (sequence == null || sequence.Children == null) return null;
            List<Layer> kids = sequence.Children;
            if (active != null)
            {
                for (int i = kids.Count - 1; i >= 0; i--) if (kids[i] != null && active.Contains(PinKey(kids[i].Id))) return kids[i];
                for (int i = kids.Count - 1; i >= 0; i--) if (kids[i] != null && active.Contains(StepKey(kids[i].Id))) return kids[i];
                if (active.Contains(StepKey(sequence.Id))) return null;   // the engine runs this sequence and says: no step (played once and over)
            }
            for (int i = kids.Count - 1; i >= 0; i--) if (kids[i] != null && kids[i].Enabled) return kids[i];
            return null;
        }

        [NotSaved]
        public bool CoversAll { get { return Mask == null; } }

        /// <summary>Its keys were all let go: it paints no LED (an empty Mask). The compositor counts it for nothing.</summary>
        [NotSaved]
        public bool PaintsNothing { get { return Mask != null && Mask.Count == 0; } }

        /// <summary>The children of a trigger or a sequence (never null for one; null for an effect layer).</summary>
        [NotSaved]
        public List<Layer> ChildList
        {
            get
            {
                if (!IsGroup) return null;
                if (Children == null) Children = new List<Layer>();
                return Children;
            }
        }

        /// <summary>Deep copy (children and conditions included), same ids.</summary>
        public Layer Clone()
        {
            var l = new Layer();
            l.Id = Id; l.Name = Name; l.EffectId = EffectId;
            l.Params = Json.CloneDict(Params);
            l.Mask = Mask == null ? null : new List<int>(Mask);
            l.Opacity = Opacity; l.Blend = Blend; l.Enabled = Enabled;
            l.Run = Run; l.RunValue = RunValue;
            l.Shuffle = Shuffle; l.PlayOnce = PlayOnce; l.StepSeconds = StepSeconds;
            l.Enter = Enter != null ? Enter.Clone() : null;
            l.Exit = Exit != null ? Exit.Clone() : null;
            if (Children != null) { l.Children = new List<Layer>(Children.Count); foreach (Layer c in Children) if (c != null) l.Children.Add(c.Clone()); }
            if (Conditions != null) { l.Conditions = new List<TriggerCondition>(Conditions.Count); foreach (TriggerCondition c in Conditions) if (c != null) l.Conditions.Add(c.Clone()); }
            return l;
        }

        /// <summary>Deep copy with fresh ids everywhere (a duplicate, a copy from an animation).</summary>
        public Layer CloneFresh()
        {
            Layer l = Clone();
            l.Id = Guid.NewGuid().ToString("N");
            if (l.Children != null) foreach (Layer c in l.Children) RefreshIds(c);
            return l;
        }

        static void RefreshIds(Layer l)
        {
            l.Id = Guid.NewGuid().ToString("N");
            if (l.Children != null) foreach (Layer c in l.Children) RefreshIds(c);
        }

        /// <summary>true when the trigger carries this condition kind (false for an effect layer).</summary>
        public bool HasCondition(string kind)
        {
            if (Conditions == null) return false;
            foreach (TriggerCondition c in Conditions) if (c != null && c.Kind == kind) return true;
            return false;
        }

        /// <summary>The trigger's condition of a kind, or null.</summary>
        public TriggerCondition Condition(string kind)
        {
            if (Conditions == null) return null;
            foreach (TriggerCondition c in Conditions) if (c != null && c.Kind == kind) return c;
            return null;
        }
    }

    /// <summary>Complete lighting design of one zone (a device drives one zone or several).</summary>
    public class DeviceDesign
    {
        public bool Enabled { get; set; }                    // false = lights off for this zone
        public double Brightness { get; set; }               // 0..1 software scale
        /// <summary>
        /// How the zone is driven: Auto (the device's own memory where the design allows it, else a stream), Software
        /// (always a stream) or Hardware (the device's memory only). The modes a zone offers depend on its device
        /// (Capabilities.OfMode); RenderLoop decides from this what each frame is.
        /// </summary>
        public RenderMode Mode { get; set; }
        /// <summary>
        /// true (default): the zone is as bright as the main brightness (the header's slider; the property keeps the name
        /// the files have it under); false: it keeps its own Brightness whatever the main brightness says - lights off
        /// still darkens it. The main brightness itself, no longer a share of it by
        /// Brightness: while the zone follows it, its page shows it on the zone's slider and does not let that be moved.
        /// </summary>
        public bool FollowMaster { get; set; }
        /// <summary>
        /// The zone is as bright as the built-in screen (SystemLevels.ScreenBrightnessRounded)
        /// instead of following the main brightness - its own Brightness while the screen's is not known; "lights off"
        /// still darkens it. It and FollowMaster exclude each other - the zone's page switches the one off when the other
        /// goes on -, and FollowMaster wins in a file that has both. Off by default. The screen's brightness
        /// itself, as FollowMaster's is the main brightness itself.
        /// </summary>
        public bool FollowScreen { get; set; }
        public List<Layer> Layers { get; set; }
        /// <summary>
        /// A design the user asked to see now - a device package's check (PackageCheck) -: shown at its own
        /// brightness whatever the main slider says, lights off included. Never part of a profile: a field, not a
        /// property, and internal, so neither the serializer nor a saved file ever sees it.
        /// </summary>
        internal bool IgnoresMaster;

        public DeviceDesign()
        {
            Enabled = true;
            Brightness = 1.0;
            Mode = RenderMode.Auto;
            FollowMaster = true;
            Layers = new List<Layer>();
        }

        public static DeviceDesign Single(string effectId, Dictionary<string, object> prm)
        {
            var d = new DeviceDesign();
            var l = new Layer();
            l.EffectId = effectId;
            l.Params = prm ?? new Dictionary<string, object>();
            d.Layers.Add(l);
            return d;
        }

        public DeviceDesign Clone()
        {
            var d = new DeviceDesign();
            d.Enabled = Enabled; d.Brightness = Brightness; d.Mode = Mode; d.FollowMaster = FollowMaster; d.FollowScreen = FollowScreen;
            d.IgnoresMaster = IgnoresMaster;
            d.Layers = new List<Layer>();
            if (Layers != null) foreach (Layer l in Layers) if (l != null) d.Layers.Add(l.Clone());   // as Layer.Clone with its children: a file's null entry is no layer
            return d;
        }

        /// <summary>The layer with this id anywhere in the tree (inside triggers and sequences too), or null.</summary>
        public Layer FindLayer(string id)
        {
            if (Layers == null || id == null) return null;
            return FindIn(Layers, id);
        }

        static Layer FindIn(List<Layer> list, string id)
        {
            foreach (Layer l in list)
            {
                if (l == null) continue;
                if (l.Id == id) return l;
                if (l.Children != null) { Layer f = FindIn(l.Children, id); if (f != null) return f; }
            }
            return null;
        }

        /// <summary>The list a layer sits in: the design's own list or the children of a group (a trigger or a sequence); null when the id is unknown.</summary>
        public List<Layer> ListOf(string id)
        {
            if (Layers == null || id == null) return null;
            return ListIn(Layers, id);
        }

        static List<Layer> ListIn(List<Layer> list, string id)
        {
            foreach (Layer l in list)
            {
                if (l == null) continue;
                if (l.Id == id) return list;
                if (l.Children != null) { List<Layer> f = ListIn(l.Children, id); if (f != null) return f; }
            }
            return null;
        }

        /// <summary>The group (a trigger or a sequence) a layer is a child of, or null for a top-level layer.</summary>
        public Layer ParentOf(string id)
        {
            if (Layers == null || id == null) return null;
            return ParentIn(Layers, null, id);
        }

        static Layer ParentIn(List<Layer> list, Layer parent, string id)
        {
            foreach (Layer l in list)
            {
                if (l == null) continue;
                if (l.Id == id) return parent;
                if (l.Children != null) { Layer f = ParentIn(l.Children, l, id); if (f != null) return f; }   // null only when the id is not below l
            }
            return null;
        }

        /// <summary>The groups (triggers and sequences) a layer sits inside, outermost first (empty for a top-level layer).</summary>
        public List<Layer> AncestorsOf(string id)
        {
            var path = new List<Layer>();
            if (Layers != null && id != null) PathTo(Layers, id, path);
            return path;
        }

        static bool PathTo(List<Layer> list, string id, List<Layer> path)
        {
            foreach (Layer l in list)
            {
                if (l == null) continue;
                if (l.Id == id) return true;
                if (l.Children != null)
                {
                    path.Add(l);
                    if (PathTo(l.Children, id, path)) return true;
                    path.RemoveAt(path.Count - 1);
                }
            }
            return false;
        }

        /// <summary>Every layer of the tree, depth first, bottom → top (the groups - triggers and sequences - included, each before its children).</summary>
        public List<Layer> AllLayers()
        {
            var all = new List<Layer>();
            if (Layers != null) Collect(Layers, all, false);
            return all;
        }

        /// <summary>
        /// The effect layers in stack order, bottom → top, as the compositor numbers them (Compositor.TopLayer): the groups
        /// left out, their children in place - every step of a sequence, of which the compositor lets only the current one
        /// take part.
        /// </summary>
        public List<Layer> Flatten()
        {
            var all = new List<Layer>();
            if (Layers != null) Collect(Layers, all, true);
            return all;
        }

        static void Collect(List<Layer> list, List<Layer> into, bool leavesOnly)
        {
            foreach (Layer l in list)
            {
                if (l == null) continue;
                if (!l.IsGroup || !leavesOnly) into.Add(l);
                if (l.Children != null) Collect(l.Children, into, leavesOnly);
            }
        }

        /// <summary>true when a trigger that can become active (TriggersWith: it and every group around it switched on) carries this condition kind.</summary>
        public bool HasCondition(string kind)
        {
            return TriggersWith(kind).Count > 0;
        }

        /// <summary>
        /// The triggers of the design that carry this condition kind and can become active: switched on, inside groups
        /// (triggers, sequences) that are all switched on - the ones the trigger engine walks (TriggerEngine.WalkLayer gives
        /// a child of a switched-off group no chance; Compositor.ChangesOftenIn leaves such groups out the same way).
        /// Every trigger of the tree counted (AllLayers): a start-up trigger inside a switched-off
        /// trigger held the start-up lights back until its clock (BeginStartup), a shutdown trigger there kept Windows
        /// waiting 2.5 s at shutdown for nothing, and the watches of such conditions ran for nothing.
        /// </summary>
        public List<Layer> TriggersWith(string kind)
        {
            var list = new List<Layer>();
            if (Layers != null) CollectLive(Layers, kind, list);
            return list;
        }

        /// <summary>Adds the packages' readings that triggers of the design which can become active ask for (TriggerKinds.ReadingOf).</summary>
        public void AddLiveReadings(HashSet<string> into)
        {
            var triggers = new List<Layer>();
            if (Layers != null) CollectLive(Layers, null, triggers);
            foreach (Layer l in triggers)
                if (l.Conditions != null)
                    foreach (TriggerCondition c in l.Conditions)
                    {
                        string form, id = c != null ? TriggerKinds.ReadingOf(c.Kind, out form) : null;
                        if (id != null) into.Add(id);
                    }
        }

        // the live triggers with this condition kind; null = every one
        static void CollectLive(List<Layer> layers, string kind, List<Layer> into)
        {
            foreach (Layer l in layers)
            {
                if (l == null || !l.Enabled || !l.IsGroup) continue;   // an effect layer holds no trigger; a switched-off group none that can fire
                if (l.IsTrigger && (kind == null || l.HasCondition(kind))) into.Add(l);
                if (l.Children != null) CollectLive(l.Children, kind, into);
            }
        }

        /// <summary>Removes a layer (anywhere) from the tree; false when it was not found.</summary>
        public bool RemoveLayer(string id)
        {
            List<Layer> list = ListOf(id);
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++) if (list[i] != null && list[i].Id == id) { list.RemoveAt(i); return true; }
            return false;
        }
    }

    /// <summary>
    /// A named set of designs, one per zone by zone id (Zones: the three standard zones always, any other zone once it
    /// has a design of its own). The conditional lighting (start-up, screen off, on battery, a game running…) lives
    /// inside the designs as trigger layers (Layer.IsTrigger).
    /// </summary>
    public class Profile
    {
        /// <summary>The profile format this app writes: 2 (the zones sit in Zones by id).</summary>
        public const int CurrentFormat = 2;

        /// <summary>
        /// The format this app writes (CurrentFormat), in every profile it makes or reads: the constructor sets it and
        /// AppStore.ParseProfile sets it again on every file it reads. It never tells the format a
        /// file was written in. Written into every file, for a later reader.
        /// </summary>
        public int FormatVersion { get; set; }
        public string Name { get; set; }
        public double MasterBrightness { get; set; }
        /// <summary>The Normal design of every zone, by zone id (the standard ones of ZoneIds and any other).</summary>
        public Dictionary<string, DeviceDesign> Zones { get; set; }

        public Profile()
        {
            FormatVersion = CurrentFormat;
            Name = "Profile";
            MasterBrightness = 1.0;
            Zones = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            foreach (string id in ZoneIds.Standard) Zones[id] = new DeviceDesign();
        }

        /// <summary>The design of a zone as the profile holds it; null when it has none.</summary>
        public DeviceDesign ZoneDesign(string zoneId)
        {
            if (Zones == null || zoneId == null) return null;
            DeviceDesign d;
            return Zones.TryGetValue(zoneId, out d) ? d : null;
        }

        public void SetZoneDesign(string zoneId, DeviceDesign d)
        {
            if (zoneId == null) return;
            if (Zones == null) Zones = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            Zones[zoneId] = d;
        }

        /// <summary>
        /// The design a zone shows: its own, else the one of the standard zone of its shape - a strip borrows the
        /// bar's, a point the logo's, a matrix the bar's, a second keyboard the keyboard's -, so a profile made on one
        /// laptop shows something on another. null when neither is there. (On the reference machine every zone is a
        /// standard one and has its own.)
        /// </summary>
        public DeviceDesign DesignFor(ZoneInfo zone)
        {
            if (zone == null) return null;
            return ZoneDesign(zone.Id) ?? ZoneDesign(ZoneIds.StandardFor(zone.Type));
        }

        /// <summary>The zones in a fixed order: the standard ones first (keyboard, bar, logo), then the others by id.</summary>
        public List<KeyValuePair<string, DeviceDesign>> OrderedZones()
        {
            var list = new List<KeyValuePair<string, DeviceDesign>>();
            if (Zones == null) return list;
            foreach (string id in ZoneIds.Standard) { DeviceDesign d; if (Zones.TryGetValue(id, out d)) list.Add(new KeyValuePair<string, DeviceDesign>(id, d)); }
            var others = new List<string>();
            foreach (string id in Zones.Keys) if (Array.IndexOf(ZoneIds.Standard, id) < 0) others.Add(id);
            others.Sort(StringComparer.Ordinal);
            foreach (string id in others) list.Add(new KeyValuePair<string, DeviceDesign>(id, Zones[id]));
            return list;
        }

        /// <summary>true when a layer that is switched on shows something of its own for the program in front (IFollowsProgram).</summary>
        public bool FollowsProgram()
        {
            foreach (KeyValuePair<string, DeviceDesign> z in OrderedZones())
                if (z.Value != null)
                    foreach (Layer l in z.Value.Flatten())
                    {
                        var fx = l.Enabled ? EffectRegistry.Get(l.EffectId) as IFollowsProgram : null;
                        if (fx != null && fx.NeedsProgram(new EffectParams(l.Params))) return true;
                    }
            return false;
        }

        /// <summary>true when any zone has an enabled trigger with this condition kind.</summary>
        public bool HasCondition(string kind)
        {
            foreach (KeyValuePair<string, DeviceDesign> z in OrderedZones()) if (z.Value != null && z.Value.HasCondition(kind)) return true;
            return false;
        }

        /// <summary>The enabled triggers of every zone that carry this condition kind.</summary>
        public List<Layer> TriggersWith(string kind)
        {
            var list = new List<Layer>();
            foreach (KeyValuePair<string, DeviceDesign> z in OrderedZones()) if (z.Value != null) list.AddRange(z.Value.TriggersWith(kind));
            return list;
        }

        /// <summary>The packages' readings the enabled triggers of every zone ask for, by id: what an evaluation reads (TriggerSnapshot.Readings).</summary>
        public HashSet<string> LiveReadings()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, DeviceDesign> z in OrderedZones()) if (z.Value != null) z.Value.AddLiveReadings(ids);
            return ids;
        }

        /// <summary>The trigger layer with this id in any zone, or null.</summary>
        public Layer FindTrigger(string id)
        {
            foreach (KeyValuePair<string, DeviceDesign> z in OrderedZones())
            {
                Layer l = z.Value != null ? z.Value.FindLayer(id) : null;
                if (l != null) return l.IsTrigger ? l : null;
            }
            return null;
        }

        public Profile Clone()
        {
            var p = new Profile();
            p.FormatVersion = FormatVersion;
            p.Name = Name; p.MasterBrightness = MasterBrightness;
            p.Zones = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);
            foreach (string id in ZoneIds.Standard) p.Zones[id] = new DeviceDesign();   // the standard zones exist in every profile
            foreach (KeyValuePair<string, DeviceDesign> z in OrderedZones()) p.Zones[z.Key] = z.Value != null ? z.Value.Clone() : new DeviceDesign();
            return p;
        }
    }

    /// <summary>A user-saved layer stack that appears in the library under "My animations".</summary>
    public class CustomAnimation
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>The shape of the zones it fits: the one it was made on.</summary>
        public ZoneType Shape { get; set; }
        public List<Layer> Layers { get; set; }
        public string Created { get; set; }   // ISO-8601

        public CustomAnimation()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "My animation";
            Layers = new List<Layer>();
            Created = DateTime.Now.ToString("s");
        }
    }

    /// <summary>
    /// "When this program is in the foreground, use this profile" (Settings > Profiles &amp; Schedule, Per-app profiles).
    /// </summary>
    public class AppRule
    {
        public string Process { get; set; }   // exe file name, e.g. "cs2.exe" (case-insensitive, ".exe" optional)
        public string Profile { get; set; }
    }

    /// <summary>Colors kept under a name, to be used in any effect's color list (ColorThemes).</summary>
    public class ColorTheme
    {
        public string Name { get; set; }
        public List<string> Colors { get; set; }   // "#rrggbb", in order
    }

    /// <summary>
    /// A timed action (Settings > Profiles &amp; Schedule, Schedule): at Time on the chosen Days, apply a profile / set the
    /// brightness / lights off or on.
    /// </summary>
    public class ScheduleEntry
    {
        public const string ActionProfile = "profile", ActionBrightness = "brightness", ActionLightsOff = "off", ActionLightsOn = "on";

        public string Time { get; set; }      // "HH:mm" local time
        public int Days { get; set; }         // bit 0 = Monday … bit 6 = Sunday; 127 = every day
        public string Action { get; set; }    // one of the Action* constants
        public string Value { get; set; }     // profile name / brightness percent

        public ScheduleEntry() { Time = "22:00"; Days = 127; Action = ActionBrightness; Value = "30"; }

        /// <summary>
        /// "H:mm" / "HH:mm" (0:00 .. 23:59) as its hour and minute; false (and 0:00) for anything else.
        /// The out values are set only for a time that is one: "99:99" gave 99 and 99 with false, and the schedule dialog
        /// opened with them. Moved here from the scheduler, so the settings' sanitising drops what it could not run.
        /// The hour one or two digits, the minutes two (Digits): int.TryParse with NumberStyles.Integer
        /// took "+7:-0" as 7:00 and "7:5" as 7:05, and the sanitising kept such a hand-written time.
        /// </summary>
        public static bool TryParseTime(string text, out int hour, out int minute)
        {
            hour = 0; minute = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Trim().Split(':');
            int h, m;
            if (parts.Length != 2 || !Digits(parts[0], 1, 2, out h) || !Digits(parts[1], 2, 2, out m) || h > 23 || m > 59) return false;
            hour = h; minute = m;
            return true;
        }

        /// <summary>
        /// A number written in minLength..maxLength ASCII digits and nothing else - no sign, no space,
        /// no other script's digits -: a clock time's hour or minutes (TryParseTime, and the time range of a trigger,
        /// TriggerKinds.ParseTimeRange). false (and 0) for anything else.
        /// </summary>
        internal static bool Digits(string s, int minLength, int maxLength, out int value)
        {
            value = 0;
            if (s == null || s.Length < minLength || s.Length > maxLength) return false;
            int v = 0;
            foreach (char c in s)
            {
                if (c < '0' || c > '9') return false;
                v = v * 10 + (c - '0');
            }
            value = v;
            return true;
        }

        /// <summary>true for one of the Action* constants (the actions the scheduler runs).</summary>
        public static bool IsKnownAction(string action)
        {
            return action == ActionProfile || action == ActionBrightness || action == ActionLightsOff || action == ActionLightsOn;
        }
    }

    public class AppSettings
    {
        // The one range of each setting a page offers as a slider or a window: the Settings page builds
        // its sliders from these, MainForm its smallest window, and AppStore.SanitizeSettings holds a file to them - a value
        // outside goes back to its default (a window below the floor: the floor), one between two steps to the nearest step.
        // The bounds differed (the cross-fade took 0..3000 ms at any step, the slider 0..2000 in steps of 50; the shuffle
        // 0..1440 minutes, the slider 0..180 in steps of 5), so a kept value was shown as another: a shuffle of 2 minutes
        // showed "0 min", which says "never".
        public const int FpsMin = 10, FpsMax = 60;
        public const int PreviewFpsMin = 5, PreviewFpsMax = 60;
        public const int TransitionMsMax = 2000, TransitionMsStep = 50;
        public const int ShuffleMinutesMax = 180, ShuffleMinutesStep = 5;
        /// <summary>
        /// The smallest color gain, a channel that is off; the gains go up to 1 in steps of GainStep, as the sliders' 0..100 %.
        /// It was 0.25 once: no limit of a controller, only a guess at what a white
        /// balance needs.
        /// </summary>
        public const double GainMin = 0, GainStep = 0.01;
        /// <summary>The smallest window's client area, in logical pixels - the measure WindowWidth / WindowHeight keep (MainForm.MinimumSize is its outer size).</summary>
        public const int MinWindowWidth = 1100, MinWindowHeight = 700;

        public string ActiveProfile { get; set; }
        // "Autostart" and "InstallPromptDone" went: both were written and never read - whether the app
        // starts with Windows is Windows' own entry (Installer.AutostartOn; a copy kept here went stale when the user
        // switched it off on Task Manager's Startup page), and nothing ever asked the install question. An older file that
        // still has them loads as before (unknown keys are left out).
        public bool StartMinimized { get; set; }
        public bool CloseToTray { get; set; }
        public bool MinimizeToTray { get; set; }
        public int Fps { get; set; }               // streaming fps of every zone (FpsMin..FpsMax; 60 by default)
        public int PreviewFps { get; set; }        // UI live view refresh (PreviewFpsMin..PreviewFpsMax)
        public string UiMotion { get; set; }       // the window's own animations: "off" / "fast" / "normal" / "slow"
        public string KeyLegends { get; set; }     // what the keyboard pictures print on the keys: "print" / "windows" / a built-in layout id
        public bool SetupDone { get; set; }        // the first start's welcome was gone through (before, the setup page)
        /// <summary>The welcome ended with lights that are not right yet, or before they could be checked: the main window says so until a later one ends well.</summary>
        public bool SetupOpen { get; set; }
        /// <summary>
        /// The welcome goes on after the restart that brings a newly chosen package's zones: at its check of the lights,
        /// with the keyboard package it had suggested, the one the user chose and the key of the controller whose lights they
        /// mapped ("" = none, each). Cleared as soon as it went on.
        /// </summary>
        public bool WelcomeGoesOn { get; set; }
        public string WelcomeSuggested { get; set; }
        public string WelcomePicked { get; set; }
        public string WelcomeMapped { get; set; }
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }
        public bool WindowMaximized { get; set; }
        public bool ReapplyOnResume { get; set; }  // 2 s after a resume: rescan, then each device's last state once more, unless written since the wake-up (RgbAppContext.AfterResume)
        /// <summary>Once a day the app asks the developer's site and GitHub for the newest version and tells of a newer one (Updates); the setup's switch, on by default.</summary>
        public bool LookForUpdates { get; set; }
        /// <summary>When it last asked (Unix seconds).</summary>
        public long UpdateLookedAt { get; set; }
        /// <summary>The newer version it told of last: each one is told once.</summary>
        public string UpdateTold { get; set; }
        /// <summary>The addresses that moved and that the user confirmed: the link's name on the developer's server -> the address (Link).</summary>
        public Dictionary<string, string> MovedLinks { get; set; }
        /// <summary>The new address for the question for new versions that the user did not confirm: the window asks about it by itself once.</summary>
        public string LinkRefused { get; set; }
        public bool FollowLedKeeper { get; set; }  // after each run of MSI's LEDKeeper, each device's last state once more (LedKeeperWatch; off by default)
        public bool DeveloperMode { get; set; }   // the Developers tab stands in the settings' list
        public bool LivePreview { get; set; }      // device pages: edits are sent to the hardware while editing (else only on Save)
        public int PowerOnLighting { get; set; }   // what the controllers hold while the app is not running (Windows shutdown → power-on, login screen): 0 dark (the default), 1 the Startup scene, 2 the normal lighting (in-device versions)
        /// <summary>
        /// The main brightness follows the brightness of the built-in screen, to the whole percent
        /// (SystemLevels.ScreenBrightnessRounded; RgbAppContext.ConfigureScreenFollow): the header's and the tray's sliders show it
        /// and cannot be moved meanwhile, "lights off" still darkens every zone. A zone may follow the screen by itself
        /// instead (DeviceDesign.FollowScreen). Off by default.
        /// </summary>
        public bool MasterFollowsScreen { get; set; }
        /// <summary>
        /// The keyboard's own light key, where a device has one a driver can take (ILightKey - Fn with
        /// F8 on the reference machine), steps the main brightness instead of the controllers' own, which the app does not see
        /// (RgbAppContext.ConfigureLightKey). On by default: without it the slider says 100% and the lights show a quarter.
        /// </summary>
        public bool LightKeyIsMain { get; set; }
        /// <summary>
        /// The options the app keeps for its drivers, by driver id: values someone set for a driver by hand, which only
        /// that driver understands (IDriverOptions, DriverHost.OptionsOf) - the app never reads them, never writes one
        /// on its own, and a driver cannot hand one back. For example the msi-ec driver's Fn lock register ("msi-ec":
        /// fnLockAddress / fnLockBit / fnLockOn).
        /// </summary>
        public Dictionary<string, Dictionary<string, object>> DriverOptions { get; set; }
        public string Language { get; set; }       // "" = Windows' display language at every start (the default; the app's L.Resolve), "en" = English, else a language pack's code ("tr")
        public int TransitionMs { get; set; }      // cross-fade between the designs of a streamed zone (0 = off; up to TransitionMsMax in steps of TransitionMsStep)
        /// <summary>
        /// The settings format this app writes (CurrentFormat; 1 to 4 were the formats of the time before the first
        /// public release), in every settings object it makes or reads: the constructor sets it and
        /// AppStore.SanitizeSettings sets it again on every file it reads. It never tells the format a file was written
        /// in: AppStore.ParseSettings reads that from the file's own number. Written into every file, for a later
        /// reader.
        /// </summary>
        public int FormatVersion { get; set; }
        public const int CurrentFormat = 5;
        /// <summary>
        /// Color correction (white balance) per zone id: output gain 0..1 per channel. A zone gets its entry the
        /// first time the app shows it (SeeZone: the correction its device package gives, else none); from then on
        /// it is the user's (Settings › Color correction). A zone without an entry is not corrected.
        /// </summary>
        public Dictionary<string, ZoneGain> ColorCorrection { get; set; }

        /// <summary>The gain entry of a zone, made (at 100 %) when it has none yet.</summary>
        public ZoneGain GainOf(string zoneId)
        {
            if (ColorCorrection == null) ColorCorrection = new Dictionary<string, ZoneGain>(StringComparer.Ordinal);
            ZoneGain g;
            if (!ColorCorrection.TryGetValue(zoneId, out g) || g == null) { g = new ZoneGain(); ColorCorrection[zoneId] = g; }
            return g;
        }

        /// <summary>The gain entry of a zone, or 100 % when it has none (nothing is made).</summary>
        public ZoneGain GainOr(string zoneId)
        {
            ZoneGain g;
            return ColorCorrection != null && ColorCorrection.TryGetValue(zoneId, out g) && g != null ? g : new ZoneGain();
        }

        /// <summary>
        /// A zone the app shows: the first time, its entry is made with the color
        /// correction its device package gives - its maker's values (e.g. the reference machine's keyboard: red 40 %,
        /// green 63 %, blue 100 %; at first blue 50 %, matched to the bar by eye) -, else at 100 %.
        /// An entry that is there stays: the user's value always wins. true when the entry is new (the settings need
        /// saving).
        /// </summary>
        public bool SeeZone(ZoneInfo zone)
        {
            if (zone == null) return false;
            if (ColorCorrection == null) ColorCorrection = new Dictionary<string, ZoneGain>(StringComparer.Ordinal);
            ZoneGain g;
            if (ColorCorrection.TryGetValue(zone.Id, out g) && g != null) return false;
            ColorCorrection[zone.Id] = DevicePackages.DefaultGain(zone) ?? new ZoneGain();
            return true;
        }
        // automation
        /// <summary>The color themes the user saved (the ready ones are ColorThemes').</summary>
        public List<ColorTheme> ColorThemes { get; set; }
        public bool AppRulesEnabled { get; set; }
        public List<AppRule> AppRules { get; set; }
        public bool ScheduleEnabled { get; set; }
        public bool ScheduleCatchUp { get; set; }  // apply the last entry that was missed: at start-up the day's, after a wake from sleep the one due while asleep (Scheduler)
        /// <summary>
        /// The due moment of the last timed actions the schedule ran, UTC ("2026-10-02T21:00:00Z"; ""
        /// for none): the start's catch-up applies only what fell due after it. Without it a restart of the app's own (a
        /// language, an update, the rights, a restore) ran the day's latest action again, over what the user had set since.
        /// Or the moment the schedule was last changed, when that is later (the app's
        /// Scheduler.MarkSeen): an action added with a time already past is no missed one.
        /// </summary>
        public string ScheduleLastRun { get; set; }
        public List<ScheduleEntry> Schedule { get; set; }
        public int ShuffleMinutes { get; set; }    // 0 = off; up to ShuffleMinutesMax in steps of ShuffleMinutesStep
        public bool ShuffleRandom { get; set; }
        // global hotkeys ("Ctrl+Alt+F9"; empty = none)
        public string HotkeyNextProfile { get; set; }
        public string HotkeyPrevProfile { get; set; }
        public string HotkeyToggleLights { get; set; }
        public string HotkeyBrightnessUp { get; set; }
        public string HotkeyBrightnessDown { get; set; }
        public string HotkeyToggleAutomation { get; set; }
        public bool CommandServer { get; set; }    // named-pipe command server for the command line / scripts
        public bool HighPriority { get; set; }     // process priority class High (keeps the lighting smooth under a heavy game)
        public bool RunAsAdmin { get; set; }       // relaunch elevated; the logon task runs with the highest privileges
        /// <summary>The devices this machine has shown (DeviceKeys): at boot a controller can enumerate seconds after the others, and the start-up waits for it only where one is expected; three sessions in a row that never see it take it off (MissedSessions).</summary>
        public List<string> SeenDevices { get; set; }
        /// <summary>
        /// By device key, for a device of SeenDevices: how many sessions in a row - each of a
        /// minute or more - it was not there in (RgbAppContext.ForgetDevicesNotSeen); a session that sees it breaks the
        /// row. The third one takes it off SeenDevices. One session without it did that until then: the bar + logo
        /// controller missed once was not waited for at the next boot, where it comes seconds after the keyboard.
        /// </summary>
        public Dictionary<string, int> MissedSessions { get; set; }
        /// <summary>
        /// The device package the user chose for a controller (device key → package id; AppContext.RememberChoice: a
        /// controller's Check answered yes or its "Choose another" - Settings › Hardware, the setup page -, the LED mapping
        /// tool's install): recognition keeps it on this machine from the next start on (ChoiceReason.Remembered).
        /// </summary>
        public Dictionary<string, string> DeviceChoices { get; set; }
        /// <summary>
        /// The lights the user does not
        /// use: a controller's device key - all of its lights -, or the key, "/" and a zone's id in its package. They get no zone
        /// (DeviceManager.Build), so nothing tests, shows or lights them; the setup takes them again (AppContext.UseLights).
        /// </summary>
        public List<string> UnusedLights { get; set; }

        public AppSettings()
        {
            FormatVersion = CurrentFormat;
            ColorCorrection = new Dictionary<string, ZoneGain>(StringComparer.Ordinal);
            SeenDevices = new List<string>();
            MissedSessions = new Dictionary<string, int>(StringComparer.Ordinal);
            DeviceChoices = new Dictionary<string, string>(StringComparer.Ordinal);
            UnusedLights = new List<string>();
            MovedLinks = new Dictionary<string, string>(StringComparer.Ordinal);
            LinkRefused = "";
            ActiveProfile = DefaultProfile.Name;
            StartMinimized = false;
            CloseToTray = true;
            MinimizeToTray = false;
            Fps = 60;
            PreviewFps = Fps;   // as many as the lights get; it was 20
            UiMotion = "normal";
            KeyLegends = "print";
            PowerOnLighting = 0;   // dark; it was the start-up animation, which the controllers repeat until the app runs - in the BIOS too
            MasterFollowsScreen = false;
            LightKeyIsMain = true;
            DriverOptions = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            SetupDone = false;
            WelcomeSuggested = WelcomePicked = WelcomeMapped = "";
            WindowWidth = 1280;
            // 880 logical px high: the first window's zone page has room for its right column, the
            // zone's settings and its buttons (416 logical px on the keyboard page: it gets half of the page's height, and its
            // gaps give up to 42 px - DevicePage.LayoutRight). At 800 it had 354 and scrolled, "Picture to keys" cut in half
            // and "Copy design" out of sight, in the window a new user sees first. A screen with less room fits the window
            // to its work area (MainForm.OnLoad); a saved size is the user's and stays.
            WindowHeight = 880;
            WindowMaximized = false;
            ReapplyOnResume = true;
            LookForUpdates = true;   // on, and asked in the setup
            UpdateTold = "";
            FollowLedKeeper = false;   // measured on the reference machine: no run of MSI's LEDKeeper sent the controllers anything any more, and the app's own write after each blinked the lights
            DeveloperMode = false;
            LivePreview = true;
            Language = "";
            TransitionMs = 400;
            // no color correction here: a zone gets the one of its device package the first time it is shown (SeeZone;
            // e.g. the reference machine's keyboard: its maker's red 40 %, green 63 %, blue 100 %)
            AppRulesEnabled = true;
            AppRules = new List<AppRule>();
            ColorThemes = new List<ColorTheme>();
            ScheduleEnabled = true;
            ScheduleCatchUp = false;
            ScheduleLastRun = "";
            Schedule = new List<ScheduleEntry>();
            ShuffleMinutes = 0;
            ShuffleRandom = false;
            HotkeyNextProfile = ""; HotkeyPrevProfile = ""; HotkeyToggleLights = ""; HotkeyBrightnessUp = ""; HotkeyBrightnessDown = ""; HotkeyToggleAutomation = "";
            CommandServer = true;
            HighPriority = false;
            RunAsAdmin = false;
        }
    }

    /// <summary>The color correction of one zone: the share of each channel that is let through (0..1).</summary>
    public class ZoneGain
    {
        public double R { get; set; }
        public double G { get; set; }
        public double B { get; set; }
        public ZoneGain() { R = 1; G = 1; B = 1; }
    }
}
