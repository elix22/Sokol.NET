using System;
using System.Collections.Generic;

namespace Anim2D
{
    // ── Data ─────────────────────────────────────────────────────────────────────────────────────────

    public enum ValueKind : byte { Number, Boolean, Trigger }

    /// <summary>A data value the game sets and the state machine reads (the one mechanism for input: no separate "inputs").</summary>
    public sealed class ValueDef
    {
        public readonly string Name;
        public ValueKind Kind;
        public float Number;
        public bool Boolean;
        public ValueDef(string name, ValueKind kind) { Name = name; Kind = kind; }
    }

    public enum StateKind : byte { Entry, Exit, Any, Animation, Blend1D, Blend2D, BlendDirect }

    /// <summary>One animation of a blend state: where it sits (1D: X; 2D: X, Y), or, for a direct blend, the value that is its weight.</summary>
    public sealed class BlendPoint
    {
        public AnimationData Animation = null!;
        public float X, Y;
        public string? Weight;
    }

    /// <summary>Script: the condition script use named by <see cref="ConditionData.Value"/> decides (plan M11).</summary>
    public enum ConditionOp : byte { Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual, IsTrue, IsFalse, Triggered, Script }

    public struct ConditionData
    {
        public string Value;
        public ConditionOp Op;
        public float Number;
    }

    /// <summary>Script: runs the action script use named by <see cref="ActionData.Name"/> (plan M11).</summary>
    public enum ActionKind : byte { SetNumber, SetBoolean, FireTrigger, Event, MoveBoneToPointer, Script }

    /// <summary>Done on entering or leaving a state, or on a transition: set a value, fire a trigger, or report an event.</summary>
    public struct ActionData
    {
        public ActionKind Kind;
        public string Name;
        public float Number;
        public bool Boolean;
    }

    public sealed class TransitionData
    {
        /// <summary>Index of the state it goes to, in its layer.</summary>
        public int To;
        public float Duration;
        public MixEase Easing;
        /// <summary>When at least 0: the source state must have played this long first (seconds, or a fraction of its animation).</summary>
        public float ExitTime = -1;
        public bool ExitTimeIsFraction;
        /// <summary>The state left stops moving while the transition fades it out.</summary>
        public bool PauseSource;
        /// <summary>Another transition may start while this one is still fading.</summary>
        public bool Interruptible = true;
        public bool Enabled = true;
        /// <summary>When several transitions are ready at once and any has a weight other than 1, one is chosen at random by weight.</summary>
        public float Weight = 1;
        public readonly List<ConditionData> Conditions = new();
        public readonly List<ActionData> Actions = new();
    }

    public sealed class StateData
    {
        /// <summary>The state's name (the editor renames it; transitions refer to states by index).</summary>
        public string Name;
        /// <summary>Where the editor's graph shows the state (editor layout only: project file, not the game data file).</summary>
        public float GraphX, GraphY;
        public StateKind Kind;
        public AnimationData? Animation;
        public float Speed = 1;
        public bool Loop = true;
        /// <summary>1D and 2D blend states: the points share one cycle - its length the weighted mean of theirs, each
        /// point's entry run at its own length over it - so feet stay in step while the blend moves (walk 0.5 s and run
        /// 0.4 s at half way: both cycle in 0.45 s). Off: each point plays at its own length.</summary>
        public bool SyncCycles;
        /// <summary>Blend states: the values that place the blend (1D: X; 2D: X and Y).</summary>
        public string? XValue, YValue;
        public readonly List<BlendPoint> Points = new();
        public readonly List<TransitionData> Transitions = new();
        public readonly List<ActionData> OnEnter = new(), OnExit = new();
        public StateData(string name, StateKind kind) { Name = name; Kind = kind; }
    }

    /// <summary>A layer runs beside the others; later layers override earlier ones on what they both key.</summary>
    public sealed class LayerData
    {
        public readonly string Name;
        public readonly List<StateData> States = new();
        public LayerData(string name) { Name = name; }
        public int Find(string state) => States.FindIndex(s => s.Name == state);
        public int Entry => States.FindIndex(s => s.Kind == StateKind.Entry);
        public int Any => States.FindIndex(s => s.Kind == StateKind.Any);
    }

