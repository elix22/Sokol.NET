using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// Keys a text's opacity or a modifier's number (plan M9): absolute values, blended on the slot's own copy
    /// (<see cref="TextLive.Values"/>); the shared text is never changed. Applies only while the slot shows the text.
    /// </summary>
    public sealed class TextTimeline : CurveTimeline
    {
        public readonly int SlotIndex;
        public readonly TextAttachment Attachment;
        public readonly TextProperty Property;
        public readonly int Modifier;
        readonly int _start;

        public TextTimeline(int keyCount, int slotIndex, TextAttachment attachment, TextProperty property, int modifier = 0)
            : base(keyCount, TextChannels.Count(property))
        {
            SlotIndex = slotIndex; Attachment = attachment; Property = property;
            Modifier = property == TextProperty.Opacity ? 0 : modifier;
            _start = TextChannels.Start(attachment, property, Modifier);
            if (_start < 0) throw new ArgumentOutOfRangeException(nameof(modifier), $"text '{attachment.Name}' has no modifier {modifier}");
        }

        /// <summary>The property id: slot in the low 20 bits, the setting in the next 4, the modifier in the top 8.</summary>
        internal static long TextId(int slot, TextProperty p, int modifier) => Id(PropertyKind.Text, slot | ((int)p << 20) | (modifier << 24));

        public override IEnumerable<long> PropertyIds { get { yield return TextId(SlotIndex, Property, Modifier); } }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            var slot = skeleton.Slots[SlotIndex];
            if (slot.Attachment != Attachment) return;
            var live = slot.TextFor(Attachment);
            var v = live.Values; var setup = live.Setup;
            if (_start + Channels > v.Length) return;
            for (int ch = 0; ch < Channels; ch++)
            {
                int i = _start + ch;
                float key = ValueAt(time, ch);
                if (mode == MixMode.Add) v[i] += (key - setup[i]) * alpha;
                else v[i] += (key - v[i]) * alpha;
            }
        }

        /// <summary>Back to the text's own value (the player's reset for a property no key holds any more).</summary>
        internal static void ResetSlot(SkeletonInstance s, int target)
        {
            int slotIndex = target & 0xfffff;
            if ((uint)slotIndex >= (uint)s.Slots.Length) return;
            var slot = s.Slots[slotIndex];
            if (slot.Attachment is not TextAttachment shown) return;
            var live = slot.TextFor(shown);
            var p = (TextProperty)((target >> 20) & 0xf);
            int start = TextChannels.Start(shown, p, (int)((uint)target >> 24));
            if (start < 0 || start + TextChannels.Count(p) > live.Values.Length) return;
            Array.Copy(live.Setup, start, live.Values, start, TextChannels.Count(p));
        }
    }
}
