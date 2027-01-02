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
using System.Collections.Generic;
using RgbManagerForMsiLaptops.Engine;

namespace RgbManagerForMsiLaptops.App
{
    // "rmfml <zone> ...": the layers of a zone. Every change goes the way a page's Save goes (RgbAppContext.CommitDesign):
    // into the active profile, or into a copy of it when that one is built in.
    sealed partial class Commands
    {
        // ------------------------------------------------------------------ which zone

        /// <summary>The word a zone is called by here: its id, the one word for every language.</summary>
        static string ShortName(ZoneInfo z) { return z.Id; }

        string ZoneNames()
        {
            var l = new List<string>();
            foreach (ZoneInfo z in _app.Loop.Zones) l.Add(ShortName(z));
            return l.Count > 0 ? string.Join(", ", l) : "-";
        }

        /// <summary>
        /// The zones a word means: "all", an id, a zone's name in the app's language, the beginning of one that fits one zone; null
        /// for none. The word as it was typed, and a name in the app's language compared as that
        /// language compares (L.Compare, L.Begins), as everywhere else the commands read the app's words.
        /// </summary>
        List<ZoneInfo> ZonesNamed(string word)
        {
            List<ZoneInfo> zones = _app.Loop.Zones;
            if (Is(word, "all")) return zones.Count > 0 ? new List<ZoneInfo>(zones) : throw new CommandException(L.T("No lights were found. What to do: rmfml setup"));
            foreach (ZoneInfo z in zones) if (Is(z.Id, word) || L.Compare(ZoneText.Label(z), word) == 0) return new List<ZoneInfo> { z };
            List<ZoneInfo> begins = zones.FindAll(z => z.Id.StartsWith(word, StringComparison.OrdinalIgnoreCase) || L.Begins(L.InSentence(ZoneText.Label(z)), word));
            return begins.Count == 1 && word.Length >= 2 ? begins : null;
        }

        void Zones()
        {
            var rows = new List<string[]>();
            foreach (ZoneInfo z in _app.Loop.Zones)
                rows.Add(new[] { _out.Bold(ShortName(z)), ZoneText.Card(z), L.Count(z.Leds.Length, "1 LED", "{0} LEDs"), _app.ZonePresent(z.Id) ? _out.Good(L.T("connected")) : _out.Bad(L.T("not connected")) });
            if (rows.Count == 0) throw new CommandException(L.T("No lights were found. What to do: rmfml setup"));
            _out.Table(rows);
        }

        // ------------------------------------------------------------------ what with it

        static readonly string[] OneColorVerbs = { "", "on", "off", "brightness", "undo" };

        void Zone(ZoneInfo z, List<string> args, bool several)
        {
            string verb = args.Count == 0 ? "" : args[0].ToLowerInvariant();
            List<string> rest = args.Count == 0 ? args : args.GetRange(1, args.Count - 1);
            DeviceDesign d = _app.GetDesign(z.Id);
            // a light with one color of its own takes no layers
            if (DevicePackages.FixedColor(z) != null && Array.IndexOf(OneColorVerbs, verb) < 0)
                throw new CommandException(L.F("{0} has one color of its own: only its brightness can be changed.", ZoneText.Label(z)));
            switch (verb)
            {
                case "": if (several) _out.Head(ShortName(z)); ShowZone(z, d); return;
                case "on": case "off": d.Enabled = verb == "on"; break;
                case "brightness": ZoneBrightness(d, rest); break;
                case "mode": if (rest.Count == 0) { _out.Line(d.Mode.ToString().ToLowerInvariant()); return; } ZoneMode(d, rest[0]); break;
                case "color": if (rest.Count != 1) throw Usage("<zone> color red"); Effect(z, d, new List<string> { "static", "color=" + rest[0] }, false); break;
                case "effect": Effect(z, d, rest, false); break;
                case "add": Effect(z, d, rest, true); break;
                case "set": SetLayer(z, d, rest); break;
                case "remove": case "delete": { Layer l = LayerAt(d, rest); d.ListOf(l.Id).Remove(l); break; }
                case "duplicate": { Layer l = LayerAt(d, rest); List<Layer> list = d.ListOf(l.Id); list.Insert(list.IndexOf(l) + 1, l.CloneFresh()); break; }
                case "copy": CopyTo(z, d, rest); return;
                case "hide": case "show": LayerAt(d, rest).Enabled = verb == "show"; break;
                case "move": MoveLayer(d, rest); break;
                case "clear": d.Layers.Clear(); break;
                case "paint": Paint(z, d, rest); break;
                case "when": When(z, d, rest); break;
                case "undo": Undo(z); return;
                default: throw new CommandException(L.F("\"{0}\" is nothing a zone can do. What it can: rmfml help", args[0]), 2);
            }
            Commit(z, d);
            if (several) { _out.Line(ShortName(z) + ": " + ZoneLine(z, d)); return; }
            ShowZone(z, d);
        }

