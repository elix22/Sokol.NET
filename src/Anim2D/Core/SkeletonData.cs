using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>How a slot's pixels combine with what is already drawn.</summary>
    /// <summary>
    /// How a slot's pictures combine with what is drawn under them. Normal, additive, multiply and screen are fixed blend
    /// states; the rest are drawn through a layer (the renderer combines the slot with a copy of what is under it, by the
    /// W3C compositing formulas): costly, one layer pass per slot that uses one.
    /// </summary>
    public enum SlotBlend : byte
    {
        Normal, Additive, Multiply, Screen,
        Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion, Hue, Saturation, Color, Luminosity,
    }

    /// <summary>
    /// Everything loaded from one skeleton file. Read-only after loading and shared by every
    /// <see cref="SkeletonInstance"/> made from it.
    /// </summary>
    public sealed class SkeletonData
    {
        public string Name = "";
        /// <summary>Bones, each parent before its children; index 0 is the root.</summary>
        public readonly List<BoneData> Bones = new();
        /// <summary>Slots in setup draw order.</summary>
        public readonly List<SlotData> Slots = new();
        public readonly List<SkinData> Skins = new();
        public SkinData? DefaultSkin;
        public readonly List<EventData> Events = new();
        public readonly List<AnimationData> Animations = new();
        /// <summary>Constraints, applied after animation in <see cref="ConstraintData.Order"/> (then list order).</summary>
        public readonly List<ConstraintData> Constraints = new();
        /// <summary>Frames per second the keys were authored at (editor information; playback is continuous).</summary>
        public float Fps = 30f;
        /// <summary>
        /// The editor's guide lines (world x of vertical guides, world y of horizontal ones): kept in the project file only,
        /// never in the game file.
        /// </summary>
        public readonly List<float> GuidesX = new(), GuidesY = new();
        /// <summary>
        /// Fonts the skeleton's text uses, by name: the file each is in (beside the skeleton's file), and the fonts once a
        /// game has loaded them (text looks here first, then in <see cref="Anim2D.Fonts"/>).
        /// </summary>
        public readonly Dictionary<string, string> FontFiles = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Font> Fonts = new(StringComparer.Ordinal);
        /// <summary>Bones laid out as boxes (plan M10): rows, columns, grids, stacks, scrolling.</summary>
        public readonly List<LayoutData> Layouts = new();
        /// <summary>Lights on bones (plan M12): they light the <see cref="SlotData.Lit"/> slots of every skeleton in the same batch.</summary>
        public readonly List<LightData> Lights = new();
        /// <summary>The light a lit slot gets where no light reaches it (white: as if unlit).</summary>
        public Rgba Ambient = new(0.25f, 0.25f, 0.3f, 1f);
        public LightData? FindLight(string name) { foreach (var l in Lights) if (l.Name == name) return l; return null; }

        public LayoutData? FindLayout(BoneData bone)
        {
            for (int i = 0; i < Layouts.Count; i++) if (Layouts[i].Bone == bone) return Layouts[i];
            return null;
        }
        /// <summary>The scripts the skeleton uses (plan M11): classes the game registers, named by their uses.</summary>
        public readonly List<ScriptData> Scripts = new();

        public int FindScript(string name)
        {
            for (int i = 0; i < Scripts.Count; i++) if (Scripts[i].Name == name) return i;
            return -1;
        }
        /// <summary>The size physics forces are measured in, so a character loaded bigger or smaller moves the same.</summary>
        public float ReferenceScale = 100f;
        /// <summary>Other skeletons shown inside slots (<see cref="NestedSkeletonAttachment"/>), by name. Filled by the game.</summary>
        public readonly Dictionary<string, SkeletonData> Nested = new();
        /// <summary>Slots kept just above or below another whatever the draw order says, applied in this order.</summary>
        public readonly List<DrawRule> DrawRules = new();
        /// <summary>Groups of slots of which only one is shown.</summary>
        public readonly List<SoloData> Solos = new();
        /// <summary>State machines that choose the animations from data values.</summary>
        public readonly List<StateMachineData> StateMachines = new();
        /// <summary>Data models: typed values a game sets and reads, bound to properties.</summary>
        public readonly List<DataModelData> DataModels = new();

        public BoneData? FindBone(string name) { for (int i41 = 0; i41 < Bones.Count; i41++) { var b = Bones[i41]; if (b.Name == name) return b; } return null; }
        public SlotData? FindSlot(string name) { for (int i42 = 0; i42 < Slots.Count; i42++) { var s = Slots[i42]; if (s.Name == name) return s; } return null; }
        public SkinData? FindSkin(string name) { for (int i43 = 0; i43 < Skins.Count; i43++) { var s = Skins[i43]; if (s.Name == name) return s; } return null; }
        public EventData? FindEvent(string name) { for (int i44 = 0; i44 < Events.Count; i44++) { var e = Events[i44]; if (e.Name == name) return e; } return null; }
        public AnimationData? FindAnimation(string name) { for (int i45 = 0; i45 < Animations.Count; i45++) { var a = Animations[i45]; if (a.Name == name) return a; } return null; }
    }

    public sealed class BoneData
    {
        public readonly int Index;
        public readonly string Name;
        public readonly BoneData? Parent;
        public float Length;
        public float X, Y, Rotation, ScaleX = 1, ScaleY = 1, ShearX, ShearY;
        public bool InheritTranslation = true, InheritRotation = true, InheritScale = true, InheritReflection = true;
        /// <summary>Only active while a skin that lists it is worn (<see cref="SkinData.Bones"/>).</summary>
        public bool SkinRequired;

        public BoneData(int index, string name, BoneData? parent)
        {
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(index));
            Index = index; Name = name ?? throw new ArgumentNullException(nameof(name)); Parent = parent;
        }

        public override string ToString() => Name;
    }

    public sealed class SlotData
    {
        public readonly int Index;
        public readonly string Name;
        public readonly BoneData Bone;
        public Rgba Color = Rgba.White;
        /// <summary>Dark colour for two-colour tinting; null when the slot uses plain tinting.</summary>
        public Rgba? DarkColor;
        /// <summary>Name of the attachment shown in the setup pose, or null for none.</summary>
        public string? AttachmentName;
        public SlotBlend Blend = SlotBlend.Normal;
        /// <summary>
        /// Glow (plan M12): the slot's picture blurred and added round it, this strong (0: none; 1: as bright as the slot).
        /// Drawn by <see cref="Render.SkeletonRenderer.Prepare"/> (without it the slot shows without its glow).
        /// </summary>
        public float Glow;
        /// <summary>How far the glow reaches, in screen pixels.</summary>
        public float GlowRadius = 16;
        /// <summary>Lit (plan M12): the slot's pixels take the batch's lights (and the ambient where none reaches).</summary>
        public bool Lit;

        public SlotData(int index, string name, BoneData bone)
        {
            Index = index; Name = name ?? throw new ArgumentNullException(nameof(name)); Bone = bone ?? throw new ArgumentNullException(nameof(bone));
        }

        public override string ToString() => Name;
    }

    /// <summary>A named signal keyed in animations, with optional values handed to the game.</summary>
    public sealed class EventData
    {
        public readonly string Name;
        public int Int;
        public float Float;
        public string? String;
        /// <summary>Sound reference; the runtime never plays it, the game does.</summary>
        public string? AudioPath;
        public float Volume = 1f, Balance;

        public EventData(string name) { Name = name ?? throw new ArgumentNullException(nameof(name)); }
        public override string ToString() => Name;
    }

    /// <summary>An event fired by playback, with the values of its key.</summary>
    public sealed class AnimEvent
    {
        public readonly EventData Data;
        public readonly float Time;
        public int Int;
        public float Float;
        public string? String;
        public float Volume, Balance;

        public AnimEvent(float time, EventData data)
        {
            Data = data ?? throw new ArgumentNullException(nameof(data));
            Time = time;
            Int = data.Int; Float = data.Float; String = data.String; Volume = data.Volume; Balance = data.Balance;
        }

        public override string ToString() => Data.Name;
    }

    /// <summary>
    /// A named set of attachments, keyed by slot and placeholder name. A skin can also bring bones that
    /// are active only while it is worn (milestone 4).
    /// </summary>
    public sealed class SkinData
    {
        public readonly string Name;
        readonly Dictionary<(int slot, string name), Attachment> _entries = new();

        public SkinData(string name) { Name = name ?? throw new ArgumentNullException(nameof(name)); }

        /// <summary>Bones marked <see cref="BoneData.SkinRequired"/> that this skin brings (a tail only one costume has).</summary>
        public readonly List<BoneData> Bones = new();
        /// <summary>Constraints marked <see cref="ConstraintData.SkinRequired"/> that this skin brings.</summary>
        public readonly List<ConstraintData> Constraints = new();

        public int Count => _entries.Count;

        public void Set(int slotIndex, string placeholder, Attachment attachment)
        {
            ArgumentNullException.ThrowIfNull(attachment);
            _entries[(slotIndex, placeholder)] = attachment;
        }

        public Attachment? Get(int slotIndex, string placeholder) =>
            _entries.TryGetValue((slotIndex, placeholder), out var a) ? a : null;

        public bool Remove(int slotIndex, string placeholder) => _entries.Remove((slotIndex, placeholder));

        /// <summary>Adds every entry of <paramref name="other"/>, replacing entries with the same key.</summary>
        public void AddSkin(SkinData other)
        {
            foreach (var kv in other._entries) _entries[kv.Key] = kv.Value;
            foreach (var b in other.Bones) if (!Bones.Contains(b)) Bones.Add(b);
            foreach (var c in other.Constraints) if (!Constraints.Contains(c)) Constraints.Add(c);
        }

        public IEnumerable<(int slot, string name, Attachment attachment)> Entries()
        {
            foreach (var kv in _entries) yield return (kv.Key.slot, kv.Key.name, kv.Value);
        }

        public override string ToString() => Name;
    }
}
