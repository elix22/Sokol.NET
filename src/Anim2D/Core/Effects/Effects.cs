using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// What an effect attachment draws (plan M12). Particles come from Effekseer (an <see cref="EffekseerAttachment"/>): its
    /// own runtime plays effects made in its editor.
    /// </summary>
    public enum EffectKind : byte { Beam, Lightning, Trail }

    public enum EffectValueKind : byte { Number, Color, Toggle, Choice }

    /// <summary>One setting of an effect kind: its name in files, label, type, default and range.</summary>
    public sealed class EffectSettingInfo
    {
        public readonly string Name, Label;
        public readonly EffectValueKind Kind;
        public readonly float Default, Min, Max;
        public readonly Rgba DefaultColor;
        public readonly string[]? Choices;
        /// <summary>Where the setting starts in an effect's values (a colour takes four).</summary>
        public int Offset { get; internal set; }
        public int Channels => Kind == EffectValueKind.Color ? 4 : 1;

        internal EffectSettingInfo(string name, string label, EffectValueKind kind, float def, float min, float max, Rgba color = default, string[]? choices = null)
        {
            Name = name; Label = label; Kind = kind; Default = def; Min = min; Max = max; DefaultColor = color; Choices = choices;
        }
    }

    /// <summary>The settings each effect kind has, in order (the values array follows this order).</summary>
    public static class EffectSettings
    {
        static EffectSettingInfo N(string n, string l, float d, float min, float max) => new(n, l, EffectValueKind.Number, d, min, max);
        static EffectSettingInfo C(string n, string l, Rgba c) => new(n, l, EffectValueKind.Color, 0, 0, 1, c);
        static EffectSettingInfo T(string n, string l, bool d) => new(n, l, EffectValueKind.Toggle, d ? 1 : 0, 0, 1);
        static EffectSettingInfo Ch(string n, string l, string[] c, int d) => new(n, l, EffectValueKind.Choice, d, 0, c.Length - 1, choices: c);

        static readonly EffectSettingInfo[] BeamSettings =
        {
            N("length", "Length", 400, 0, 100000), N("width", "Width", 24, 0, 2000), N("core", "Core", 0.3f, 0, 1),
            C("coreColor", "Core colour", new Rgba(1f, 1f, 1f, 1f)), C("glowColor", "Glow colour", new Rgba(1f, 0.55f, 0.15f, 0.85f)),
            N("flicker", "Flicker", 0.15f, 0, 1), N("flickerSpeed", "Flicker rate", 18, 0, 200),
            N("wave", "Wave", 0, 0, 1000), N("waveLength", "Wave length", 140, 1, 100000), N("waveSpeed", "Wave speed", 6, -200, 200),
            N("taper", "Taper", 1, 0, 4), N("segments", "Segments", 24, 1, 256), N("progress", "Drawn", 1, 0, 1),
        };

        static readonly EffectSettingInfo[] LightningSettings =
        {
            N("length", "Length", 400, 0, 100000), N("width", "Width", 3, 0, 500), N("glowWidth", "Glow width", 16, 0, 2000),
            C("color", "Colour", new Rgba(0.9f, 0.92f, 1f, 1f)), C("glowColor", "Glow colour", new Rgba(0.45f, 0.5f, 1f, 0.7f)),
            N("segments", "Segments", 14, 2, 128), N("jag", "Jagged", 22, 0, 2000),
            N("branches", "Branches", 2, 0, 16), N("branchLength", "Branch size", 0.35f, 0, 1),
            N("strikes", "Strikes / s", 14, 0, 240), N("progress", "Drawn", 1, 0, 1),
        };

        static readonly EffectSettingInfo[] TrailSettings =
        {
            N("time", "Length (s)", 0.4f, 0.02f, 10), N("widthStart", "Width start", 18, 0, 2000), N("widthEnd", "Width end", 0, 0, 2000),
            C("colorStart", "Colour start", new Rgba(1f, 1f, 1f, 0.9f)), C("colorEnd", "Colour end", new Rgba(0.4f, 0.6f, 1f, 0f)),
            N("spacing", "Spacing", 4, 0.5f, 1000),
        };

        static EffectSettings()
        {
            foreach (var table in new[] { BeamSettings, LightningSettings, TrailSettings })
            {
                int o = 0;
                foreach (var s in table) { s.Offset = o; o += s.Channels; }
            }
        }

        public static IReadOnlyList<EffectSettingInfo> Of(EffectKind kind) => kind switch
        {
            EffectKind.Lightning => LightningSettings, EffectKind.Trail => TrailSettings, _ => BeamSettings,
        };

        public static EffectSettingInfo? Find(EffectKind kind, string name)
        {
            var t = Of(kind);
            for (int i = 0; i < t.Count; i++) if (t[i].Name == name) return t[i];
            return null;
        }

        public static int Index(EffectKind kind, string name)
        {
            var t = Of(kind);
            for (int i = 0; i < t.Count; i++) if (t[i].Name == name) return i;
            return -1;
        }

        /// <summary>How many numbers an effect of this kind keeps.</summary>
        public static int Count(EffectKind kind) { var t = Of(kind); var last = t[^1]; return last.Offset + last.Channels; }

        public static readonly string[] KindNames = { "beam", "lightning", "trail" };
    }

    /// <summary>
    /// A procedural effect shown in a slot (plan M12): a beam, lightning or a trail. Placed at (X, Y), turned by Rotation in
    /// its bone's space (a beam and lightning point along the turned X axis). Its settings (<see cref="EffectSettings"/>)
    /// are numbers and colours in <see cref="Values"/>; each slot keeps its own copy, which keys and bindings change. Drawn
    /// as plain triangles, soft at their edges.
    /// </summary>
    public sealed class EffectAttachment : Attachment
    {
        public readonly EffectKind Kind;
        public float X, Y, Rotation;
        /// <summary>Beam and lightning: a bone they reach to (its world origin) instead of their length; empty: none.</summary>
        public string Target = "";
        public readonly float[] Values;

        public EffectAttachment(string name, EffectKind kind) : base(name)
        {
            Kind = kind;
            Values = new float[EffectSettings.Count(kind)];
            foreach (var s in EffectSettings.Of(kind))
            {
                if (s.Kind == EffectValueKind.Color)
                {
                    var c = s.DefaultColor;
                    Values[s.Offset] = c.R; Values[s.Offset + 1] = c.G; Values[s.Offset + 2] = c.B; Values[s.Offset + 3] = c.A;
                }
                else Values[s.Offset] = s.Default;
            }
        }

        public float Get(string name) => EffectSettings.Find(Kind, name) is { } s ? Values[s.Offset] : 0;
        public Rgba GetColor(string name) => EffectSettings.Find(Kind, name) is { Kind: EffectValueKind.Color } s
            ? new Rgba(Values[s.Offset], Values[s.Offset + 1], Values[s.Offset + 2], Values[s.Offset + 3]) : Rgba.White;

        public void Set(string name, float value)
        {
            if (EffectSettings.Find(Kind, name) is not { } s || s.Kind == EffectValueKind.Color) return;
            Values[s.Offset] = Math.Clamp(value, s.Min, MathF.Max(s.Min, s.Max));
        }

        public void SetColor(string name, Rgba c)
        {
            if (EffectSettings.Find(Kind, name) is not { Kind: EffectValueKind.Color } s) return;
            Values[s.Offset] = c.R; Values[s.Offset + 1] = c.G; Values[s.Offset + 2] = c.B; Values[s.Offset + 3] = c.A;
        }
    }

    public enum LightKind : byte { Point, Spot }

    /// <summary>
    /// A light on a bone (plan M12): it lights the slots marked <see cref="SlotData.Lit"/> of every skeleton in the same
    /// batch, by distance (and, for a spot, by the angle from its direction: the bone's X axis turned by
    /// <see cref="Rotation"/>), as if it hung <see cref="Height"/> above a flat picture. Units are the bone's (scaled with it).
    /// </summary>
    public sealed class LightData
    {
        public readonly string Name;
        public readonly BoneData Bone;
        public LightKind Kind;
        public Rgba Color = Rgba.White;
        /// <summary>Brightness (1: the colour at full where it is nearest).</summary>
        public float Intensity = 1;
        /// <summary>Where it stops lighting.</summary>
        public float Radius = 300;
        /// <summary>How it fades towards its radius: 1 gently, 2 sooner (between: in between).</summary>
        public float Falloff = 1.5f;
        /// <summary>A spot's half angle (degrees) and how much of it is soft (0 a hard edge, 1 soft all through).</summary>
        public float Cone = 35, Softness = 0.4f;
        /// <summary>How high above the picture it hangs: low lights rake across, high ones light evenly.</summary>
        public float Height = 80;
        public float X, Y, Rotation;

        public LightData(string name, BoneData bone) { Name = name ?? throw new ArgumentNullException(nameof(name)); Bone = bone ?? throw new ArgumentNullException(nameof(bone)); }
    }

    /// <summary>A light as the renderer gets it: in world space.</summary>
    public struct WorldLight
    {
        public float X, Y, DirX, DirY, Radius, Intensity, Falloff, CosInner, CosOuter, Height;
        public Rgba Color;
        public bool Spot;
    }


}
