using System;
using System.Collections.Generic;

namespace Anim2D
{
    public enum TextAlign : byte { Start, Center, End }
    public enum TextVAlign : byte { Top, Middle, Bottom }
    /// <summary>Fixed: the box is as set. AutoWidth: one line per paragraph, the box as wide as the text. AutoHeight: wrapped to the width, as tall as the text.</summary>
    public enum TextSizing : byte { Fixed, AutoWidth, AutoHeight }
    /// <summary>What happens to text that does not fit a fixed box: drawn anyway, cut at the box, the last line ended with "…", or made smaller until it fits.</summary>
    public enum TextOverflow : byte { Visible, Clip, Ellipsis, Fit }
    /// <summary>Auto: each paragraph's direction from its first strong letter (Hebrew, Arabic: right to left).</summary>
    public enum TextDirection : byte { Auto, LeftToRight, RightToLeft }
    /// <summary>How the letters are drawn: from the distance-field atlas (cheap, any scale, letters that move), as vector outlines (very large text), or chosen by size.</summary>
    public enum TextRender : byte { Auto, Atlas, Outline }

    /// <summary>A text style: the font (and fonts tried after it for letters it lacks), size, colour, spacing.</summary>
    public sealed class TextStyle
    {
        public string Name = "";
        public string Font = "";
        public string[] Fallbacks = Array.Empty<string>();
        /// <summary>The em size in the text's units.</summary>
        public float Size = 32;
        public Rgba Color = Rgba.White;
        /// <summary>Extra space after each letter, in the text's units.</summary>
        public float LetterSpacing;
        /// <summary>A variable font's place on its axes (tag → value, e.g. wght 700); empty: the font's default.</summary>
        public Dictionary<string, float> Axes = new(StringComparer.Ordinal);

        public TextStyle Copy() => new() { Name = Name, Font = Font, Fallbacks = (string[])Fallbacks.Clone(), Size = Size, Color = Color, LetterSpacing = LetterSpacing, Axes = new(Axes, StringComparer.Ordinal) };
    }

    /// <summary>A stretch of the text (UTF-16 positions) drawn with one style.</summary>
    public struct TextRun
    {
        public int Start, Length, Style;
        public TextRun(int start, int length, int style) { Start = start; Length = length; Style = style; }
    }

    /// <summary>What a modifier's range counts.</summary>
    public enum ModifierUnit : byte { Letters, Words, Lines }
    /// <summary>How a modifier's strength falls off at the ends of its range.</summary>
    public enum ModifierFalloff : byte { Linear, Smooth, Step }

    /// <summary>
    /// Changes letters, words or lines in a range: moved, turned, scaled, faded, tinted; at full strength inside the range
    /// and falling off over <see cref="Softness"/> at its ends. The range is in units of the text, from
    /// <see cref="From"/> to <see cref="To"/> (fractions of the whole: 0..1), moved along by <see cref="Offset"/>. All
    /// numbers are keyable (sweeping Offset makes a wave run through the text).
    /// </summary>
    public sealed class TextModifier
    {
        public ModifierUnit Unit;
        public ModifierFalloff Falloff = ModifierFalloff.Smooth;
        public float From, To = 1, Offset, Softness;
        /// <summary>How much of the change is applied (0..1).</summary>
        public float Strength = 1;
        public float X, Y, Rotation, Scale = 1, Opacity = 1;
        /// <summary>Mixed into the letters' colour by its alpha.</summary>
        public Rgba Tint = new(1, 1, 1, 0);
        /// <summary>Each unit turns and scales around its own middle (else around its baseline origin).</summary>
        public bool AroundMiddle = true;

        public TextModifier Copy() => (TextModifier)MemberwiseClone();
    }

