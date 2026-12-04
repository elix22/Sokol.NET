using System;
using System.Collections.Generic;
using System.Numerics;
using static Sokol.Effekseer;

namespace Sokol.Effects
{
    public enum EffekseerLoadState { Loading, Ready, Failed }

    /// <summary>
    /// An effect made in the Effekseer editor (.efkefc / .efk). <see cref="Load"/> reads the file and everything it uses
    /// (textures, models, curves; paths as saved by the editor, relative to the effect) in the background, on every platform
    /// the same way (the web has no blocking file reads). The effect is first loaded with loaders that only note what it
    /// asks for; those files are fetched, then the effect is loaded for real. Play it once <see cref="IsReady"/>.
    /// </summary>
    public sealed unsafe class EffekseerEffect : IDisposable
    {
        public string Path { get; }
        public EffekseerLoadState State { get; private set; } = EffekseerLoadState.Loading;
        public bool IsReady => State == EffekseerLoadState.Ready;
        /// <summary>Called once, when the effect is ready or failed.</summary>
        public event Action<EffekseerEffect>? Loaded;
        /// <summary>The files it uses, as the effect names them.</summary>
        public IReadOnlyList<(string Path, EffekseerResourceKind Kind)> Dependencies => _deps;

        internal void* Native;
        readonly float _magnification;
        byte[]? _bytes;
        readonly List<(string Path, EffekseerResourceKind Kind)> _deps = new();
        int _pending;

        static readonly List<EffekseerEffect> s_live = new();
        /// <summary>Every effect loaded or loading (not disposed).</summary>
        public static IReadOnlyList<EffekseerEffect> All => s_live;
        static readonly List<EffekseerEffect> s_toFinish = new();

        EffekseerEffect(string path, float magnification) { Path = EffekseerSystem.Normalize(path); _magnification = magnification; }

        /// <summary>Starts loading <paramref name="path"/> (through SFilesystem: the app's files on every platform).</summary>
        public static EffekseerEffect Load(string path, float magnification = 1f)
        {
            var e = new EffekseerEffect(path, magnification);
            s_live.Add(e);
            if (!EffekseerSystem.EnsureRunning()) { e.Fail("Effekseer is not running"); return e; }
            if (EffekseerSystem.FileReader is { } read)
            {
                var bytes = read(e.Path);
                if (bytes == null) e.Fail("could not read " + e.Path); else e.Discover(bytes);
                return e;
            }
            SFilesystem.LoadFileAsync(e.Path, (p, data, status) =>
            {
                if (status != SFileLoadStatus.Success || data == null) { e.Fail($"could not read {p}"); return; }
                e.Discover(data);
            });
            return e;
        }

        /// <summary>Loads an effect whose bytes the game already has; its resources are read as with <see cref="Load"/>.</summary>
        public static EffekseerEffect FromBytes(string path, byte[] data, float magnification = 1f)
        {
            var e = new EffekseerEffect(path, magnification);
            s_live.Add(e);
            if (!EffekseerSystem.EnsureRunning()) e.Fail("Effekseer is not running");
            else e.Discover(data);
            return e;
        }

        string Dir => Path.LastIndexOf('/') is int i && i >= 0 ? Path.Substring(0, i + 1) : "";

        void Discover(byte[] data)
        {
            _bytes = data;
#if !WEB && !__ANDROID__ && !__IOS__
            // a file given by its full path (an editor's project): its folder serves files a live edit adds
            if (System.IO.Path.IsPathRooted(Path))
            {
                var folder = System.IO.Path.GetDirectoryName(Path);
                if (folder != null && !EffekseerSystem.ResourceFolders.Contains(folder)) EffekseerSystem.ResourceFolders.Add(folder);
            }
#endif
            // a dry load: the loaders note each file and load nothing
            var found = new List<(string, EffekseerResourceKind)>();
            EffekseerSystem.Discovering = found;
            void* probe = LoadNative();
            EffekseerSystem.Discovering = null;
            if (probe == null) { Fail("not an Effekseer effect (or a newer format than this runtime reads)"); return; }
            EffekseerReleaseEffect(probe);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in found) if (seen.Add(d.Item1)) _deps.Add(d);
            _pending = 0;
            foreach (var (dep, kind) in _deps)
            {
                // a sound: the host plays it by its key (the effect's folder and the path it names); nothing to read here
                if (kind == EffekseerResourceKind.Sound) { EffekseerSystem.SoundKeys[dep] = Combine(Dir, dep); continue; }
                if (kind == EffekseerResourceKind.Material || EffekseerSystem.Resources.ContainsKey(dep)) continue;
                string file = Combine(Dir, dep);
                if (EffekseerSystem.FileReader is { } read)
                {
                    if (read(file) is { } got) EffekseerSystem.Resources[dep] = got;
                    else EffekseerSystem.Warn($"Effekseer: {Path} uses {file}, which could not be read");
                    continue;
                }
                _pending++;
                SFilesystem.LoadFileAsync(file, (p, bytes, status) =>
                {
                    if (status == SFileLoadStatus.Success && bytes != null) EffekseerSystem.Resources[dep] = bytes;
                    else EffekseerSystem.Warn($"Effekseer: {Path} uses {file}, which could not be read");
                    if (--_pending == 0) s_toFinish.Add(this);
                });
            }
            if (_pending == 0) s_toFinish.Add(this);
        }

