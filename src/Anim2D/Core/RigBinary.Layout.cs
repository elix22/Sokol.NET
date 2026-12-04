using System;
using System.IO;

namespace Anim2D
{
    // Layouts in a game data file (plan M10): a block at the end of the optional tail, with the attachments that fit
    // their bone's box (and an image's slice).
    public static partial class RigBinary
    {
        static void WriteLayouts(Out o, SkeletonData d, StringTable st)
        {
            o.U32((uint)d.Layouts.Count);
            foreach (var l in d.Layouts)
            {
                o.U32((uint)l.Bone.Index);
                o.U8((byte)l.WidthMode); o.F32(l.Width); o.U8((byte)l.HeightMode); o.F32(l.Height);
                o.F32(l.MinWidth); o.F32(l.MaxWidth); o.F32(l.MinHeight); o.F32(l.MaxHeight); o.F32(l.Aspect); o.F32(l.Grow);
                E(o, l.Margin); E(o, l.Padding);
                o.U8(l.Pinned ? (byte)1 : (byte)0); o.F32(l.PinLeft); o.F32(l.PinTop); o.F32(l.PinRight); o.F32(l.PinBottom);
                o.U8((byte)l.Direction); o.U8(l.Wrap ? (byte)1 : (byte)0); o.U32((uint)l.Columns); o.F32(l.GapX); o.F32(l.GapY);
                o.U8((byte)l.AlignItems); o.U8((byte)l.Justify);
                o.U8((byte)((l.RightToLeft ? 1 : 0) | (l.Clip ? 2 : 0) | (l.Snap ? 4 : 0) | (l.Endless ? 8 : 0) | (l.ScrollBar ? 16 : 0)));
                o.U8((byte)l.Scroll);
            }
            // fitted attachments: (skin, slot, name, kind, slice)
            var fitted = new System.Collections.Generic.List<(int skin, int slot, string name, Attachment a)>();
            for (int si = 0; si < d.Skins.Count; si++)
                foreach (var (slot, name, a) in d.Skins[si].Entries())
                    if (a is ShapeAttachment { FitLayout: true } or TextAttachment { FitLayout: true } or RegionAttachment { FitLayout: true }) fitted.Add((si, slot, name, a));
            fitted.Sort((x, y) => x.skin != y.skin ? x.skin.CompareTo(y.skin) : x.slot != y.slot ? x.slot.CompareTo(y.slot) : string.CompareOrdinal(x.name, y.name));
            o.U32((uint)fitted.Count);
            foreach (var (skin, slot, name, a) in fitted)
            {
                o.U32((uint)skin); o.U32((uint)slot); o.Str(name, st);
                E(o, a is RegionAttachment r ? r.Slice : default);
            }
        }

        static void E(Out o, Edges e) { o.F32(e.Left); o.F32(e.Top); o.F32(e.Right); o.F32(e.Bottom); }
        static Edges E(ref In r) => new(r.F32(), r.F32(), r.F32(), r.F32());

        static void ReadLayouts(ref In r, SkeletonData d)
        {
            uint n = r.Count();
            for (int i = 0; i < n; i++)
            {
                var l = new LayoutData(d.Bones[r.Index(d.Bones.Count)]);
                byte wm = r.U8(); l.Width = r.F32(); byte hm = r.U8(); l.Height = r.F32();
                if (wm > 2 || hm > 2) throw new InvalidDataException("damaged layout");
                l.WidthMode = (LayoutSize)wm; l.HeightMode = (LayoutSize)hm;
                l.MinWidth = r.F32(); l.MaxWidth = r.F32(); l.MinHeight = r.F32(); l.MaxHeight = r.F32(); l.Aspect = r.F32(); l.Grow = r.F32();
                l.Margin = E(ref r); l.Padding = E(ref r);
                l.Pinned = r.U8() != 0; l.PinLeft = r.F32(); l.PinTop = r.F32(); l.PinRight = r.F32(); l.PinBottom = r.F32();
                byte dir = r.U8();
                if (dir > 3) throw new InvalidDataException("damaged layout");
                l.Direction = (LayoutDirection)dir; l.Wrap = r.U8() != 0; l.Columns = Math.Max(1, (int)r.U32()); l.GapX = r.F32(); l.GapY = r.F32();
                byte al = r.U8(), ju = r.U8();
                if (al > 3 || ju > 5) throw new InvalidDataException("damaged layout");
                l.AlignItems = (LayoutAlign)al; l.Justify = (LayoutJustify)ju;
                byte f = r.U8();
                l.RightToLeft = (f & 1) != 0; l.Clip = (f & 2) != 0; l.Snap = (f & 4) != 0; l.Endless = (f & 8) != 0; l.ScrollBar = (f & 16) != 0;
                byte sc = r.U8();
                if (sc > 2) throw new InvalidDataException("damaged layout");
                l.Scroll = (ScrollAxis)sc;
                d.Layouts.Add(l);
            }
            uint nf = r.Count();
            for (int i = 0; i < nf; i++)
            {
                int skin = r.Index(d.Skins.Count), slot = r.Index(d.Slots.Count);
                string name = r.Str() ?? "";
                var slice = E(ref r);
                switch (d.Skins[skin].Get(slot, name))
                {
                    case ShapeAttachment sh: sh.FitLayout = true; break;
                    case TextAttachment tx: tx.FitLayout = true; break;
                    case RegionAttachment rg: rg.FitLayout = true; rg.Slice = slice; break;
                    default: throw new InvalidDataException("damaged fitted attachment");
                }
            }
        }
    }
}