    /// <summary>Two values scrub two animations (a stick, a gaze): each animation is shown at the time its value places it.</summary>
    public sealed class JoystickData
    {
        public string XValue = "", YValue = "";
        public AnimationData? XAnimation, YAnimation;
        public float Min = -1, Max = 1;
    }

    /// <summary>Pointer kinds (on a hit shape), and keyboard and gamepad kinds (plan M10: no target; <see cref="ListenerData.Key"/>).</summary>
    public enum ListenerKind : byte { Enter, Exit, Move, Down, Up, Click, DragStart, Drag, DragEnd, KeyDown, KeyUp, ButtonDown, ButtonUp }

    /// <summary>Which mouse button a listener answers (touch is Left). Enter, exit and move answer any.</summary>
    public enum PointerButton : byte { Any, Left, Right, Middle }

    /// <summary>
    /// Runs actions when a pointer does something on a hit shape (named by its slot). A listener that blocks makes the
    /// game's pointer call answer "blocked", so what lies behind the character is not touched too.
    /// </summary>
    public sealed class ListenerData
    {
        public string Target = "";
        public ListenerKind Kind;
        public bool Blocks = true;
        /// <summary>Down, up, click and drag listeners: only for this button.</summary>
        public PointerButton Button = PointerButton.Any;
        /// <summary>Capture phase: runs before the machines of nested parts hear the pointer, and a blocking one keeps it from them.</summary>
        public bool Capture;
        /// <summary>A key or gamepad listener: the key (the game's key code, e.g. Sokol's) or the gamepad button; 0 = any.</summary>
        public int Key;
        public bool IsKeyOrButton => Kind >= ListenerKind.KeyDown;
        public readonly List<ActionData> Actions = new();
    }

    public sealed class StateMachineData
    {
        public readonly string Name;
        public readonly List<ValueDef> Values = new();
        public readonly List<LayerData> Layers = new();
        public readonly List<JoystickData> Joysticks = new();
        public readonly List<ListenerData> Listeners = new();
        public StateMachineData(string name) { Name = name; }
        public ValueDef? FindValue(string name) => Values.Find(v => v.Name == name);
    }

    // ── Instance ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Drives a character's tracks from its data values. Each update: transitions are chosen from the values, the tracks
    /// follow, the character is animated and posed. The game sets values, reads <see cref="Events"/> after the update, and
    /// may stop updating while <see cref="Settled"/> (nothing left to animate).
    /// </summary>
    public sealed class StateMachineInstance
    {
        /// <summary>Tracks each layer may use: one per animation of its largest blend state.</summary>
        public const int TracksPerLayer = 8;

        public readonly StateMachineData Data;
        public readonly SkeletonInstance Skeleton;
        /// <summary>Events of the last update, in order: fired by actions and by the animations' event keys.</summary>
        public readonly List<string> Events = new();
        /// <summary>True when the last update had nothing left to animate.</summary>
        public bool Settled { get; private set; }
        /// <summary>A data model applied each update after the animations, before the world transforms.</summary>
        public DataInstance? Bound;

        sealed class Value { public ValueKind Kind; public float Number; public bool Boolean, Triggered; }
        readonly Dictionary<string, Value> _values = new(StringComparer.Ordinal);
        // the same values as a list (made with the machine; none are added later), walked each update with an index
        readonly List<Value> _valueList = new();
        // the transitions ready to be taken, found anew each update (one list, reused)
        readonly List<TransitionData> _ready = new();

        sealed class LayerState
        {
            public int Current = -1, Previous = -1;
            public float StateTime, TransitionLeft;
            public TransitionData? Transition;
        }
        readonly LayerState[] _layers;
        readonly List<(Value value, Func<float> get)> _properties = new();
        float _viewWidth, _viewHeight;

        /// <summary>The size of the view the character is shown in, for conditions on "@width" and "@height".</summary>
        public void SetViewSize(float width, float height) { _viewWidth = width; _viewHeight = height; }

