using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// Draw order keys for one group of slots: each key orders only the group's slots, among the places they hold;
    /// every other slot keeps its place (so two groups, or a group and a full draw order key, can play at once).
    /// </summary>
    public sealed class DrawOrderGroupTimeline : Timeline
    {
        /// <summary>The group's slots, in setup order.</summary>
        public readonly int[] Group;
        /// <summary>Per key: the group's slot indices in draw order, or null for their setup order.</summary>
        public readonly int[]?[] Orders;

        public DrawOrderGroupTimeline(int keyCount, int[] group) : base(keyCount)
        {
            if (group.Length == 0) throw new ArgumentException("a draw order group needs slots", nameof(group));
            Group = group; Orders = new int[]?[keyCount];
        }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.DrawOrder, 1 + Group[0]); } }

        public void SetKey(int key, float time, int[]? order)
        {
            if (order != null && order.Length != Group.Length) throw new ArgumentException("a group key orders exactly the group's slots");
            Times[key] = time; Orders[key] = order;
        }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            int k = KeyIndex(time);
            if (k < 0) return;
            var order = Orders[k] ?? Group;
            var dst = skeleton.DrawOrder;
            Span<int> places = Group.Length <= 64 ? stackalloc int[Group.Length] : new int[Group.Length];
            int n = 0;
            for (int i = 0; i < dst.Length && n < places.Length; i++)
                if (Array.IndexOf(Group, dst[i].Data.Index) >= 0) places[n++] = i;
            for (int j = 0; j < n; j++) dst[places[j]] = skeleton.Slots[order[j]];
        }
    }

    /// <summary>A slot always drawn just above (or just below) another, whatever the draw order says.</summary>
    public sealed class DrawRule
    {
        public SlotData Slot = null!, Target = null!;
        public bool Above = true;
        /// <summary>Whether a new character starts with the rule on (<see cref="SkeletonInstance.DrawRuleOn"/> switches it).</summary>
        public bool Active = true;
    }

    /// <summary>A group of slots of which only one is shown (a hand that holds one of several props).</summary>
    public sealed class SoloData
    {
        public readonly string Name;
        public readonly List<SlotData> Slots = new();
        /// <summary>The one shown in the setup pose (index into <see cref="Slots"/>; -1 none).</summary>
        public int Active;
        public SoloData(string name) { Name = name; }
    }

    /// <summary>Keys which child of a solo group is shown (stepped).</summary>
    public sealed class SoloTimeline : Timeline
    {
        public readonly int SoloIndex;
        public readonly int[] Values;

        public SoloTimeline(int keyCount, int soloIndex) : base(keyCount) { SoloIndex = soloIndex; Values = new int[keyCount]; }

        public override bool Discrete => true;
        public override IEnumerable<long> PropertyIds { get { yield return Id(PropertyKind.Solo, SoloIndex); } }

        public void SetKey(int key, float time, int active) { Times[key] = time; Values[key] = active; }

        public override void Apply(SkeletonInstance skeleton, float time, float alpha, MixMode mode)
        {
            int k = KeyIndex(time);
            if (k >= 0) skeleton.SoloActive[SoloIndex] = Values[k];
        }
    }
}
