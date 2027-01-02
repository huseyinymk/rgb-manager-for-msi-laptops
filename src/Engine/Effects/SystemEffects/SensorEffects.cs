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
using RgbManagerForMsiLaptops.Core;

namespace RgbManagerForMsiLaptops.Engine
{
    /// <summary>
    /// the laptop's other gauges as lighting - temperature and fan speed (the laptop's own sensors), GPU load,
    /// network traffic, disk activity (Windows' counters: SystemStats) - every reading through the signal bus, from whichever
    /// driver gives it (the last three were read from SystemStats past the bus). One
    /// base does the drawing: the reading, 0..1, is shown the way every gauge shows its value (GaugeDisplay:
    /// a fill in one of four directions, brightness, or the whole layer in the reading's color of the gradient); it
    /// glides towards each new reading. Without a reading (a driver that cannot read now - the rights it needs are
    /// missing -, a counter that is not there) the layer's LEDs show the background color alone - not the "low" color,
    /// which would say "cold" or "idle" when the truth is "unknown".
    /// State: A[0] = the smoothed reading, A[1] = the spin phase (fan), A[2] = 1 once a reading was there.
    /// </summary>
    public abstract class MeterEffectBase : EffectBase, IFrameRateHint, IUpgradesParams, IBurstAnimation
    {
        // The note a gauge shows while its reading is blocked says only what a click does and what the zone
        // shows meanwhile: the panel puts the reading driver's own reason (ISignalDriver.Access) in front of it. Until then
        // the note and a reason of the effect's own said "the laptop's embedded controller", whichever driver read it.
        // "the layer": a gauge paints the LEDs of its layer, and the description asks for them to be
        // chosen - "the zone" and "the whole zone" were wrong wherever the layer covered part of it
        protected const string AdminNote = "Needs administrator rights: click here.";

        protected class Cfg : EffectConfig
        {
            public List<int[]> Colors; public int[] Bg; public GaugeLook Look; public double Smooth;
            // each gauge's own settings in fields of their own: Fan speed kept its blades in the
            // temperature's low mark and Network activity its traffic and full scale in the source and the high mark
            public string Source; public double Low, High;   // Temperature: which chip, the scale's ends (°C); Fan speed: which fan
            public int Blades;                               // Fan speed: the turning pattern's arms
            public string Traffic; public double FullScale;  // Network activity: which direction, bytes a second at the top of the scale
            public EffectParams Given;                       // Laptop reading: the layer's settings, until its reading is known (the id in Source, the ends in Low / High)
            public double Value = -1;                        // the reading in its own unit, where that is not the level in per cent (Read): what "Number" writes
            public readonly byte[] Tmp = new byte[6];
        }

        public override string Category { get { return "System"; } }
        // the same for every gauge of this base: Fan speed's turning pattern asks for more by its BurstFps
        public double MaxFps { get { return 20; } }
        public virtual double BurstFps(EffectState state) { Cfg c = state != null ? state.Extra as Cfg : null; return c != null ? c.Look.Fps : 0; }

        /// <summary>The reading for this frame, 0..1; a negative value = none.</summary>
        protected abstract double Read(Cfg c);

        /// <summary>Reads the effect's own parameters into the config (the base has read the common ones).</summary>
        protected virtual void Configure(Cfg c, EffectParams p) { }

        protected abstract string[] DefaultColors { get; }

        /// <summary>
        /// The settings every gauge of this base has, after its own: the color scale, the background, how the reading is
        /// shown (display: its default and whether it offers Color - or a setting of the gauge's own, Fan speed's), the
        /// direction of a fill, the gradient and the smoothing.
        /// </summary>
        protected static ParamSpec[] Common(string[] colors, string colorsDesc, double smooth, ParamSpec display, params ParamSpec[] own)
        {
            var list = new List<ParamSpec>(own);
            list.Add(ParamSpec.Colors("colors", "Colors", colors, colorsDesc).InGroup("Colors"));
            list.Add(EffectSupport.Background("#050505", "Color of the part of a meter that is not filled."));
            list.Add(display);
            list.Add(GaugeDisplay.DirectionParam());
            list.Add(GaugeDisplay.PeakParam("#000000"));
            list.Add(GaugeDisplay.GradientParam(true));
            list.Add(ParamSpec.Number("smooth", "Smoothing", smooth, 0.05, 5, 0.05, "s", "How slowly the lighting follows a new reading.").InGroup("Motion"));
            return list.ToArray();
        }

