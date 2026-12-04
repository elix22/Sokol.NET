using System;
using System.Collections.Generic;

namespace Anim2D
{
    /// <summary>
    /// The script classes a game has (plan M11). A file names a class; the game registers it, with no reflection: one call
    /// each in a plain game (<c>Scripts.Register("Wobble", () =&gt; new Wobble())</c>), the generated registry in a
    /// Framework game. A file naming a class nobody registered still loads: that script does nothing, and a warning is
    /// given once (<see cref="Warned"/>).
    /// </summary>
    public static class Scripts
    {
        static readonly Dictionary<string, Func<Script>> _make = new(StringComparer.Ordinal);
        static readonly Dictionary<string, Action<ScriptTest>> _tests = new(StringComparer.Ordinal);
        static readonly HashSet<string> _warned = new(StringComparer.Ordinal);
        static readonly object _lock = new();

        /// <summary>Changes whenever a class is registered or removed (made scripts are then made again where kept).</summary>
        public static int Version { get; private set; }

        /// <summary>Told each warning once (a missing class); the game passes it to its log.</summary>
        public static event Action<string>? Warned;

        /// <summary>Registers a script class under <paramref name="name"/> (the name files use). Registering again replaces it.</summary>
        public static void Register(string name, Func<Script> make)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("a script needs a name", nameof(name));
            lock (_lock) { _make[name] = make ?? throw new ArgumentNullException(nameof(make)); _warned.Remove(name); Version++; }
        }

        /// <summary>Removes a class (the editor, before it loads the game's code again).</summary>
        public static void Unregister(string name) { lock (_lock) { if (_make.Remove(name)) Version++; _tests.Remove(name); } }

        /// <summary>Removes every class and test.</summary>
        public static void Clear() { lock (_lock) { _make.Clear(); _tests.Clear(); _warned.Clear(); Version++; } }

        public static bool Has(string name) { lock (_lock) return _make.ContainsKey(name); }

        /// <summary>The registered class names, sorted.</summary>
        public static string[] Names
        {
            get
            {
                lock (_lock)
                {
                    var a = new string[_make.Count];
                    _make.Keys.CopyTo(a, 0);
                    Array.Sort(a, StringComparer.Ordinal);
                    return a;
                }
            }
        }

        /// <summary>A new script of the class, or null (and a warning, once) when it is not registered.</summary>
        public static Script? Create(string name)
        {
            Func<Script>? make;
            lock (_lock) _make.TryGetValue(name, out make);
            if (make != null) return make();
            Warn($"Anim2D: the script class '{name}' is not registered; its parts do nothing.");
            return null;
        }

        /// <summary>The kind of a registered class (a script made and dropped), or null.</summary>
        public static ScriptKind? KindOf(string name)
        {
            Func<Script>? make;
            lock (_lock) _make.TryGetValue(name, out make);
            return make?.Invoke().Kind;
        }

        static void Warn(string message)
        {
            lock (_lock) if (!_warned.Add(message)) return;
            Warned?.Invoke(message);
        }

        // ── tests ──

        /// <summary>Registers a test of a script (run in the editor and from the command line: <see cref="RunTests"/>).</summary>
        public static void RegisterTest(string name, Action<ScriptTest> test)
        {
            if (string.IsNullOrEmpty(name)) throw new ArgumentException("a test needs a name", nameof(name));
            lock (_lock) _tests[name] = test ?? throw new ArgumentNullException(nameof(test));
        }

        public static string[] TestNames
        {
            get { lock (_lock) { var a = new string[_tests.Count]; _tests.Keys.CopyTo(a, 0); Array.Sort(a, StringComparer.Ordinal); return a; } }
        }

        /// <summary>Runs every registered test (or those whose name contains <paramref name="filter"/>), in name order.</summary>
        public static List<ScriptTestResult> RunTests(string? filter = null)
        {
            var results = new List<ScriptTestResult>();
            foreach (var name in TestNames)
            {
                if (filter != null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                Action<ScriptTest>? run;
                lock (_lock) _tests.TryGetValue(name, out run);
                if (run == null) continue;
                var t = new ScriptTest(name);
                try { run(t); }
                catch (Exception e) { t.Fail($"threw {e.GetType().Name}: {e.Message}"); }
                results.Add(new ScriptTestResult(name, t.Failure == null, t.Failure ?? $"{t.Checks} check(s)"));
            }
            return results;
        }
    }

    public readonly record struct ScriptTestResult(string Name, bool Passed, string Message);

    /// <summary>What a script test works with: skeletons to run the script in, and checks (the first failure is kept).</summary>
    public sealed class ScriptTest
    {
        public readonly string Name;
        public string? Failure { get; private set; }
        public int Checks { get; private set; }

        internal ScriptTest(string name) { Name = name; }

        public void Fail(string message) { Failure ??= message; }

        public bool Check(bool ok, string what)
        {
            Checks++;
            if (!ok) Fail(what);
            return ok;
        }

        public bool Near(float actual, float expected, float tolerance, string what) =>
            Check(MathF.Abs(actual - expected) <= tolerance, $"{what}: {actual} (expected {expected} ± {tolerance})");

        /// <summary>
        /// A skeleton with one bone and one slot running the script <paramref name="className"/> (as a node script in the
        /// slot "script", or with the kind the class has), its settings as saved; advanced once.
        /// </summary>
        public SkeletonInstance Run(string className, params ScriptSettingValue[] settings)
        {
            var data = new SkeletonData { Name = "test" };
            data.Bones.Add(new BoneData(0, "root", null));
            data.Slots.Add(new SlotData(0, "script", data.Bones[0]));
            var use = new ScriptData("script", className, Scripts.KindOf(className) ?? ScriptKind.Node) { Target = "script" };
            for (int i = 0; i < settings.Length; i++) use.Set(settings[i]);
            data.Scripts.Add(use);
            var s = new SkeletonInstance(data);
            s.Update(0);
            return s;
        }

        /// <summary>A setting value for <see cref="Run"/>.</summary>
        public static ScriptSettingValue Number(string name, float value) => new() { Name = name, Kind = ScriptSettingKind.Number, Number = value };
        public static ScriptSettingValue Toggle(string name, bool on) => new() { Name = name, Kind = ScriptSettingKind.Toggle, Number = on ? 1 : 0 };
        public static ScriptSettingValue Color(string name, Rgba c) => new() { Name = name, Kind = ScriptSettingKind.Color, Color = c };
        public static ScriptSettingValue Text(string name, string text) => new() { Name = name, Kind = ScriptSettingKind.Text, Text = text };
    }
}

namespace Anim2D
{
    /// <summary>
    /// Marks a static method <c>static void Name(ScriptTest t)</c> as a script test: the Framework's generated registry (and
    /// the editor) register it; a plain game calls <see cref="Scripts.RegisterTest"/> itself.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class Anim2DTestAttribute : Attribute { }
}