        /// <summary>"keyboard copy bar": the layers on other zones, as the page's "Copy design" makes them.</summary>
        void CopyTo(ZoneInfo z, DeviceDesign d, List<string> args)
        {
            List<ZoneInfo> to = args.Count == 1 ? ZonesNamed(args[0]) : null;
            if (to == null) throw Usage("<zone> copy <other zone>");
            to.Remove(to.Find(x => x.Id == z.Id));
            if (to.Count == 0) throw Usage("<zone> copy <other zone>");
            // every copy is made before the first is used: "all" stopped at a zone that can show none of it, with others changed and not named
            var copies = new List<DeviceDesign>(); var done = new List<string>();   // (a copy without a layer is null: that zone stays as it is)
            foreach (ZoneInfo target in to)
            {
                int copied, skipped;
                DeviceDesign copy = DevicePage.CopyFor(_app, z, d, target, out copied, out skipped);   // (none of it for a light with a color of its own)
                copies.Add(copied > 0 ? copy : null);
                string layers = L.Count(copied, "1 layer", "{0} layers");
                done.Add(copied == 0 ? ZoneText.Label(target) + ": " + L.T("None of these layers can be shown on that zone.")
                         : skipped > 0 ? L.F("{0} copied to the {1}; {2} left out because that zone cannot show them.", layers, ZoneText.InSentence(target), L.Count(skipped, "1 layer", "{0} layers"))
                         : L.F("{0} copied to the {1}.", layers, ZoneText.InSentence(target)));
            }
            if (!copies.Exists(c => c != null)) throw new CommandException(L.T("None of these layers can be shown on that zone."));
            for (int i = 0; i < to.Count; i++) { if (copies[i] != null) Commit(to[i], copies[i]); _out.Line(done[i]); }
        }

        // the designs before the last command, by profile and zone: what "undo" brings back (kept while the app runs). By the
        // profile too: "undo" after a change of profile put the lighting of the one left into the new one
        static readonly Dictionary<string, DeviceDesign> _before = new Dictionary<string, DeviceDesign>(StringComparer.Ordinal);

        string UndoKey(ZoneInfo z) { return _app.CurrentProfileName + "\n" + z.Id; }

        void Commit(ZoneInfo z, DeviceDesign d)
        {
            if (_app.AutomationBlocked) throw new CommandException(L.T("A page of the app's window has edits that are not saved yet: save or cancel them first."));
            DeviceDesign was = _app.GetDesign(z.Id);
            AppStore.NormalizeDesign(d);
            _app.CommitDesign(z.Id, d);
            _before[UndoKey(z)] = was;   // (last: a built-in profile is changed as a copy of it, which is in use from now on)
        }

        void Undo(ZoneInfo z)
        {
            DeviceDesign d;
            if (!_before.TryGetValue(UndoKey(z), out d)) throw new CommandException(L.T("There is nothing to undo here."));
            Commit(z, d.Clone());
            ShowZone(z, d);
        }

        // ------------------------------------------------------------------ show