        /// <summary>Its name in Effekseer: the file name without extension, the key the editor's live link sends edits under.</summary>
        public string Name => System.IO.Path.GetFileNameWithoutExtension(Path);

        void* LoadNative()
        {
            fixed (byte* d = _bytes)
            fixed (char* p = Name)
                return EffekseerLoadEffectOnMemory(d, _bytes!.Length, p, _magnification);
        }

        /// <summary>Called by <see cref="EffekseerSystem.Update"/>: loads the effects whose files have all arrived.</summary>
        internal static void UpdatePending()
        {
            if (s_toFinish.Count == 0) return;
            foreach (var e in s_toFinish.ToArray()) e.Finish();
            s_toFinish.Clear();
        }

        void Finish()
        {
            if (State != EffekseerLoadState.Loading) return;
            Native = LoadNative();
            if (Native == null) { Fail("Effekseer could not load it"); return; }
            State = EffekseerLoadState.Ready;
            Loaded?.Invoke(this);
        }

        void Fail(string why)
        {
            State = EffekseerLoadState.Failed;
            EffekseerSystem.Warn($"Effekseer: {Path}: {why}");
            Loaded?.Invoke(this);
        }

        static string Combine(string dir, string rel)
        {
            var parts = new List<string>((dir + rel).Split('/'));
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i] == "." || (parts[i] == "" && i > 0)) { parts.RemoveAt(i); i--; }
                else if (parts[i] == ".." && i > 0 && parts[i - 1] != "..") { parts.RemoveAt(i); parts.RemoveAt(i - 1); i -= 2; }
            }
            return string.Join("/", parts);
        }

        /// <summary>Plays the effect at <paramref name="position"/>; returns its handle (invalid while not ready).</summary>
        public EffekseerHandle Play(Vector3 position) => Play(position, Quaternion.Identity, Vector3.One);

        internal static void AxisAngle(Quaternion rotation, out Vector3 axis, out float radians)
        {
            rotation = Quaternion.Normalize(rotation);
            float w = Math.Clamp(rotation.W, -1f, 1f), s = MathF.Sqrt(1 - w * w);
            axis = s < 1e-5f ? Vector3.UnitY : new Vector3(rotation.X, rotation.Y, rotation.Z) / s;
            radians = s < 1e-5f ? 0 : 2 * MathF.Acos(w);
        }

        public EffekseerHandle Play(Vector3 position, Quaternion rotation, Vector3 scale, float speed = 1f)
        {
            if (Native == null || !EffekseerSystem.IsRunning) return EffekseerHandle.Invalid;
            var p = new EffekseerPlayEffectParameters();
            p.Position[0] = position.X; p.Position[1] = position.Y; p.Position[2] = position.Z;
            // the plugin takes an axis and an angle (radians), not a quaternion
            AxisAngle(rotation, out var axis, out float angle);
            p.Rotation[0] = axis.X; p.Rotation[1] = axis.Y; p.Rotation[2] = axis.Z; p.Rotation[3] = angle;
            p.Scale[0] = scale.X; p.Scale[1] = scale.Y; p.Scale[2] = scale.Z;
            p.Visible = 1; p.Speed = speed;
            return new EffekseerHandle(EffekseerPlayEffect(Native, in p));
        }

        public void Dispose()
        {
            if (Native != null && EffekseerSystem.IsRunning) EffekseerReleaseEffect(Native);
            Native = null;
            s_live.Remove(this);
            if (State == EffekseerLoadState.Loading) State = EffekseerLoadState.Failed;
        }