        Func<float>? Property(string name)
        {
            if (name == "@width") return () => _viewWidth;
            if (name == "@height") return () => _viewHeight;
            var parts = name.Split('.');
            if (parts.Length != 3) return null;
            if (parts[0] == "@bone" && Skeleton.FindBone(parts[1]) is { } b)
                return parts[2] switch
                {
                    "x" => () => b.Pose.X, "y" => () => b.Pose.Y, "rotation" => () => b.Pose.Rotation,
                    "scaleX" => () => b.Pose.ScaleX, "scaleY" => () => b.Pose.ScaleY,
                    "worldX" => () => b.WorldX, "worldY" => () => b.WorldY,
                    _ => null,
                };
            if (parts[0] == "@slot" && Skeleton.FindSlot(parts[1]) is { } sl)
                return parts[2] switch { "alpha" => () => sl.Color.A, "red" => () => sl.Color.R, "green" => () => sl.Color.G, "blue" => () => sl.Color.B, _ => null };
            return null;
        }
        readonly Random _random;
        bool _started;

        public StateMachineInstance(SkeletonInstance skeleton, StateMachineData data, int seed = 1)
        {
            Skeleton = skeleton; Data = data;
            _random = new Random(seed);
            for (int i = 0; i < data.Values.Count; i++) { var v = data.Values[i]; _values[v.Name] = new Value { Kind = v.Kind, Number = v.Number, Boolean = v.Boolean }; }
            // Conditions may test "@width" / "@height" (set by the game, SetViewSize) or a bone or slot property
            // ("@bone.head.rotation", "@slot.ring.alpha"): each becomes a number value read once per update.
            for (int li = 0; li < data.Layers.Count; li++)
                for (int si = 0; si < data.Layers[li].States.Count; si++)
                {
                    var transitions = data.Layers[li].States[si].Transitions;
                    for (int ti = 0; ti < transitions.Count; ti++)
                        for (int ci = 0; ci < transitions[ti].Conditions.Count; ci++)
                        {
                            var c = transitions[ti].Conditions[ci];
                            if (c.Value.StartsWith('@') && !_values.ContainsKey(c.Value) && Property(c.Value) is { } get)
                            {
                                var v = new Value { Kind = ValueKind.Number };
                                _values[c.Value] = v;
                                _properties.Add((v, get));
                            }
                        }
                }
            _valueList.AddRange(_values.Values);
            _layers = new LayerState[data.Layers.Count];
            for (int i = 0; i < _layers.Length; i++) _layers[i] = new LayerState();
            skeleton.Tracks.EventFired += (_, e) => Events.Add(e.Data.Name);
        }

        // ── Values ──

        public float GetNumber(string name) => _values.TryGetValue(name, out var v) ? v.Number : 0;
        public bool GetBoolean(string name) => _values.TryGetValue(name, out var v) && v.Boolean;
        public void SetNumber(string name, float x) { if (_values.TryGetValue(name, out var v)) v.Number = x; }
        public void SetBoolean(string name, bool b) { if (_values.TryGetValue(name, out var v)) v.Boolean = b; }
        /// <summary>Fires a trigger: true for the next update's transitions, then cleared.</summary>
        public void Fire(string name) { if (_values.TryGetValue(name, out var v)) v.Triggered = true; }

        /// <summary>The state a layer is in (its name), or null before the first update.</summary>
        /// <summary>The transition a layer is mixing through now, or null.</summary>
        public TransitionData? ActiveTransition(int layer) => _layers[layer].TransitionLeft > 0 ? _layers[layer].Transition : null;

        /// <summary>Seconds the layer has been in its current state.</summary>
        public float TimeInState(int layer) => _layers[layer].StateTime;

        public string? CurrentState(int layer) =>
            _layers[layer].Current < 0 ? null : Data.Layers[layer].States[_layers[layer].Current].Name;

        // ── Update ──

        public void Update(float delta) => Step(delta, true);

        /// <summary>
        /// One update. A machine of a nested part runs without world transforms (<paramref name="world"/> false): the parent
        /// skeleton places the part and computes them afterwards.
        /// </summary>
        internal void Step(float delta, bool world)
        {
            Events.Clear();
            // Events fired by pointers since the last update are reported with this one.
            Events.AddRange(_pointerEvents);
            _pointerEvents.Clear();
            for (int i = 0; i < _properties.Count; i++) _properties[i].value.Number = _properties[i].get();
            for (int l = 0; l < _layers.Length; l++)
            {
                var ls = _layers[l];
                var layer = Data.Layers[l];
                if (!_started) { ls.Current = layer.Entry; ls.StateTime = 0; }
                // Instant transitions may chain; a few at most in one update.
                for (int hop = 0; hop < 8; hop++)
                {
                    var t = Choose(layer, ls);
                    if (t == null) break;
                    Go(l, layer, ls, t);
                    if (t.Duration > 0) break;
                }
            }
            _started = true;
            var values = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_valueList);
            for (int i = 0; i < values.Length; i++) values[i].Triggered = false;

