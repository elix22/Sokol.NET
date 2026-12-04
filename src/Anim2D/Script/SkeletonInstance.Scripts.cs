using System;

namespace Anim2D
{
    public sealed partial class SkeletonInstance
    {
        /// <summary>
        /// The scripts made for this instance, by their index in <see cref="SkeletonData.Scripts"/> (null: a curve script,
        /// which belongs to the data, or a class the game has not registered).
        /// </summary>
        public Script?[] ScriptInstances { get; private set; } = Array.Empty<Script?>();
        NodeScript?[]? _slotScript;         // the node script drawing in each slot
        PathEffectScript?[]? _slotEffect;   // the path effect on each slot (for the shape named by its use)
        int _scriptsVersion = -1;

        void MakeScripts()
        {
            var uses = Data.Scripts;
            _scriptsVersion = Scripts.Version;
            ScriptInstances = uses.Count == 0 ? Array.Empty<Script?>() : new Script?[uses.Count];
            _slotScript = null; _slotEffect = null;
            for (int i = 0; i < uses.Count; i++)
            {
                var use = uses[i];
                if (use.Kind == ScriptKind.Curve) continue;
                var script = Scripts.Create(use.Class);
                if (script == null) continue;
                if (script.Kind != use.Kind) continue;           // a class of another kind than the file says: left out
                script.Init(this, use);
                switch (script)
                {
                    case NodeScript node:
                    {
                        if (FindSlot(use.Target) is not { } slot) continue;
                        node.Slot = slot;
                        (_slotScript ??= new NodeScript?[Slots.Length])[slot.Data.Index] = node;
                        break;
                    }
                    case PathEffectScript effect:
                    {
                        if (FindSlot(use.Target) is not { } slot) continue;
                        (_slotEffect ??= new PathEffectScript?[Slots.Length])[slot.Data.Index] = effect;
                        break;
                    }
                }
                ScriptInstances[i] = script;
            }
        }

        /// <summary>The script made for the use named <paramref name="name"/>, or null.</summary>
        public Script? FindScript(string name)
        {
            int i = Data.FindScript(name);
            return i >= 0 && i < ScriptInstances.Length ? ScriptInstances[i] : null;
        }

        internal NodeScript? NodeScriptOf(SkeletonSlot slot) => _slotScript?[slot.Data.Index];

        /// <summary>The path effect on <paramref name="slot"/>'s <paramref name="shape"/>, or null.</summary>
        internal PathEffectScript? EffectOf(SkeletonSlot slot, ShapeAttachment shape)
        {
            var e = _slotEffect?[slot.Data.Index];
            return e != null && (e.Data.Attachment.Length == 0 || e.Data.Attachment == shape.Name) ? e : null;
        }

        /// <summary>
        /// Advances only the node scripts (as <see cref="Animate"/> does after the animations): for a tool that poses the
        /// skeleton itself and still wants its scripts alive (an editor's stage).
        /// </summary>
        public void RunScripts(float delta) => AdvanceScripts(delta);

        void AdvanceScripts(float delta)
        {
            // classes registered or removed since (the editor loaded the game's code again): the scripts made anew
            if (_scriptsVersion != Scripts.Version && Data.Scripts.Count > 0) MakeScripts();
            var nodes = _slotScript;
            if (nodes == null) return;
            for (int i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                if (n == null) continue;
                if (!n.Started) { n.Started = true; n.Start(); }
                n.Advance(delta);
            }
        }

        /// <summary>
        /// A pointer (world units) to the node scripts, the top one first (draw order): each hears it in its bone's space.
        /// True when one took it. A state machine's <see cref="StateMachineInstance.Pointer(int, float, float, StateMachineInstance.PointerPhase)"/>
        /// asks this first.
        /// </summary>
        public bool ScriptPointer(float x, float y, StateMachineInstance.PointerPhase phase)
        {
            if (_slotScript == null) return false;
            for (int i = DrawOrder.Length - 1; i >= 0; i--)
            {
                var n = _slotScript[DrawOrder[i].Data.Index];
                if (n == null || !n.Bone.Active) continue;
                var local = n.Bone.WorldToLocal(new System.Numerics.Vector2(x, y));
                if (n.Pointer(local.X, local.Y, phase)) return true;
            }
            return false;
        }
    }
}