        void ShowZone(ZoneInfo z, DeviceDesign d)
        {
            string light = !d.Enabled ? OnOff(false) : OnOff(true) + "  " + (d.FollowMaster ? L.F("the main brightness, {0}", Typed.Percent(_app.MasterBrightness)) : d.FollowScreen ? L.T("as bright as the screen") : Typed.Percent(d.Brightness));
            if (DevicePackages.FixedColor(z) != null) { _out.Line(_out.Bold(ZoneText.Card(z)) + "  " + light); return; }
            _out.Line(_out.Bold(ZoneText.Card(z)) + "  " + light + "  " + _out.Dim("mode " + d.Mode.ToString().ToLowerInvariant()));
            if (d.Layers.Count == 0) { _out.Line("  " + L.T("no layer: the zone is dark")); return; }
            var rows = new List<string[]>();
            Rows(z, d.Layers, "", rows);
            _out.Table(rows);
        }

        /// <summary>The layers as the window lists them: the top one first, as number 1 (the list itself runs from the bottom up).</summary>
        void Rows(ZoneInfo z, List<Layer> layers, string before, List<string[]> rows)
        {
            for (int i = layers.Count - 1; i >= 0; i--)
            {
                Layer l = layers[i];
                string number = before + Typed.Place(layers.Count - 1 - i);
                var what = new List<string>();
                if (l.IsGroup) what.Add(RunShown(l));
                else
                {
                    IEffect fx = EffectRegistry.Get(l.EffectId);
                    if (fx != null)
                        foreach (ParamSpec p in EffectRegistry.ParamsFor(fx, z, L.Code))
                        {
                            object v;
                            if (p.Key == null || p.Type == ParamType.Note || p.Type == ParamType.Action || p.Type == ParamType.KeyMap || p.Type == ParamType.Frames || !l.Params.TryGetValue(p.Key, out v) || Json.ValueEquals(v, p.Default)) continue;
                            what.Add(_out.Dim(p.Key + "=") + CommandValues.Shown(p, v, _out));
                        }
                }
                if (l.PaintsNothing) what.Add("keys=" + L.T("none"));
                else if (l.Mask != null) what.Add(L.Count(l.Mask.Count, "1 LED", "{0} LEDs"));
                if (l.Opacity < 0.995) what.Add("opacity=" + Typed.Percent(l.Opacity));
                if (l.Blend == BlendMode.Add) what.Add("blend=add");
                if (!l.Enabled) what.Add(_out.Bad(L.T("hidden")));
                string id = l.IsGroup ? "" : _out.Dim(l.EffectId);
                rows.Add(new[] { _out.Dim(number), LayerName(l), id, string.Join("  ", what) });
                if (l.Children != null && l.Children.Count > 0) Rows(z, l.Children, number + ".", rows);
            }
        }

        static string RunShown(Layer l)
        {
            if (l.IsSequence) return l.Run == TriggerRun.Once ? "for=once" : "for=" + Typed.Seconds(l.RunValue);
            switch (l.Run)
            {
                case TriggerRun.Once: return "for=once";
                case TriggerRun.Times: return "for=" + Typed.Times(l.RunValue);
                case TriggerRun.Seconds: return "for=" + Typed.Seconds(l.RunValue);
                default: return "for=while";
            }
        }

        /// <summary>The layer a number names: "2", "1.3" for the third inside the first.</summary>
        static Layer LayerAt(DeviceDesign d, List<string> args)
        {
            if (args.Count == 0) throw new CommandException(L.T("Which layer? Its number stands before it: rmfml <zone>"), 2);
            List<Layer> list = d.Layers;
            Layer l = null;
            foreach (string part in args[0].Split('.'))
            {
                if (list == null) throw new CommandException(L.F("Layer {0} has no layers inside.", args[0]), 2);
                l = list[list.Count - 1 - Place(part, list.Count, L.T("layer"), L.T("layers"))];
                list = l.Children;
            }
            return l;
        }