    /// <summary>
    /// Text shown in a slot (plan M9): shaped (Arabic joining forms), ordered (Hebrew and Arabic right to left, mixed with
    /// Latin and numbers), wrapped into a box with alignment, sizing and overflow, in runs of styles, with modifiers, and
    /// along a path when one is given. Drawn from a shared distance-field atlas, or as vector outlines.
    /// The attachment is shared; a slot's own text, keyed values and layout live in its <see cref="TextLive"/>.
    /// </summary>
    public sealed class TextAttachment : Attachment
    {
        public string Text = "";
        public readonly List<TextStyle> Styles = new();
        /// <summary>Styled stretches; text outside every run uses style 0.</summary>
        public readonly List<TextRun> Runs = new();
        /// <summary>Place and turn in the bone's space; the box's top left is at (X, Y) before the turn (alignment inside it).</summary>
        public float X, Y, Rotation;
        public float Width = 300, Height = 100;
        /// <summary>Line distance as a multiple of the font's natural one; extra space between paragraphs (units).</summary>
        public float LineHeight = 1, ParagraphSpacing;
        public TextAlign Align;
        public TextVAlign VAlign;
        public TextSizing Sizing = TextSizing.AutoHeight;
        public TextOverflow Overflow;
        public TextDirection Direction;
        public TextRender Render;
        /// <summary>Wrapped at the box's width (AutoWidth never wraps).</summary>
        public bool Wrap = true;
        public float Opacity = 1;
        public readonly List<TextModifier> Modifiers = new();
        /// <summary>
        /// A path the baseline follows (in the text's own space, as a shape contour's knots), null for straight lines.
        /// The first line runs along it, starting at <see cref="PathStart"/> (a fraction of its length).
        /// </summary>
        public ShapeContour? Path;
        public float PathStart;
        /// <summary>Wrapped to its bone's layout box (plan M10): the box's width and height replace its own.</summary>
        public bool FitLayout;

        /// <summary>Changed whenever the attachment's settings change (layouts made from it are made again).</summary>
        public int Version { get; private set; } = 1;
        public void Changed() => Version++;

        public TextAttachment(string name) : base(name) { }

        /// <summary>Every length times <paramref name="s"/> (a rig made bigger or smaller).</summary>
        public void Scale(float s)
        {
            X *= s; Y *= s; Width *= s; Height *= s; ParagraphSpacing *= s;
            foreach (var st in Styles) { st.Size *= s; st.LetterSpacing *= s; }
            foreach (var m in Modifiers) { m.X *= s; m.Y *= s; }
            if (Path != null) for (int i = 0; i < Path.Knots.Length; i++) Path.Knots[i] *= s;
            Changed();
        }

        public TextStyle StyleAt(int index)
        {
            for (int i = 0; i < Runs.Count; i++)
            {
                var r = Runs[i];
                if (index >= r.Start && index < r.Start + r.Length && r.Style < Styles.Count) return Styles[r.Style];
            }
            return Styles.Count > 0 ? Styles[0] : DefaultStyle;
        }

        internal static readonly TextStyle DefaultStyle = new();
    }

    /// <summary>
    /// Fonts by name for text: a skeleton's own (<see cref="SkeletonData.Fonts"/>) first, then these shared ones. A game
    /// loads its font files and registers them once.
    /// </summary>
    public static class Fonts
    {
        static readonly Dictionary<string, Font> _shared = new(StringComparer.Ordinal);

        public static void Register(string name, Font font) { lock (_shared) _shared[name] = font; }
        public static void Register(Font font) => Register(font.Name, font);

        public static Font? Find(string name, SkeletonData? data = null)
        {
            if (data != null && data.Fonts.TryGetValue(name, out var f)) return f;
            lock (_shared) if (_shared.TryGetValue(name, out var g)) return g;
            return BuiltIn(name);
        }

        /// <summary>The font for text whose style names none: the skeleton's first, the first registered, else the built-in default.</summary>
        public static Font? Any(SkeletonData? data = null)
        {
            if (data != null) foreach (var f in data.Fonts.Values) return f;
            lock (_shared) foreach (var f in _shared.Values) return f;
            return BuiltIn(Default);
        }

        /// <summary>The built-in fonts' names (src/Anim2D/Fonts/README.md): tried in this order for letters a style's fonts lack.</summary>
        public const string Default = "default", Hebrew = "hebrew", Arabic = "arabic";
        public static readonly string[] BuiltInNames = { Default, Hebrew, Arabic };

        static readonly Dictionary<string, Font?> _builtIn = new(StringComparer.Ordinal);

        /// <summary>A built-in font (read from the runtime's resources on first use), or null for another name.</summary>
        public static Font? BuiltIn(string name)
        {
            string? file = name switch
            {
                Default => "Roboto-Regular.ttf", Hebrew => "NotoSansHebrew-Regular.ttf", Arabic => "NotoSansArabic-Regular.ttf", _ => null,
            };
            if (file == null) return null;
            lock (_builtIn)
            {
                if (_builtIn.TryGetValue(name, out var f)) return f;
                using var s = typeof(Fonts).Assembly.GetManifestResourceStream("Anim2D.Fonts." + file);
                if (s != null)
                {
                    var bytes = new byte[s.Length];
                    s.ReadExactly(bytes);
                    f = Font.Load(bytes, name);
                }
                _builtIn[name] = f;
                return f;
            }
        }
    }
}