        /// <summary>IUpgradesParams: a layer's "style" of old (glow, a meter across the width or up the rows; Fan speed's spin) as its display and direction.</summary>
        public void Upgrade(Dictionary<string, object> p) { GaugeDisplay.UpgradeStyle(p, "style", GaugeDisplay.Color); }

        public override void Render(RenderContext ctx)
        {
            Cfg c = ctx.State.Extra as Cfg;
            if (c == null || !c.IsCurrent(ctx))
            {
                c = new Cfg();
                EffectParams p = ctx.Params;
                c.Colors = EffectSupport.Take(p.Colors("colors", DefaultColors), ParamSpec.MaxColors);
                c.Bg = p.Color("bg", "#050505");
                c.Look = new GaugeLook(p, Params, ctx.Zone);   // a value the effect does not offer ("spin" carried over from a Fan speed layer) falls back to its own default
                // the smoothing's fallback is the effect's own default too (Common is given 1.5 for
                // Temperature, 0.4 for Network activity, 0.25 for Disk activity): the base read 1.0 for every gauge
                ParamSpec smoothSpec = SpecOf("smooth");
                c.Smooth = p.Num("smooth", smoothSpec != null && smoothSpec.Default is double ? (double)smoothSpec.Default : 1.0);
                Configure(c, p);
                c.Stamp(ctx);
                ctx.State.Extra = c;
            }
            EffectState st = ctx.State;
            if (st.A == null || st.A.Length < 3) st.A = new double[3];
            double reading = Read(c);
            LedPoint[] leds = ctx.Leds;
            byte[] rgb = ctx.Rgb;
            if (reading < 0 || double.IsNaN(reading))
            {
                st.A[2] = 0;
                for (int i = 0; i < leds.Length; i++) ColorMath.Set(rgb, i * 3, c.Bg, 1.0);
                return;
            }
            if (reading > 1) reading = 1;
            if (st.A[2] < 0.5) { st.A[0] = reading; st.A[2] = 1; }   // the first reading is simply there
            else st.A[0] += (reading - st.A[0]) * (1.0 - Math.Exp(-ctx.Dt / c.Smooth));   // by time, not a step of dt / Smooth a frame
            double level = st.A[0];
            Draw(ctx, c, level);
        }

        /// <summary>This effect's spec of a parameter, null when it has none: where Render takes its fallbacks from.</summary>
        ParamSpec SpecOf(string key)
        {
            ParamSpec[] specs = Params;
            if (specs != null) foreach (ParamSpec s in specs) if (s != null && s.Key == key) return s;
            return null;
        }

        /// <summary>Paints the layer for a reading in its display (Fan speed draws its turning pattern itself).</summary>
        protected virtual void Draw(RenderContext ctx, Cfg c, double level) { Show(ctx, c, level); }

        /// <summary>
        /// Paints the layer for a reading the way every gauge shows its value (GaugeDisplay): a fill across the LEDs the
        /// layer covers in its direction (until then across the whole zone, whatever the layer covered),
        /// brightness, or the reading's color. A single light shows the reading as its brightness in every display:
        /// at first it always showed the reading's color at full brightness, whatever the layer asked for - and
        /// Temperature, Network and Disk activity, whose display is Color by default, kept doing so for long.
        /// </summary>
        protected void Show(RenderContext ctx, Cfg c, double level)
        {
            c.Look.Paint(ctx, level, c.Value >= 0 ? c.Value : level * 100, c.Colors, null, c.Bg, true);
        }
    }

    /// <summary>CPU / GPU temperature (the cpuTemp / gpuTemp signals): cold color to hot color between two temperatures.</summary>
    public class TemperatureEffect : MeterEffectBase, INeedsSignals
    {
        static readonly string[] Colors = { "#0050ff", "#00c060", "#e0d000", "#ff2000" };
        static readonly string[] Sources = { "cpu", "gpu", "max" };
        static readonly string[] SourceLabels = { "Processor (CPU)", "Graphics (GPU)", "The hotter of the two" };