        // ------------------------------------------------------------------ change

        void ZoneBrightness(DeviceDesign d, List<string> args)
        {
            if (args.Count != 1) throw Usage("<zone> brightness 40 | main | screen");
            d.FollowMaster = Is(args[0], "main");
            d.FollowScreen = Is(args[0], "screen");
            if (!d.FollowMaster && !d.FollowScreen) d.Brightness = CommandValues.Percent(args[0], d.Brightness * 100) / 100.0;
        }

        static void ZoneMode(DeviceDesign d, string mode)
        {
            string m = CommandValues.Choice("mode", mode, new[] { "auto", "software", "hardware" }, null);
            d.Mode = m == "auto" ? RenderMode.Auto : m == "software" ? RenderMode.Software : RenderMode.Hardware;
        }

        /// <summary>The effects one can name in a command: not the two made of what is drawn or chosen in the window, a frame animation and a picture.</summary>
        static List<IEffect> ByName(ZoneInfo z)
        {
            var l = new List<IEffect>(z != null ? EffectRegistry.For(z.Type) : EffectRegistry.All);
            l.RemoveAll(e => e is PictureEffect || e is FramesEffect);
            return l;
        }

        /// <summary>An effect by its id, its name in the app's language or in English, or the beginning of one that fits one effect.</summary>
        IEffect EffectNamed(string text, ZoneInfo z)
        {
            List<IEffect> all = ByName(z);
            string s = text.Trim().Replace("-", "").Replace(" ", "").Replace("_", "");
            var begins = new List<IEffect>();
            foreach (IEffect e in all)
            {
                string name = e.Name.Replace(" ", "").Replace("-", ""), shown = L.T(e.Name).Replace(" ", "").Replace("-", "");
                if (Is(e.Id, s) || Is(name, s) || L.Compare(shown, s) == 0) return e;
                if (s.Length > 1 && (e.Id.StartsWith(s, StringComparison.OrdinalIgnoreCase) || name.StartsWith(s, StringComparison.OrdinalIgnoreCase) || L.Begins(shown, s))) begins.Add(e);
            }
            if (begins.Count == 1) return begins[0];
            if (begins.Count > 1) throw new CommandException(L.F("\"{0}\" could be {1}.", text, string.Join(", ", begins.ConvertAll(e => e.Id))), 2);
            foreach (IEffect e in ByName(null))
                if (z != null && (Is(e.Id, s) || Is(e.Name.Replace(" ", ""), s))) throw new CommandException(L.F("{0} is no effect for the {1}.", L.T(e.Name), ZoneText.InSentence(z)));
            var ids = new List<string>();
            foreach (IEffect e in all) ids.Add(e.Id);
            throw new CommandException(CommandValues.Sentences(L.F("There is no effect called \"{0}\".", text), CommandValues.DidYouMean(text, ids), L.T("All of them: rmfml effects")), 2);
        }

        /// <summary>"comet speed=2 keys=wasd" as a layer.</summary>
        Layer NewLayer(ZoneInfo z, List<string> args)
        {
            List<string> words; List<KeyValuePair<string, string>> settings;
            Split(args, out words, out settings);
            if (words.Count == 0) throw new CommandException(CommandValues.Sentences(L.T("Which effect?"), L.T("All of them: rmfml effects")), 2);
            var l = new Layer();
            IEffect fx = EffectNamed(string.Join(" ", words), z);
            string why;
            if (Capabilities.WantsRights(fx, out why)) throw new CommandException(CommandValues.Sentences(L.T(why), L.T("Needs administrator rights.")));
            l.EffectId = fx.Id;
            l.Params = EffectParams.WithDefaults(null, fx.Params);
            Apply(z, l, settings);
            return l;
        }

        void Effect(ZoneInfo z, DeviceDesign d, List<string> args, bool onTop)
        {
            Layer l = NewLayer(z, args);
            // "effect": the lighting the zone has goes, its triggers stay - a warning at a low battery is not the effect's to take
            if (!onTop) d.Layers.RemoveAll(x => x == null || !x.IsTrigger);
            d.Layers.Insert(UnderTriggers(d), l);
            d.Enabled = true;
        }