#if !WEB
        /// <summary>
        /// The file at <paramref name="fullPath"/> changed (an editor saved it): every loaded effect of that file reads it
        /// again. With the live link on it is replaced in place (playing instances change too); else it loads again (new
        /// plays use it). Returns how many effects were reloaded.
        /// </summary>
        public static int Reload(string fullPath)
        {
            string norm = EffekseerSystem.Normalize(System.IO.Path.GetFullPath(fullPath));
            byte[]? data = null;
            int n = 0;
            foreach (var e in s_live.ToArray())
            {
                if (e.State != EffekseerLoadState.Ready || !(norm == e.Path || norm.EndsWith("/" + e.Path, StringComparison.OrdinalIgnoreCase))) continue;
                try { data ??= System.IO.File.ReadAllBytes(fullPath); }
                catch (System.IO.IOException) { return n; }
                e.Replace(data);
                n++;
            }
            return n;
        }

        void Replace(byte[] data)
        {
            if (EffekseerSystem.LiveLinkPort > 0)
            {
                fixed (byte* host = "127.0.0.1\0"u8)
                fixed (char* k = Name)
                fixed (byte* d = data)
                    if (EffekseerSokolLiveLinkSend(host, EffekseerSystem.LiveLinkPort, k, d, data.Length) != 0) { _bytes = data; return; }
            }
            _bytes = data;
            var old = Native;
            Native = LoadNative();
            if (old != null) EffekseerReleaseEffect(old);
            if (Native == null) Fail("the changed file is not an effect this runtime reads");
        }
#endif

        internal static void ReleaseAll()
        {
            foreach (var e in s_live.ToArray()) e.Dispose();
            s_live.Clear(); s_toFinish.Clear();
        }
    }

    /// <summary>A playing effect (Effekseer's handle). Commands take effect when the effects are next drawn.</summary>
    public readonly struct EffekseerHandle
    {
        public readonly int Id;
        public static readonly EffekseerHandle Invalid = new(-1);
        public EffekseerHandle(int id) { Id = id; }

        public bool IsValid => Id >= 0;
        /// <summary>Still playing (not finished, not stopped).</summary>
        public bool Exists => Id >= 0 && EffekseerSystem.IsRunning && EffekseerExists(Id) != 0;

        public void Stop() { if (Exists) EffekseerStopEffect(Id); }
        /// <summary>Stops emitting; what was emitted plays out.</summary>
        public void StopRoot() { if (Exists) EffekseerStopRoot(Id); }
        public void SetLocation(Vector3 p) { if (Exists) EffekseerSetLocation(Id, p.X, p.Y, p.Z); }
        /// <summary>Rotation about <paramref name="axis"/> by <paramref name="radians"/>.</summary>
        public void SetRotation(Vector3 axis, float radians) { if (Exists) EffekseerSetRotation(Id, axis.X, axis.Y, axis.Z, radians); }
        public void SetRotation(Quaternion rotation) { EffekseerEffect.AxisAngle(rotation, out var axis, out float radians); SetRotation(axis, radians); }
        public void SetScale(Vector3 s) { if (Exists) EffekseerSetScale(Id, s.X, s.Y, s.Z); }
        /// <summary>Where homing parts (a laser's end, a missile) go.</summary>
        public void SetTargetLocation(Vector3 p) { if (Exists) EffekseerSetTargetLocation(Id, p.X, p.Y, p.Z); }
        /// <summary>Multiplies every colour (0 to 1).</summary>
        public void SetColor(Vector4 c) { if (Exists) EffekseerSetAllColor(Id, (int)(c.X * 255), (int)(c.Y * 255), (int)(c.Z * 255), (int)(c.W * 255)); }
        public float Speed { get => Exists ? EffekseerGetSpeed(Id) : 0; set { if (Exists) EffekseerSetSpeed(Id, value); } }
        public bool Paused { get => Exists && EffekseerGetPaused(Id) != 0; set { if (Exists) EffekseerSetPaused(Id, value ? 1 : 0); } }
        public bool Shown { get => Exists && EffekseerGetShown(Id) != 0; set { if (Exists) EffekseerSetShown(Id, value ? 1 : 0); } }
        /// <summary>The effect's dynamic inputs 0 to 3 (set in the editor's dynamic parameters).</summary>
        public float GetDynamicInput(int index) => Exists ? EffekseerGetDynamicInput(Id, index) : 0;
        public void SetDynamicInput(int index, float value) { if (Exists) EffekseerSetDynamicInput(Id, index, value); }
        /// <summary>Fires trigger 0 to 3 (the editor's triggers: start, stop or branch parts).</summary>
        public void SendTrigger(int index) { if (Exists) EffekseerSendTrigger(Id, index); }
        /// <summary>Which layer it draws in (<see cref="EffekseerRenderer.CullingMask"/> picks layers).</summary>
        public void SetLayer(int layer) { if (Exists) EffekseerSetLayer(Id, layer); }
        public int Particles => Exists ? EffekseerGetInstanceCount(Id) : 0;
    }
}