            // Blend weights come from the values alone: set before the tracks are applied.
            for (int l = 0; l < _layers.Length; l++) SetBlendWeights(l, Data.Layers[l].States[_layers[l].Current]);
            Skeleton.Animate(delta);
            BubbleNestedEvents();
            var s286 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data.Joysticks);
            for (int i286 = 0; i286 < s286.Length; i286++) { var j = s286[i286]; ApplyJoystick(j); }
            Bound?.Apply(delta);
            if (world) Skeleton.UpdateWorldTransform();
            for (int l = 0; l < _layers.Length; l++)
            {
                var ls = _layers[l];
                ls.StateTime += delta;
                if (ls.TransitionLeft > 0) { ls.TransitionLeft -= delta; if (ls.TransitionLeft <= 0) ls.Transition = null; }
            }
            Settled = ComputeSettled();
        }

        TransitionData? Choose(LayerData layer, LayerState ls)
        {
            if (ls.Current < 0) return null;
            if (ls.Transition is { Interruptible: false } && ls.TransitionLeft > 0) return null;
            var ready = _ready;
            ready.Clear();
            bool weighted = false;
            void Consider(StateData from, bool fromAny)
            {
                var s307 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(from.Transitions);
                for (int i307 = 0; i307 < s307.Length; i307++)
                {
                    var t = s307[i307];
                    if (!t.Enabled || (fromAny && t.To == ls.Current)) continue;
                    if (!ExitTimeReached(from, t, ls, fromAny) || !ConditionsHold(t)) continue;
                    ready.Add(t);
                    if (t.Weight != 1) weighted = true;
                }
            }
            Consider(layer.States[ls.Current], false);
            if (layer.Any is int any && any >= 0 && any != ls.Current) Consider(layer.States[any], true);
            if (ready.Count == 0) return null;
            if (!weighted || ready.Count == 1) return ready[0];
            float total = 0;
            var s320 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ready);
            for (int i320 = 0; i320 < s320.Length; i320++) { var t = s320[i320]; total += MathF.Max(0, t.Weight); }
            float pick = (float)_random.NextDouble() * total;
            var s322 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(ready);
            for (int i322 = 0; i322 < s322.Length; i322++) { var t = s322[i322]; { pick -= MathF.Max(0, t.Weight); if (pick <= 0) return t; } }
            return ready[^1];
        }

        bool ExitTimeReached(StateData from, TransitionData t, LayerState ls, bool fromAny)
        {
            if (t.ExitTime < 0 || fromAny) return true;
            float need = t.ExitTime;
            if (t.ExitTimeIsFraction) need *= MathF.Max(from.Animation?.Duration ?? 0, 0) / MathF.Max(from.Speed, 1e-4f);
            return ls.StateTime + 1e-5f >= need;
        }

        bool ConditionsHold(TransitionData t)
        {
            var s336 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(t.Conditions);
            for (int i336 = 0; i336 < s336.Length; i336++)
            {
                var c = s336[i336];
                if (c.Op == ConditionOp.Script)
                {
                    if (Skeleton.FindScript(c.Value) is not ConditionScript cs || !cs.Test(this)) return false;
                    continue;
                }
                if (!_values.TryGetValue(c.Value, out var v)) return false;
                bool ok = c.Op switch
                {
                    ConditionOp.Equal => v.Kind == ValueKind.Boolean ? v.Boolean == (c.Number != 0) : MathF.Abs(v.Number - c.Number) < 1e-5f,
                    ConditionOp.NotEqual => v.Kind == ValueKind.Boolean ? v.Boolean != (c.Number != 0) : MathF.Abs(v.Number - c.Number) >= 1e-5f,
                    ConditionOp.Less => v.Number < c.Number,
                    ConditionOp.LessOrEqual => v.Number <= c.Number,
                    ConditionOp.Greater => v.Number > c.Number,
                    ConditionOp.GreaterOrEqual => v.Number >= c.Number,
                    ConditionOp.IsTrue => v.Boolean,
                    ConditionOp.IsFalse => !v.Boolean,
                    ConditionOp.Triggered => v.Triggered,
                    _ => false,
                };
                if (!ok) return false;
            }
            return true;
        }

        void Go(int l, LayerData layer, LayerState ls, TransitionData t)
        {
            var from = layer.States[ls.Current];
            var to = layer.States[t.To];
            // A trigger is used up by the transition it starts (it cannot start a second one in the same update).
            var s362 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(t.Conditions);
            for (int i362 = 0; i362 < s362.Length; i362++) { var c = s362[i362]; if (c.Op == ConditionOp.Triggered && _values.TryGetValue(c.Value, out var tv)) tv.Triggered = false; }
            Run(from.OnExit);
            Run(t.Actions);
            ls.Previous = ls.Current;
            ls.Current = t.To;
            ls.StateTime = 0;
            ls.Transition = t;
            ls.TransitionLeft = t.Duration;
            var tracks = Skeleton.Tracks;
            int baseTrack = l * TracksPerLayer;
            if (t.PauseSource)
                for (int i = 0; i < TracksPerLayer; i++) if (tracks.GetCurrent(baseTrack + i) is { } e) e.TimeScale = 0;
            int used = 0;
            switch (to.Kind)
            {
                case StateKind.Animation when to.Animation != null:
                {
                    var e = tracks.Play(baseTrack, to.Animation, to.Loop);
                    e.MixDuration = t.Duration; e.MixEase = t.Easing; e.TimeScale = to.Speed;
                    used = 1;
                    break;
                }
                case StateKind.Blend1D or StateKind.Blend2D or StateKind.BlendDirect:
                    for (int i = 0; i < to.Points.Count && i < TracksPerLayer; i++)
                    {
                        var e = tracks.Play(baseTrack + i, to.Points[i].Animation, true);
                        e.MixDuration = t.Duration; e.MixEase = t.Easing; e.TimeScale = to.Speed;
                        used++;
                    }
                    break;
            }
            for (int i = used; i < TracksPerLayer; i++)
                if (tracks.GetCurrent(baseTrack + i) is { } e && e.Animation != TrackPlayer.Empty) tracks.PlayEmpty(baseTrack + i, t.Duration);
            Run(to.OnEnter);
        }

        void Run(List<ActionData> actions)
        {
            var span = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(actions);
            for (int ai = 0; ai < span.Length; ai++)
            {
                var a = span[ai];
                switch (a.Kind)
                {
                    case ActionKind.SetNumber: SetNumber(a.Name, a.Number); break;
                    case ActionKind.SetBoolean: SetBoolean(a.Name, a.Boolean); break;
                    case ActionKind.FireTrigger: Fire(a.Name); break;
                    case ActionKind.Event: (_inPointer ? _pointerEvents : Events).Add(a.Name); break;
                    case ActionKind.MoveBoneToPointer: MoveBone(a.Name); break;
                    case ActionKind.Script: if (Skeleton.FindScript(a.Name) is ActionScript script) script.Run(this); break;
                }
            }
        }

        // ── Pointers ──

        public enum PointerPhase : byte { Move, Down, Up, Cancel }
        public enum PointerResult : byte { Miss, Hit, Blocked }

        sealed class Finger { public string? Hover, Pressed; public bool Dragging; public float DownX, DownY; }
        readonly Dictionary<int, Finger> _fingers = new(), _captureFingers = new();
        readonly List<string> _pointerEvents = new();
        bool _inPointer;
        readonly SkeletonHits _hits = new();
        float _px, _py;
        /// <summary>How far (world units) a pressed pointer moves before it counts as a drag, not a click.</summary>
        public float DragThreshold = 6f;

        /// <summary>
        /// A pointer (world units, as the character is drawn; one id per finger). Runs the listeners it sets off and
        /// says whether it touched one (and whether that one blocks).
        /// </summary>
        public PointerResult Pointer(int finger, float x, float y, PointerPhase phase) => Pointer(finger, x, y, phase, PointerButton.Left);

        /// <summary>A key pressed or let go (the game's key code): key listeners for it (or for any key) run. True when one ran.</summary>
        public bool Key(int key, bool down) => KeyOrButton(down ? ListenerKind.KeyDown : ListenerKind.KeyUp, key);

        /// <summary>A gamepad button pressed or let go: button listeners for it (or for any button) run. True when one ran.</summary>
        public bool GamepadButton(int button, bool down) => KeyOrButton(down ? ListenerKind.ButtonDown : ListenerKind.ButtonUp, button);

        bool KeyOrButton(ListenerKind kind, int code)
        {
            bool ran = false;
            var listeners = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data.Listeners);
            for (int li = 0; li < listeners.Length; li++)
            {
                var l = listeners[li];
                if (l.Kind != kind || (l.Key != 0 && l.Key != code)) continue;
                Run(l.Actions);
                ran = true;
            }
            return ran;
        }

        /// <summary>As <see cref="Pointer(int, float, float, PointerPhase)"/>, for a mouse button (touch is Left).</summary>
        public PointerResult Pointer(int finger, float x, float y, PointerPhase phase, PointerButton button)
        {
            // node scripts (plan M11) hear it first: one that takes it keeps it from the listeners
            if (Skeleton.ScriptPointer(x, y, phase)) return PointerResult.Blocked;
            bool own = Data.Listeners.Count > 0;
            string? hit = null;
            if (own)
            {
                if (!_fingers.TryGetValue(finger, out _)) _fingers[finger] = new Finger();
                if (!_captureFingers.TryGetValue(finger, out _)) _captureFingers[finger] = new Finger();
                _px = x; _py = y;
                _hits.Update(Skeleton);
                hit = phase == PointerPhase.Cancel ? null : _hits.HitTest(x, y)?.slot.Data.Name;
            }
            // Capture phase: this machine's capture listeners first; a blocking one under the pointer keeps it from the
            // nested parts. Each phase keeps its own state of the finger (what it hovers and pressed).
            bool captured = false;
            if (own && HasCapture())
            {
                Pass(_captureFingers[finger], hit, phase, x, y, button, capture: true, commit: true);
                if (hit != null)
                    for (int i455 = 0; i455 < Data.Listeners.Count; i455++)
                    { var l = Data.Listeners[i455];
                        if (l.Capture && l.Blocks && l.Target == hit && (l.Button == PointerButton.Any || l.Button == button)) { captured = true; break; }
                    }
            }
            // The machines of nested parts (each copy of a repeated part too) hear it next; one that blocks it keeps it
            // from this machine's own shapes.
            var nested = captured ? PointerResult.Miss : PointerNested(finger, x, y, phase, button);
            if (!own) return nested;
            string? at = nested == PointerResult.Blocked && !captured ? null : hit;
            Pass(_fingers[finger], at, phase, x, y, button, capture: false, commit: true);
            if (phase == PointerPhase.Cancel) { _fingers.Remove(finger); _captureFingers.Remove(finger); }
            // The answer is about what is under the pointer now: blocked when a listener of that shape blocks, else a hit
            // when there is a shape at all (leaving another shape does not block this one).
            if (at == null) return nested;
            var s468 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data.Listeners);
            for (int i468 = 0; i468 < s468.Length; i468++) { var l = s468[i468]; if (l.Target == at && l.Blocks) return PointerResult.Blocked; }
            return PointerResult.Hit;
        }

        bool HasCapture() { for (int i472 = 0; i472 < Data.Listeners.Count; i472++) { var l = Data.Listeners[i472]; if (l.Capture) return true; } return false; }

        /// <summary>One phase: the listener kinds this pointer sets off, run for the listeners of that phase and button.</summary>
        void Pass(Finger f, string? at, PointerPhase phase, float x, float y, PointerButton button, bool capture, bool commit)
        {
            string? hover = f.Hover, pressed = f.Pressed;
            bool dragging = f.Dragging;
            float downX = f.DownX, downY = f.DownY;
            void Fire(string? target, ListenerKind kind)
            {
                if (target == null) return;
                bool buttoned = kind is not (ListenerKind.Enter or ListenerKind.Exit or ListenerKind.Move);
                _inPointer = true;
                var listeners = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Data.Listeners);
                for (int li = 0; li < listeners.Length; li++)
                {
                    var l = listeners[li];
                    if (l.Kind == kind && l.Target == target && l.Capture == capture && (!buttoned || l.Button == PointerButton.Any || l.Button == button))
                        Run(l.Actions);
                }
                _inPointer = false;
            }
            if (at != hover) { Fire(hover, ListenerKind.Exit); Fire(at, ListenerKind.Enter); hover = at; }
            switch (phase)
            {
                case PointerPhase.Down:
                    pressed = at; dragging = false; downX = x; downY = y;
                    Fire(at, ListenerKind.Down);
                    break;
                case PointerPhase.Move:
                    if (pressed != null)
                    {
                        float dx = x - downX, dy = y - downY;
                        if (!dragging && dx * dx + dy * dy > DragThreshold * DragThreshold) { dragging = true; Fire(pressed, ListenerKind.DragStart); }
                        if (dragging) Fire(pressed, ListenerKind.Drag);
                    }
                    Fire(at, ListenerKind.Move);
                    break;
                case PointerPhase.Up:
                    Fire(at, ListenerKind.Up);
                    if (dragging) Fire(pressed, ListenerKind.DragEnd);
                    else if (pressed != null && pressed == at) Fire(at, ListenerKind.Click);
                    pressed = null; dragging = false;
                    break;
                case PointerPhase.Cancel:
                    if (dragging) Fire(pressed, ListenerKind.DragEnd);
                    break;
            }
            if (commit) { f.Hover = hover; f.Pressed = pressed; f.Dragging = dragging; f.DownX = downX; f.DownY = downY; }
        }

        PointerResult PointerNested(int finger, float x, float y, PointerPhase phase, PointerButton button)
        {
            var result = PointerResult.Miss;
            var order = Skeleton.DrawOrder;
            for (int i = order.Length - 1; i >= 0; i--)
            {
                var slot = order[i];
                if (slot.Repeating)
                    for (int k = slot.Repeats.Count - 1; k >= 0; k--) result = Max(result, slot.Repeats[k].Machine?.Pointer(finger, x, y, phase, button));
                else result = Max(result, slot.Part?.Machine?.Pointer(finger, x, y, phase, button));
            }
            return result;
            static PointerResult Max(PointerResult a, PointerResult? b) => b is { } r && r > a ? r : a;
        }

        /// <summary>Events of nested parts' machines, reported as "slot/event", or "slot/item/event" for a repeated part.</summary>
        void BubbleNestedEvents()
        {
            var s541 = Skeleton.Slots.AsSpan();
            for (int i541 = 0; i541 < s541.Length; i541++)
            {
                var slot = s541[i541];
                if (slot.Repeating)
                {
                    for (int k = 0; k < slot.Repeats.Count; k++)
                        if (slot.Repeats[k].Machine is { Events.Count: > 0 } m) for (int i546 = 0; i546 < m.Events.Count; i546++) { var e = m.Events[i546]; Events.Add($"{slot.Data.Name}/{k}/{e}"); }
                }
                else if (slot.Part?.Machine is { Events.Count: > 0 } m) for (int i548 = 0; i548 < m.Events.Count; i548++) { var e = m.Events[i548]; Events.Add($"{slot.Data.Name}/{e}"); }
            }
        }

        /// <summary>The bone's animated pose moved to the last pointer (an aim or drag target, usually not keyed).</summary>
        void MoveBone(string name)
        {
            var b = Skeleton.FindBone(name);
            if (b == null) return;
            var local = b.Parent != null ? b.Parent.WorldToLocal(new System.Numerics.Vector2(_px, _py))
                : new System.Numerics.Vector2((_px - Skeleton.X) / (Skeleton.ScaleX == 0 ? 1 : Skeleton.ScaleX), (_py - Skeleton.Y) / (Skeleton.ScaleY == 0 ? 1 : Skeleton.ScaleY));
            b.Pose.X = local.X; b.Pose.Y = local.Y;
        }

        // Each blend track's alpha: animations applied one after the other with alpha w_i / (w_0 + … + w_i) give the
        // weighted average; a direct blend applies each with its own weight.
        readonly float[] _w = new float[TracksPerLayer];

        void SetBlendWeights(int l, StateData s)
        {
            if (s.Kind is not (StateKind.Blend1D or StateKind.Blend2D or StateKind.BlendDirect)) return;
            int n = Math.Min(s.Points.Count, TracksPerLayer);
            if (n == 0) return;
            Array.Clear(_w);
            if (s.Kind == StateKind.Blend1D)
            {
                float x = GetNumber(s.XValue ?? "");
                // Two neighbours along X share the weight; beyond the ends, the end point has it all.
                int lo = -1, hi = -1;
                for (int i = 0; i < n; i++)
                {
                    float px = s.Points[i].X;
                    if (px <= x && (lo < 0 || px > s.Points[lo].X)) lo = i;
                    if (px >= x && (hi < 0 || px < s.Points[hi].X)) hi = i;
                }
                if (lo < 0) _w[hi] = 1;
                else if (hi < 0) _w[lo] = 1;
                else if (lo == hi || s.Points[hi].X - s.Points[lo].X < 1e-6f) _w[lo] = 1;
                else { float f = (x - s.Points[lo].X) / (s.Points[hi].X - s.Points[lo].X); _w[lo] = 1 - f; _w[hi] = f; }
            }
            else if (s.Kind == StateKind.Blend2D)
            {
                float x = GetNumber(s.XValue ?? ""), y = GetNumber(s.YValue ?? "");
                float sum = 0;
                for (int i = 0; i < n; i++)
                {
                    float dx = s.Points[i].X - x, dy = s.Points[i].Y - y, d2 = dx * dx + dy * dy;
                    if (d2 < 1e-8f) { Array.Clear(_w); _w[i] = 1; sum = 1; break; }
                    _w[i] = 1f / d2; sum += _w[i];
                }
                for (int i = 0; i < n; i++) _w[i] /= sum;
            }
            var tracks = Skeleton.Tracks;
            int baseTrack = l * TracksPerLayer;
            if (s.Kind == StateKind.BlendDirect)
            {
                for (int i = 0; i < n; i++)
                    if (tracks.GetCurrent(baseTrack + i) is { } e) e.Alpha = Math.Clamp(GetNumber(s.Points[i].Weight ?? ""), 0, 1);
                return;
            }
            float acc = 0;
            for (int i = 0; i < n; i++)
            {
                acc += _w[i];
                if (tracks.GetCurrent(baseTrack + i) is { } e) e.Alpha = i == 0 ? 1 : acc > 1e-6f ? _w[i] / acc : 0;
            }
            if (s.SyncCycles)
            {
                float cycle = 0;
                for (int i = 0; i < n; i++) cycle += _w[i] * s.Points[i].Animation.Duration;
                if (cycle > 1e-6f)
                    for (int i = 0; i < n; i++)
                        if (tracks.GetCurrent(baseTrack + i) is { } e && e.Animation == s.Points[i].Animation)
                            e.TimeScale = s.Speed * s.Points[i].Animation.Duration / cycle;
            }
        }

        void ApplyJoystick(JoystickData j)
        {
            void Show(AnimationData? a, string value)
            {
                if (a == null || a.Duration <= 0) return;
                float f = (Math.Clamp(GetNumber(value), j.Min, j.Max) - j.Min) / MathF.Max(j.Max - j.Min, 1e-6f);
                var s622 = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(a.Timelines);
                for (int i622 = 0; i622 < s622.Length; i622++) { var t = s622[i622]; if (t is not EventTimeline) t.Apply(Skeleton, f * a.Duration, 1f, MixMode.Replace); }
            }
            Show(j.XAnimation, j.XValue);
            Show(j.YAnimation, j.YValue);
        }

        bool ComputeSettled()
        {
            for (int l = 0; l < _layers.Length; l++)
            {
                var ls = _layers[l];
                if (ls.TransitionLeft > 0) return false;
                var s = Data.Layers[l].States[ls.Current];
                switch (s.Kind)
                {
                    case StateKind.Animation:
                        if (s.Animation != null && (s.Loop || ls.StateTime * s.Speed < s.Animation.Duration)) return false;
                        break;
                    case StateKind.Blend1D or StateKind.Blend2D or StateKind.BlendDirect:
                        return false;
                }
            }
            var values = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_valueList);
            for (int i = 0; i < values.Length; i++) if (values[i].Triggered) return false;
            return Data.Joysticks.Count == 0;
        }
    }
}