        /// <summary>Where a new layer goes: over all the zone has, under the triggers that lie on top of it.</summary>
        static int UnderTriggers(DeviceDesign d) { return d.Layers.FindLastIndex(x => x != null && !x.IsTrigger) + 1; }

        void SetLayer(ZoneInfo z, DeviceDesign d, List<string> args)
        {
            Layer l = LayerAt(d, args);
            List<string> words; List<KeyValuePair<string, string>> settings;
            Split(args.GetRange(1, args.Count - 1), out words, out settings);
            if (words.Count > 0 || settings.Count == 0) throw Usage("<zone> set 1 speed=2 color=red");
            Apply(z, l, settings);
        }

        /// <summary>Settings typed for a layer: the ones every layer has, then its effect's.</summary>
        void Apply(ZoneInfo z, Layer l, List<KeyValuePair<string, string>> settings)
        {
            string v;
            if ((v = Take(settings, "keys")) != null || (v = Take(settings, "leds")) != null) l.Mask = Is(v, "none") ? new List<int>() : CommandValues.Leds(z, v);
            if ((v = Take(settings, "opacity")) != null) l.Opacity = CommandValues.Percent(v, l.Opacity * 100) / 100.0;
            if ((v = Take(settings, "blend")) != null) l.Blend = CommandValues.Choice("blend", v, new[] { "normal", "add" }, null) == "add" ? BlendMode.Add : BlendMode.Normal;
            if ((v = Take(settings, "name")) != null) l.Name = v.Length == 0 ? null : v;
            if ((v = Take(settings, "enter")) != null) l.Enter = CommandValues.Transition("enter", v, z.Type);
            if ((v = Take(settings, "exit")) != null) l.Exit = CommandValues.Transition("exit", v, z.Type);
            if (l.IsGroup && (v = Take(settings, "for")) != null) Run(l, v);
            IEffect fx = l.IsGroup ? null : EffectRegistry.Get(l.EffectId);
            ParamSpec[] specs = fx != null ? EffectRegistry.ParamsFor(fx, z, L.Code) : new ParamSpec[0];
            foreach (KeyValuePair<string, string> s in settings)
            {
                Predicate<ParamSpec> real = x => x.Key != null && x.Type != ParamType.Note && x.Type != ParamType.Action;
                ParamSpec p = Array.Find(specs, x => real(x) && (Is(x.Key, s.Key) || Is((x.Label ?? "").Replace(" ", ""), s.Key) || L.Compare(L.T(x.Label ?? "").Replace(" ", ""), s.Key) == 0));
                // "color" where the effect has "colors", and the other way round
                if (p == null) p = Array.Find(specs, x => real(x) && Is(x.Key.TrimEnd('s'), s.Key.TrimEnd('s')));
                if (p == null) throw new CommandException(CommandValues.Sentences(L.F("{0} has no setting \"{1}\".", LayerName(l), s.Key), CommandValues.DidYouMean(s.Key, KeysOf(specs).Split(", ")), L.F("Its settings: {0}", KeysOf(specs))), 2);
                l.Params[p.Key] = CommandValues.Param(p, s.Value, _app.Settings);
            }
        }

        static string KeysOf(ParamSpec[] specs)
        {
            var l = new List<string>();
            foreach (ParamSpec p in specs) if (p.Key != null && p.Type != ParamType.Note && p.Type != ParamType.Action) l.Add(p.Key);
            return l.Count > 0 ? string.Join(", ", l) : "-";
        }