        static readonly ParamSpec[] _params = Common(Colors, "Color at the low temperature through to the high one.", 1.5, GaugeDisplay.DisplayParam(GaugeDisplay.Color),
            ParamSpec.Note("admin", AdminNote).NeedsSignal(SignalNames.CpuTemp, SignalNames.GpuTemp),
            // "The graphics chip reads 0 while it is switched off" left the help: it is how MSI's embedded
            // controller answers, which its driver says (packages/msi-ec), not what every source of the signal does
            ParamSpec.Enum("source", "Temperature of", "cpu", Sources, SourceLabels, "Which temperature the lighting shows.").InGroup("Reading"),
            // no color named: the lowest value is the first color in the Color display only - a
            // fill shows it as an empty meter (the background), Brightness as its dimmest
            ParamSpec.Number("low", "Low temperature", 45, 20, 80, 1, "°C", "At and below this temperature the gauge shows its lowest value.").InGroup("Reading"),
            ParamSpec.Number("high", "High temperature", 92, 50, 105, 1, "°C", "At and above this temperature the gauge shows its highest value.").InGroup("Reading"));

        public override string Id { get { return "temperature"; } }
        static readonly string[] _signals = { SignalNames.CpuTemp, SignalNames.GpuTemp };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "Temperature"; } }
        // no "Needs administrator rights." any more: that is one driver's fact - the effect is dimmed with its reason where it applies
        public override string Description { get { return "The processor's or the graphics chip's temperature as a color, from cold to hot."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override string[] DefaultColors { get { return Colors; } }

        protected override void Configure(Cfg c, EffectParams p)
        {
            c.Source = p.Enum("source", "cpu", Sources);
            c.Low = p.Num("low", 45); c.High = p.Num("high", 92);
            // The two sliders overlap (low 20..80, high 50..105), so they can cross; the scale then runs from the low
            // mark to one degree above it - the low temperature wins. A scale that ran backwards would show the hot
            // color when the chip is cold, one without width would divide by zero in Read. Kept on purpose:
            // ranges that could not cross would forbid a narrow band such as 70..75 °C.
            if (c.High < c.Low + 1) c.High = c.Low + 1;
        }

        protected override double Read(Cfg c)
        {
            // the readings through the signal bus, from whichever driver gives them (-1 = no reading)
            int cpu = SignalBus.GetInt(SignalNames.CpuTemp, -1), gpu = SignalBus.GetInt(SignalNames.GpuTemp, -1);
            int t = c.Source == "gpu" ? gpu : c.Source == "max" ? Math.Max(cpu, gpu) : cpu;
            if (t < 0) return -1;
            c.Value = t;   // °C
            return Math.Max(0.0, Math.Min(1.0, (t - c.Low) / (c.High - c.Low)));
        }
    }

    /// <summary>
    /// Fan speed (the cpuFan / gpuFan signals): a color, a meter - or a pattern that turns as fast as the fan.
    /// Its frame rate is a gauge's, 20 a second (MeterEffectBase.MaxFps: the reading glides), and
    /// a layer that shows the turning pattern asks for the full rate by itself (IBurstAnimation.BurstFps, by its own
    /// display): MaxFps is one number for every layer of the effect, and it was 60 - a Fan speed layer in Fill, Brightness
    /// or Color kept its whole stack at the full rate for nothing.
    /// </summary>
    public class FanSpeedEffect : MeterEffectBase, INeedsSignals
    {
        static readonly string[] Colors = { "#0040a0", "#00b0ff", "#ffffff" };
        static readonly string[] Sources = { "max", "cpu", "gpu" };
        static readonly string[] SourceLabels = { "The faster of the two", "Processor fan", "Graphics fan" };
        // the turning pattern in front of the displays every gauge has (GaugeDisplay)
        const string Spin = "spin";
        static readonly ParamSpec[] _params = Common(Colors, "Color at a standing fan through to full speed.", 1.0,
            GaugeDisplay.DisplayParam(Spin, Spin, "Turns with the fan", "Bright arms turn as fast as the fan."),
            ParamSpec.Note("admin", AdminNote).NeedsSignal(SignalNames.CpuFan, SignalNames.GpuFan),
            ParamSpec.Enum("source", "Speed of", "max", Sources, SourceLabels, "Which fan the lighting follows.").InGroup("Reading"),
            // "on a strip": any zone of one row, not one laptop's light bar
            ParamSpec.Number("blades", "Blades", 3, 1, 8, 1, "", "How many bright arms the pattern has.").InGroup("Shape").When("display", "spin").OnRow());

        public override string Id { get { return "fanSpeed"; } }
        static readonly string[] _signals = { SignalNames.CpuFan, SignalNames.GpuFan };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "Fan speed"; } }
        // no "Needs administrator rights." any more, as with Temperature
        public override string Description { get { return "The fans' speed as lighting: a pattern that turns as fast as the fan, a color or a meter."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override string[] DefaultColors { get { return Colors; } }

        /// <summary>The full frame rate while this layer shows the turning pattern (its parameter cache says so after its first frame); else none beyond the gauge's 20.</summary>
        public override double BurstFps(EffectState state)
        {
            Cfg c = state != null ? state.Extra as Cfg : null;
            return c != null && c.Look.Display == Spin ? AppSettings.FpsMax : base.BurstFps(state);
        }

        protected override void Configure(Cfg c, EffectParams p)
        {
            c.Source = p.Enum("source", "max", Sources);
            c.Blades = Math.Max(1, p.Int("blades", 3));
        }

        protected override double Read(Cfg c)
        {
            int cpu = SignalBus.GetInt(SignalNames.CpuFan, -1), gpu = SignalBus.GetInt(SignalNames.GpuFan, -1);
            int f = c.Source == "cpu" ? cpu : c.Source == "gpu" ? gpu : Math.Max(cpu, gpu);
            if (f < 0) return -1;
            return Math.Min(1.0, f / 100.0);
        }

        protected override void Draw(RenderContext ctx, Cfg c, double level)
        {
            if (c.Look.Display != Spin) { Show(ctx, c, level); return; }   // the displays every gauge has
            // the pattern turns with the fan: a standing fan leaves it standing, full speed is two turns a second
            EffectState st = ctx.State;
            st.A[1] += ctx.Dt * level * 2.0;
            if (st.A[1] > 1e6) st.A[1] -= 1e6;
            double phase = st.A[1], blades = c.Blades;
            // x is widened by 2.6 so the pattern turns evenly: tuned on the reference keyboard
            // (EffectSupport.TunedAspect: 2.94 times as wide as it is tall as its package then measured it, 3.01 since its
            // places follow the real keyboard, the anchor followed), and used as it was on every 2-D zone. It
            // scales with the zone's shape now (EffectSupport.ShapeScale), so a square grid is not stretched into arms
            // bunched at the top and the bottom; that keyboard keeps 2.6 exactly. (A strip and a single light do not use
            // it: along a line the pattern runs by position.)
            double widen = 2.6 * EffectSupport.ShapeScale(ctx.Zone);
            LedPoint[] leds = SceneKit.SceneLeds(ctx);   // along a strip by the place along it: an upright strip's x is one for all
            byte[] rgb = ctx.Rgb;
            byte[] tmp = c.Tmp;
            for (int i = 0; i < leds.Length; i++)
            {
                double turn;
                if (leds.Length <= 1) turn = 0;
                else if (ctx.Zone.Is2D) turn = Math.Atan2(leds[i].Y - 0.5, (leds[i].X - 0.5) * widen) / (2 * Math.PI);   // a wide zone: x widened (see widen)
                else turn = leds[i].X;
                double v = 0.5 + 0.5 * Math.Cos(2 * Math.PI * (turn * blades - phase));
                ColorMath.GradientClamped(c.Colors, level, tmp, 0);
                double k = 0.12 + 0.88 * v * v;
                int o = i * 3;
                rgb[o] = (byte)(c.Bg[0] + (tmp[0] - c.Bg[0]) * k); rgb[o + 1] = (byte)(c.Bg[1] + (tmp[1] - c.Bg[1]) * k); rgb[o + 2] = (byte)(c.Bg[2] + (tmp[2] - c.Bg[2]) * k);
            }
        }
    }

    /// <summary>The load of the graphics chip (Windows' own counters: no administrator rights, and a sleeping GPU stays asleep).</summary>
    public class GpuLoadEffect : MeterEffectBase, INeedsSignals
    {
        static readonly string[] Colors = { "#00c060", "#e0e000", "#ff3000" };
        // a fill by default (a meter across the width at first): the base reads the default from this spec
        static readonly ParamSpec[] _params = Common(Colors, "Color at a low load through to a full load.", 1.0, GaugeDisplay.DisplayParam(GaugeDisplay.Fill));

        public override string Id { get { return "gpuLoad"; } }
        static readonly string[] _signals = { SignalNames.GpuLoad };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "GPU load"; } }
        public override string Description { get { return "How busy the graphics chip is, as a meter or a color."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override string[] DefaultColors { get { return Colors; } }
        // through the signal bus, from whichever driver gives the reading (Windows' first), as the
        // pages decide what is offered: it read Windows' sampler past the bus (-1 = no reading)
        protected override double Read(Cfg c) { return SignalBus.GetFraction(SignalNames.GpuLoad); }
    }

    /// <summary>Network traffic: how much is coming in and going out, against a full-scale speed.</summary>
    public class NetworkActivityEffect : MeterEffectBase, INeedsSignals
    {
        static readonly string[] Colors = { "#003060", "#00a0ff", "#a0ffff" };
        static readonly string[] Directions = { "both", "down", "up" };
        static readonly string[] DirectionLabels = { "Download and upload together", "Download", "Upload" };

        static readonly ParamSpec[] _params = Common(Colors, "Color at no traffic through to the full-scale speed.", 0.4, GaugeDisplay.DisplayParam(GaugeDisplay.Color),
            ParamSpec.Enum("direction", "Traffic", "both", Directions, DirectionLabels, "Which direction of the traffic the lighting shows.").InGroup("Reading"),
            // "its highest value", as the temperature's high mark says: the last color is the
            // Color display's alone - a fill shows it as a full meter
            ParamSpec.Number("full", "Full scale", 100, 1, 2500, 1, "Mbit/s", "The speed at which the gauge is full.").InGroup("Reading"));

        public override string Id { get { return "netActivity"; } }
        static readonly string[] _signals = { SignalNames.NetworkDown, SignalNames.NetworkUp };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "Network activity"; } }
        public override string Description { get { return "The network traffic of the moment as a color or a meter."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override string[] DefaultColors { get { return Colors; } }

        protected override void Configure(Cfg c, EffectParams p)
        {
            c.Traffic = p.Enum("direction", "both", Directions);
            c.FullScale = Math.Max(1, p.Num("full", 100)) * 125000.0;   // Mbit/s in bytes per second
        }

        protected override double Read(Cfg c)
        {
            // through the signal bus (bytes a second), as GpuLoadEffect
            double down, up;
            if (!SignalBus.TryGet(SignalNames.NetworkDown, out down) || !SignalBus.TryGet(SignalNames.NetworkUp, out up)) return -1;
            if (down < 0 || up < 0) return -1;
            double rate = c.Traffic == "down" ? down : c.Traffic == "up" ? up : down + up;
            c.Value = rate / 125000.0;   // Mbit/s
            return Math.Sqrt(Math.Max(0.0, Math.Min(1.0, rate / c.FullScale)));
        }
    }

    /// <summary>Disk activity: the share of the time the drives are busy - the drive light laptops no longer have.</summary>
    public class DiskActivityEffect : MeterEffectBase, INeedsSignals
    {
        static readonly string[] Colors = { "#201000", "#ff8000", "#ffe0a0" };
        static readonly ParamSpec[] _params = Common(Colors, "Color of an idle drive through to a fully busy one.", 0.25, GaugeDisplay.DisplayParam(GaugeDisplay.Color));

        public override string Id { get { return "diskActivity"; } }
        static readonly string[] _signals = { SignalNames.DiskActivity };
        public string[] Signals { get { return _signals; } }
        public override string Name { get { return "Disk activity"; } }
        public override string Description { get { return "How busy the drives are."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override string[] DefaultColors { get { return Colors; } }
        protected override double Read(Cfg c) { return SignalBus.GetFraction(SignalNames.DiskActivity); }   // through the bus, as GpuLoadEffect
    }

    /// <summary>
    /// Any number a package of the app reads on this laptop beside the standard readings (Readings): a sensor, a
    /// voltage, a fan in turns a minute - which ones there are, their names, units and ranges are their packages' to say, so a
    /// laptop's own sensor gets a gauge without a change here. Offered where one of them can be read (INeedsSignals). Its
    /// rows are made for the laptop (IZoneParams): which reading, and for each one the ends of its scale in its own unit.
    /// </summary>
    public class LaptopReadingEffect : MeterEffectBase, INeedsSignals, IZoneParams
    {
        static readonly string[] Colors = { "#0050ff", "#00c060", "#e0d000", "#ff2000" };
        /// <summary>The scale's ends of a reading: this and the reading's id ("low:vrmTemp").</summary>
        const string LowPrefix = "low:", HighPrefix = "high:";
        /// <summary>What no driver gives: the needs of the effect where no package brings a number - it is not offered then.</summary>
        static readonly string[] Nothing = { "" };

        // the whole list without a laptop: the first reading there is (""), the scale's ends are its range's
        static readonly ParamSpec[] _params = Rows(ParamSpec.Enum("source", "Reading", "", new[] { "" }, new[] { "The first one" }, "Which reading of the laptop the lighting shows.").InGroup("Reading"));

        static ParamSpec[] Rows(params ParamSpec[] own) { return Common(Colors, "Color at the low end of the scale through to the high one.", 1.0, GaugeDisplay.DisplayParam(GaugeDisplay.Color), own); }

        public override string Id { get { return "laptopReading"; } }
        public override string Name { get { return "Laptop reading"; } }
        public override string Description { get { return "A sensor of this laptop, as a color or a meter."; } }
        public override ParamSpec[] Params { get { return _params; } }
        protected override string[] DefaultColors { get { return Colors; } }

        /// <summary>The numbers the packages in use bring.</summary>
        static List<Reading> Numbers()
        {
            var list = new List<Reading>();
            foreach (Reading r in Readings.All) if (r.Kind == ReadingKind.Number) list.Add(r);
            return list;
        }

        public string[] Signals
        {
            get
            {
                List<Reading> numbers = Numbers();
                return numbers.Count == 0 ? Nothing : numbers.ConvertAll(r => r.Id).ToArray();
            }
        }

        public ParamSpec[] ParamsFor(ZoneInfo zone, string language)
        {
            // the ones this laptop can read (or could, with the rights): a package may be for another one
            string why;
            List<Reading> here = Numbers().FindAll(r => Capabilities.OfReading(r.Id, out why) != Availability.Hidden);
            if (here.Count == 0) return _params;
            var rows = new List<ParamSpec>();
            rows.Add(ParamSpec.Note("admin", AdminNote).NeedsSignal(here.ConvertAll(r => r.Id).ToArray()));
            rows.Add(ParamSpec.Enum("source", "Reading", here[0].Id, here.ConvertAll(r => r.Id).ToArray(), here.ConvertAll(r => r.NameIn(language)).ToArray(), "Which reading of the laptop the lighting shows.").InGroup("Reading"));
            foreach (Reading r in here)
            {
                rows.Add(ParamSpec.Number(LowPrefix + r.Id, "", r.Min, r.Min, r.Max, r.Step, r.Unit, "At and below this value the gauge shows its lowest value.").InGroup("Reading").Named("{0}: low end", r.NameIn(language)));
                rows.Add(ParamSpec.Number(HighPrefix + r.Id, "", r.Max, r.Min, r.Max, r.Step, r.Unit, "At and above this value the gauge shows its highest value.").InGroup("Reading").Named("{0}: high end", r.NameIn(language)));
            }
            return Rows(rows.ToArray());
        }

        protected override void Configure(Cfg c, EffectParams p)
        {
            c.Source = "";
            c.Given = p;
            string id = p.Str("source", "");
            Reading r = Readings.Find(id);
            if (r != null && r.Kind == ReadingKind.Number) Choose(c, r);
            else if (id.Length > 0) c.Given = null;   // a reading of a package that is not here: there is none to show
        }

        static void Choose(Cfg c, Reading r)
        {
            c.Source = r.Id;
            c.Low = c.Given.Num(LowPrefix + r.Id, r.Min); c.High = c.Given.Num(HighPrefix + r.Id, r.Max);
            if (c.High < c.Low + r.Step) c.High = c.Low + r.Step;   // the ends crossed: a step apart, the low one wins (as Temperature's)
            c.Given = null;
        }

        protected override double Read(Cfg c)
        {
            double v;
            // a layer that names no reading shows the first one this laptop gives: asked for here, frame by frame, since a
            // driver's first reading may take a while - the render thread waits for none
            if (c.Given != null) foreach (Reading r in Readings.All) if (r.Kind == ReadingKind.Number && SignalBus.TryGet(r.Id, out v)) { Choose(c, r); break; }
            if (c.Source.Length == 0 || !SignalBus.TryGet(c.Source, out v) || double.IsNaN(v)) return -1;
            c.Value = Math.Max(0, v);
            return Math.Max(0.0, Math.Min(1.0, (v - c.Low) / (c.High - c.Low)));
        }
    }
}