        void MoveLayer(DeviceDesign d, List<string> args)
        {
            Layer l = LayerAt(d, args);
            if (args.Count != 2 || (!Is(args[1], "up") && !Is(args[1], "down"))) throw Usage("<zone> move 2 up | down");
            List<Layer> list = d.ListOf(l.Id);
            int at = list.IndexOf(l), to = Is(args[1], "up") ? at + 1 : at - 1;
            if (to < 0 || to >= list.Count) throw new CommandException(Is(args[1], "up") ? L.T("It is the top layer already.") : L.T("It is the lowest layer already."));
            list.RemoveAt(at); list.Insert(to, l);
        }

        /// <summary>
        /// "paint esc,wasd=red rest=black": a static layer of those keys for each color, on top of the rest - the same the window
        /// makes of selected keys and a Static color. A key has the color it was given last; one painted before in the same
        /// color gets its keys too, and "rest" is a layer of the whole zone under them.
        /// </summary>
        void Paint(ZoneInfo z, DeviceDesign d, List<string> args)
        {
            if (args.Count == 0) throw Usage("<zone> paint esc,wasd=red rest=black");
            Predicate<Layer> painted = x => x != null && x.EffectId == "static" && x.Mask != null && x.Enabled && x.Opacity >= 0.995 && x.Blend == BlendMode.Normal;
            foreach (string a in args)
            {
                int eq = a.LastIndexOf('=');   // ("==red": the key "=")
                if (eq <= 0) throw Usage("<zone> paint esc,wasd=red rest=black");
                string color = CommandValues.ColorOrThrow(a.Substring(eq + 1)), which = a.Substring(0, eq);
                List<int> leds = Is(which, "rest") ? null : CommandValues.Leds(z, which);   // null: the whole zone
                if (leds == null)
                {
                    int lowest = d.Layers.FindIndex(painted), under = (lowest < 0 ? UnderTriggers(d) : lowest) - 1;
                    Layer ground = under >= 0 && d.Layers[under].EffectId == "static" && d.Layers[under].Mask == null && !d.Layers[under].IsGroup ? d.Layers[under] : null;
                    if (ground != null) ground.Params["color"] = color; else d.Layers.Insert(under + 1, Still(color, null));
                    continue;
                }
                foreach (Layer l in d.Layers.FindAll(painted)) l.Mask.RemoveAll(leds.Contains);
                d.Layers.RemoveAll(x => painted(x) && x.Mask.Count == 0);
                Layer same = d.Layers.Find(x => painted(x) && x.Params.TryGetValue("color", out object had) && Is(had as string, color));
                if (same == null) { d.Layers.Insert(UnderTriggers(d), Still(color, leds)); continue; }
                same.Mask.AddRange(leds); same.Mask.Sort();
            }
        }

        static Layer Still(string color, List<int> leds)
        {
            var l = new Layer();
            l.EffectId = "static";
            l.Params["color"] = color;
            if (leds != null) { l.Mask = new List<int>(leds); l.Mask.Sort(); }
            return l;
        }

        // ------------------------------------------------------------------ triggers

        static void Run(Layer l, string text)
        {
            string t = text.Trim().ToLowerInvariant();
            double v;
            if (t == "while" && l.IsTrigger) { l.Run = TriggerRun.While; return; }
            if (t == "once") { l.Run = TriggerRun.Once; return; }
            if (l.IsTrigger && t.EndsWith("x", StringComparison.Ordinal) && CommandValues.Number(t, out v)) { l.Run = TriggerRun.Times; l.RunValue = TriggerRun.ClampValue(TriggerRun.Times, v); return; }
            if (!t.EndsWith("x", StringComparison.Ordinal) && CommandValues.Number(t, out v) && v > 0) { l.Run = TriggerRun.Seconds; l.RunValue = l.IsTrigger ? TriggerRun.ClampValue(TriggerRun.Seconds, v) : TriggerRun.ClampStepSeconds(v); return; }
            throw new CommandException(l.IsTrigger ? L.T("for is: while (as long as it lasts), once, 3x (passes) or 10s (seconds).") : L.T("for is: once (a pass of each step) or 10s (seconds)."), 2);
        }

        /// <summary>"when batteryBelow=20 and onBattery effect breathing color=red for=once"</summary>
        void When(ZoneInfo z, DeviceDesign d, List<string> args)
        {
            int at = args.FindIndex(a => Is(a, "effect"));
            if (at < 1 || at == args.Count - 1) throw Usage("<zone> when batteryBelow=20 and onBattery effect breathing color=red for=while");
            Layer t = Layer.NewTrigger(null);
            for (int i = 0; i < at; i++)
            {
                if (Is(args[i], "and")) continue;
                int eq = args[i].IndexOf('=');
                t.Conditions.Add(Condition(eq < 0 ? args[i] : args[i].Substring(0, eq), eq < 0 ? null : args[i].Substring(eq + 1)));
            }
            List<string> effect = args.GetRange(at + 1, args.Count - at - 1);
            string run = null;
            int f = effect.FindIndex(a => a.StartsWith("for=", StringComparison.OrdinalIgnoreCase));
            if (f >= 0) { run = effect[f].Substring(4); effect.RemoveAt(f); }
            t.Children.Add(NewLayer(z, effect));
            Run(t, run ?? (t.Conditions.TrueForAll(c => TriggerKinds.IsEvent(c.Kind)) ? "once" : "while"));
            d.Layers.Add(t);   // on top: what it shows, it shows over the rest
        }

        TriggerCondition Condition(string kind, string value)
        {
            string[] all = TriggerKinds.Offered();
            string k = CommandValues.Choice(L.T("a condition"), kind, all, null);
            var c = new TriggerCondition(k, TriggerKinds.DefaultText(k), TriggerKinds.DefaultValue(k));
            switch (TriggerKinds.ParamOf(k))
            {
                case TriggerParam.None: if (value != null) throw new CommandException(L.F("{0} takes no value.", k), 2); break;
                case TriggerParam.Number:
                    {
                        double v, min, max, step; int decimals;
                        TriggerKinds.NumberRange(k, out min, out max, out step, out decimals);
                        if (value == null || !CommandValues.Number(value, out v) || v < min || v > max) throw new CommandException(L.F("{0} is a number from {1} to {2}.", k, L.Num(min, "0.##"), L.Num(max, "0.##", TriggerKinds.NumberUnit(k))), 2);
                        c.Value = v;
                        break;
                    }
                case TriggerParam.Flag: if (value != null) c.Value = (CommandValues.Switch(value) ?? throw new CommandException(L.F("{0} is on or off.", k), 2)) ? 1 : 0; break;
                case TriggerParam.Program: if (string.IsNullOrWhiteSpace(value)) throw new CommandException(L.F("{0} needs a program: {0}=game.exe", k), 2); c.Text = value.Trim(); break;
                case TriggerParam.TimeRange:
                    {
                        int from, to;
                        if (value == null || !TriggerKinds.ParseTimeRange(value, out from, out to)) throw new CommandException(L.F("{0} needs two times: {0}=22:00-07:00", k), 2);
                        c.Text = value.Trim();
                        break;
                    }
                case TriggerParam.Choice: c.Text = CommandValues.Choice(k, value ?? "", TriggerKinds.Choices(k), Array.ConvertAll(TriggerKinds.Choices(k), x => TriggerKinds.ChoiceLabel(k, x))); break;
                case TriggerParam.Interval:
                    {
                        double v;
                        string unit = value == null ? "" : value.Trim().TrimStart("0123456789.,".ToCharArray()).Trim().ToLowerInvariant();
                        if (value == null || !CommandValues.Number(value, out v) || v <= 0 || (unit.Length > 0 && Array.IndexOf(TriggerKinds.IntervalUnits, unit) < 0))
                            throw new CommandException(L.F("{0} needs a time: {0}=30s, {0}=10min, {0}=2h", k), 2);
                        c.Value = v; if (unit.Length > 0) c.Text = unit;
                        break;
                    }
            }
            return c;
        }

        void Conditions(List<string> args)
        {
            if (args.Count > 0)
            {
                string one = CommandValues.Choice(L.T("a condition"), args[0], TriggerKinds.Offered(), null);
                _out.Line(_out.Bold(one));
                _out.Paragraph(L.T(TriggerKinds.Description(one)), 2);
                return;
            }
            var events = new List<string[]>();
            var states = new List<string[]>();
            foreach (string k in TriggerKinds.Offered())
            {
                string takes;
                switch (TriggerKinds.ParamOf(k))
                {
                    case TriggerParam.Number: { double min, max, step; int dec; TriggerKinds.NumberRange(k, out min, out max, out step, out dec); takes = "=" + Typed.Range(min, max, TriggerKinds.NumberUnit(k)); break; }
                    case TriggerParam.Program: takes = "=game.exe"; break;
                    case TriggerParam.TimeRange: takes = "=22:00-07:00"; break;
                    case TriggerParam.Choice:
                        {
                            // the choices a driver reads are known while the app runs (ConsoleProgram asks it); without it, "..."
                            string[] choices = TriggerKinds.Choices(k);
                            takes = "=" + (choices.Length > 0 ? string.Join("|", choices) : "...");
                            break;
                        }
                    case TriggerParam.Interval: takes = "=10min"; break;
                    case TriggerParam.Flag: takes = "=on|off"; break;
                    default: takes = ""; break;
                }
                (TriggerKinds.IsEvent(k) ? events : states).Add(new[] { _out.Bold(k) + _out.Dim(takes.TrimEnd()), FirstSentence(L.T(TriggerKinds.Description(k))) });
            }
            _out.Head(L.T("When it happens"));
            _out.Table(events);
            _out.Head(L.T("As long as it is so"));
            _out.Table(states);
            _out.Line();
            _out.Line("  rmfml keyboard when batteryBelow=20 and onBattery effect breathing color=red");
            _out.Line(_out.Dim(L.T("More about one: rmfml conditions idle")));
        }

        static string FirstSentence(string text)
        {
            int at = text.IndexOf(". ", StringComparison.Ordinal);
            return at < 0 ? text : text.Substring(0, at + 1);
        }

        // ------------------------------------------------------------------ the effects

        void Effects(List<string> args)
        {
            if (args.Count == 0)
            {
                string heading = null;
                var rows = new List<string[]>();
                foreach (IEffect e in ByName(null))
                {
                    string h = e.Category == "Reactive" ? L.T("Reactive") : e.Category == "System" ? L.T("System") : L.T("Effects");
                    if (h != heading) { _out.Table(rows); rows.Clear(); _out.Head(h); heading = h; }
                    rows.Add(new[] { _out.Bold(e.Id), L.T(e.Name) });
                }
                _out.Table(rows);
                _out.Line();
                _out.Line(_out.Dim(L.T("What one can do: rmfml effects comet")));
                return;
            }
            ZoneInfo z = null;
            if (_app != null && args.Count > 1) { List<ZoneInfo> zs = ZonesNamed(args[0]); if (zs != null && zs.Count == 1) { z = zs[0]; args = args.GetRange(1, args.Count - 1); } }
            IEffect fx = EffectNamed(string.Join(" ", args), z);
            _out.Line(_out.Bold(L.T(fx.Name)) + "  " + _out.Dim(fx.Id));
            _out.Paragraph(L.T(fx.Description), 2);
            _out.Line();
            var specs = new List<string[]>();
            foreach (ParamSpec p in EffectRegistry.ParamsFor(fx, z, L.Code))
                if (p.Key != null && p.Type != ParamType.Note && p.Type != ParamType.Action)
                    specs.Add(new[] { _out.Bold(p.Key), CommandValues.Shown(p, p.Default, _out), CommandValues.Takes(p), _out.Dim(p.LabelArgs != null ? L.F(p.Label, p.LabelArgs) : L.T(p.Label ?? "")) });
            if (specs.Count == 0) _out.Line("  " + L.T("It has no settings."));
            _out.Table(specs);
        }
    }
}
