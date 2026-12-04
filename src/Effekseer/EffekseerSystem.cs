using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static Sokol.Effekseer;
using static Sokol.SG;

namespace Sokol.Effects
{
    /// <summary>Settings of <see cref="EffekseerSystem.Init"/>.</summary>
    public struct EffekseerSettings
    {
        /// <summary>Particles alive at once, all effects together.</summary>
        public int MaxInstances;
        /// <summary>Quads drawn in one frame, all effects together.</summary>
        public int MaxSquares;
        /// <summary>Effekseer's own worker threads (2 or more starts them; never on the web).</summary>
        public int Threads;

        public static EffekseerSettings Default => new() { MaxInstances = 8000, MaxSquares = 8000, Threads = 0 };
    }

    /// <summary>
    /// Effekseer in Sokol.NET (plan M12): the effects runtime (the native library <c>effekseer</c>, ext/effekseer: a fork of
    /// the Effekseer plugin, CPU renderer) and the resources it asks for. Effects play in the coordinate system of the game
    /// (right-handed, Y up); <see cref="EffekseerRenderer"/> draws them with sokol_gfx.
    /// <code>
    /// EffekseerSystem.Init(EffekseerSettings.Default);           // after sg_setup
    /// var fx = EffekseerEffect.Load("effects/Laser01.efkefc");     // the files load in the background
    /// ... each frame: EffekseerSystem.Update(dt); if (fx.IsReady) handle = fx.Play(pos); renderer.Draw(view, proj);
    /// EffekseerSystem.Shutdown();                                  // before sg_shutdown
    /// </code>
    /// Resource files (textures, models, curves) are found next to the effect file, as the Effekseer editor saved them.
    /// </summary>
    public static unsafe partial class EffekseerSystem
    {
        public static bool IsRunning { get; private set; }
        internal static int MaxSquares;

        /// <summary>The light lit materials use (Effekseer's own light: direction, colour, ambient).</summary>
        public static Vector3 LightDirection { get; private set; } = Vector3.Normalize(new Vector3(1, 1, -1));
        public static Vector4 LightColor { get; private set; } = Vector4.One;
        public static Vector4 LightAmbient { get; private set; } = new(40 / 255f, 40 / 255f, 40 / 255f, 1);

        /// <summary>The settings <see cref="EnsureRunning"/> starts with (set before the first effect to change them).</summary>
        public static EffekseerSettings FirstUseSettings = EffekseerSettings.Default;
        /// <summary>False once starting failed (no native library for this platform): effects are then left out.</summary>
        public static bool Available { get; private set; } = true;

        /// <summary>
        /// Starts Effekseer when it is not running yet (after sg_setup), with <see cref="FirstUseSettings"/>: an app that uses
        /// effects only sometimes loads the native library only then. Returns false when it cannot run here.
        /// </summary>
        public static bool EnsureRunning()
        {
            if (IsRunning) return true;
            if (!Available) return false;
            try { Init(FirstUseSettings); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
            {
                Available = false;
                Sokol.SLog.Warning("Effekseer: the native library 'effekseer' is not with the app (" + e.GetType().Name + "): effects are not shown");
            }
            return IsRunning;
        }

        public static void Init(EffekseerSettings settings)
        {
            if (IsRunning) return;
            MaxSquares = Math.Max(256, settings.MaxSquares);
            int threads = settings.Threads;
#if WEB
            threads = 0;
#endif
            EffekseerInit(Math.Max(64, settings.MaxInstances), MaxSquares, 0, 0, 1, threads, (int)EffekseerRendererType.EffekseerRendererType_CPU);
            EffekseerSetTextureLoaderEvent((IntPtr)(delegate* unmanaged[Cdecl]<char*, int*, int*, int*, int*, void*>)&LoadTexture,
                                           (IntPtr)(delegate* unmanaged[Cdecl]<int, void*, void>)&UnloadTexture,
                                           (IntPtr)(delegate* unmanaged[Cdecl]<char*, int>)&IdFromPath);
            EffekseerSetModelLoaderEvent((IntPtr)(delegate* unmanaged[Cdecl]<char*, void*, int, int*, void*>)&LoadModel,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<int, void*, void>)&UnloadModel,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<char*, int>)&IdFromPath);
            EffekseerSetCurveLoaderEvent((IntPtr)(delegate* unmanaged[Cdecl]<char*, void*, int, int*, void*>)&LoadCurve,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<int, void*, void>)&UnloadCurve,
                                         (IntPtr)(delegate* unmanaged[Cdecl]<char*, int>)&IdFromPath);
            EffekseerSetMaterialLoaderEvent((IntPtr)(delegate* unmanaged[Cdecl]<char*, void*, int, int*, void*, int, int*, void*>)&LoadMaterial,
                                            (IntPtr)(delegate* unmanaged[Cdecl]<int, void*, void>)&UnloadMaterial,
                                            (IntPtr)(delegate* unmanaged[Cdecl]<char*, int>)&IdFromPath);
            EffekseerSetProceduralModelGeneratorEvent((IntPtr)(delegate* unmanaged[Cdecl]<EffekseerModelVertex*, int, EffekseerModelFace*, int, void*>)&GenerateModel,
                                                      (IntPtr)(delegate* unmanaged[Cdecl]<void*, void>)&UngenerateModel);
            RegisterSound();
            IsRunning = true;
            SetLight(LightDirection, LightColor, LightAmbient);
        }

        public static void Shutdown()
        {
            if (!IsRunning) return;
            StopLiveLink();
            EffekseerEffect.ReleaseAll();
            EffekseerStopAllEffects();
            EffekseerTerm();
            IsRunning = false;
            EffekseerRenderer.DisposeAll();
            foreach (var t in s_textures) t?.Dispose();
            s_textures.Clear(); s_freeTextures.Clear();
            foreach (var m in s_models) m?.Dispose();
            s_models.Clear(); s_freeModels.Clear();
            s_ids.Clear();
            Resources.Clear();
        }

        // ---- the live link with the Effekseer editor (not on the web) -----------------------------------------------------

        /// <summary>The port the live link listens on, or 0 when it is off.</summary>
        public static int LiveLinkPort { get; private set; }
        public const int DefaultLiveLinkPort = 60000;

        /// <summary>
        /// Starts the live link: the Effekseer editor's Network panel (or the editor started with <c>--connect host:port</c>)
        /// sends the effect it edits on every change, and an effect loaded under the same name (its file name without
        /// extension) is replaced in place. Effects loaded before the link started are not linked: start it first.
        /// Only with the EDITOR library (ext/effekseer libs/&lt;desktop&gt;/&lt;arch&gt;/editor, the GameEditor's): the library
        /// games ship has no network code, and this returns false there.
        /// </summary>
        public static bool StartLiveLink(int port = DefaultLiveLinkPort)
        {
#if WEB
            return false;
#else
            if (!EnsureRunning()) return false;
            if (LiveLinkPort == port) return true;
            StopLiveLink();
            if (StartNetwork(port) == 0) return false;   // the port is taken, or the game library (no network code)
            LiveLinkPort = port;
            return true;
#endif
        }

        public static void StopLiveLink()
        {
            if (LiveLinkPort == 0) return;
            StopNetwork();
            LiveLinkPort = 0;
        }

        /// <summary>
        /// Folders the loaders read a file from when no effect fetched it (desktop): a live edit can use a texture the effect
        /// did not use before. <see cref="EffekseerEffect"/> adds the folder of each effect loaded from a full path.
        /// </summary>
        public static readonly List<string> ResourceFolders = new();

        /// <summary>Steps every playing effect by <paramref name="seconds"/> (Effekseer counts 60 frames a second).</summary>
        public static void Update(float seconds)
        {
            if (!IsRunning) return;
            if (LiveLinkPort != 0) UpdateNetwork();
            float frames = Math.Clamp(seconds, 0, 0.25f) * 60f;
            EffekseerUpdate(frames);
            EffekseerUpdateTime(frames);
            EffekseerEffect.UpdatePending();
            FlushSounds();
        }

        /// <summary>The light of lit materials: the direction it shines from (towards the light), its colour and the ambient.</summary>
        public static void SetLight(Vector3 direction, Vector4 color, Vector4 ambient)
        {
            if (direction.LengthSquared() > 0) direction = Vector3.Normalize(direction);
            LightDirection = direction; LightColor = color; LightAmbient = ambient;
            if (!IsRunning) return;
            EffekseerSetLightDirection(direction.X, direction.Y, direction.Z);
            EffekseerSetLightColor((int)(color.X * 255), (int)(color.Y * 255), (int)(color.Z * 255));
            EffekseerSetLightAmbientColor((int)(ambient.X * 255), (int)(ambient.Y * 255), (int)(ambient.Z * 255));
        }

        public static void StopAll() { if (IsRunning) EffekseerStopAllEffects(); }
        public static void SetPausedAll(bool paused) { if (IsRunning) EffekseerSetPausedToAllEffects(paused ? 1 : 0); }
        /// <summary>Particles still free (of <see cref="EffekseerSettings.MaxInstances"/>).</summary>
        public static int FreeInstances => IsRunning ? EffekseerGetRestInstancesCount() : 0;

        // ---- resources ------------------------------------------------------------------------------------------------

        /// <summary>
        /// Reads a file at once (an editor: the open project's Assets): when set, effects and their files are read through it
        /// instead of fetched (SFilesystem). Null when there is no such file.
        /// </summary>
        public static Func<string, byte[]?>? FileReader;

        /// <summary>
        /// The bytes the loaders hand Effekseer, by the path the effect names them with (as written in the effect, relative to
        /// it). <see cref="EffekseerEffect"/> fills it before it loads an effect; a game may add its own.
        /// </summary>
        internal static readonly Dictionary<string, byte[]> Resources = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Set while an effect is loaded the first time: the loaders record what it asks for and load nothing.</summary>
        internal static List<(string Path, EffekseerResourceKind Kind)>? Discovering;

        static readonly Dictionary<string, int> s_ids = new(StringComparer.OrdinalIgnoreCase);

        internal static string Normalize(string path) => path.Replace('\\', '/');

        // the plugin caches what it loaded by this id: one id per path
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static int IdFromPath(char* path)
        {
            string p = Normalize(new string(path));
            if (!s_ids.TryGetValue(p, out int id)) s_ids[p] = id = s_ids.Count + 1;
            return id;
        }

        static byte[]? Bytes(char* path, EffekseerResourceKind kind)
        {
            string p = Normalize(new string(path));
            if (Discovering != null) { Discovering.Add((p, kind)); return null; }
            if (Resources.TryGetValue(p, out var data)) return data;
#if !WEB && !__ANDROID__ && !__IOS__
            foreach (var folder in ResourceFolders)
            {
                var file = System.IO.Path.Combine(folder, p);
                if (!System.IO.File.Exists(file)) continue;
                try { data = System.IO.File.ReadAllBytes(file); Resources[p] = data; return data; }
                catch (System.IO.IOException) { }
            }
#endif
            Warn($"Effekseer: {kind.ToString().ToLowerInvariant()} '{p}' is not loaded");
            return null;
        }

        static readonly HashSet<string> s_warned = new();
        internal static void Warn(string message)
        {
            if (s_warned.Add(message)) Sokol.SLog.Warning(message);
        }

        // ---- textures: handle = index + 1 -------------------------------------------------------------------------------

        internal sealed class Texture : IDisposable
        {
            public sg_image Image;
            public sg_view View;
            public int Width, Height;
            public void Dispose()
            {
                if (View.id != 0) sg_destroy_view(View);
                if (Image.id != 0) sg_destroy_image(Image);
                View = default; Image = default;
            }
        }

        static readonly List<Texture?> s_textures = new();
        static readonly Stack<int> s_freeTextures = new();

        internal static Texture? TextureOf(IntPtr handle)
        {
            long i = (long)handle - 1;
            return i >= 0 && i < s_textures.Count ? s_textures[(int)i] : null;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void* LoadTexture(char* path, int* width, int* height, int* format, int* mips)
        {
            var data = Bytes(path, EffekseerResourceKind.Texture);
            if (data == null || data.Length == 0) return null;
            int w = 0, h = 0, ch = 0;
            byte* px = StbImage.stbi_load_csharp(in data[0], data.Length, ref w, ref h, ref ch, 4);
            if (px == null) { Warn($"Effekseer: texture '{new string(path)}' could not be decoded (PNG, JPEG, TGA, BMP)"); return null; }
            var t = new Texture { Width = w, Height = h };
            var desc = new sg_image_desc { width = w, height = h, pixel_format = sg_pixel_format.SG_PIXELFORMAT_RGBA8, label = "efk-texture" };
            desc.data.mip_levels[0] = new sg_range { ptr = px, size = (nuint)(w * h * 4) };
            t.Image = sg_make_image(desc);
            StbImage.stbi_image_free_csharp(px);
            t.View = sg_make_view(new sg_view_desc { texture = { image = t.Image }, label = "efk-texture-view" });
            *width = w; *height = h; *format = 0; *mips = 1;
            int index;
            if (s_freeTextures.Count > 0) { index = s_freeTextures.Pop(); s_textures[index] = t; }
            else { index = s_textures.Count; s_textures.Add(t); }
            return (void*)(nint)(index + 1);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void UnloadTexture(int id, void* handle)
        {
            long i = (long)(nint)handle - 1;
            if (i < 0 || i >= s_textures.Count || s_textures[(int)i] == null) return;
            s_textures[(int)i]!.Dispose();
            s_textures[(int)i] = null;
            s_freeTextures.Push((int)i);
        }

        // ---- models: the bytes go to Effekseer (it reads the frames itself), the mesh to sokol_gfx -------------------------

        static readonly List<EffekseerModel?> s_models = new();
        static readonly Stack<int> s_freeModels = new();

        internal static EffekseerModel? ModelOf(IntPtr handle)
        {
            long i = (long)handle - 1;
            return i >= 0 && i < s_models.Count ? s_models[(int)i] : null;
        }

        static void* AddModel(EffekseerModel m)
        {
            int index;
            if (s_freeModels.Count > 0) { index = s_freeModels.Pop(); s_models[index] = m; }
            else { index = s_models.Count; s_models.Add(m); }
            return (void*)(nint)(index + 1);
        }

        static void RemoveModel(void* handle)
        {
            long i = (long)(nint)handle - 1;
            if (i < 0 || i >= s_models.Count || s_models[(int)i] == null) return;
            s_models[(int)i]!.Dispose();
            s_models[(int)i] = null;
            s_freeModels.Push((int)i);
        }

        // Effekseer gives a buffer: if the file fits, copy it and return the handle; else say how big it is and return null
        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void* LoadModel(char* path, void* buffer, int size, int* required)
        {
            *required = 0;
            var data = Bytes(path, EffekseerResourceKind.Model);
            if (data == null) return null;
            *required = data.Length;
            if (data.Length > size) return null;
            var model = EffekseerModel.FromFile(data);
            if (model == null) { Warn($"Effekseer: model '{new string(path)}' could not be read"); *required = 0; return null; }
            fixed (byte* d = data) Buffer.MemoryCopy(d, buffer, size, data.Length);
            return AddModel(model);
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void UnloadModel(int id, void* handle) => RemoveModel(handle);

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void* GenerateModel(EffekseerModelVertex* vertices, int vertexCount, EffekseerModelFace* faces, int faceCount)
            => AddModel(EffekseerModel.FromMesh(vertices, vertexCount, faces, faceCount));

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void UngenerateModel(void* handle) => RemoveModel(handle);

        // ---- curves: bytes only (Effekseer reads them) -------------------------------------------------------------------

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void* LoadCurve(char* path, void* buffer, int size, int* required)
        {
            *required = 0;
            var data = Bytes(path, EffekseerResourceKind.Curve);
            if (data == null) return null;
            *required = data.Length;
            if (data.Length > size) return null;
            fixed (byte* d = data) Buffer.MemoryCopy(d, buffer, size, data.Length);
            return (void*)1;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void UnloadCurve(int id, void* handle) { }

        // ---- materials (.efkmat node materials): recorded, not drawn yet -------------------------------------------------

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void* LoadMaterial(char* path, void* buffer, int size, int* required, void* cached, int cachedSize, int* requiredCached)
        {
            *required = 0; *requiredCached = 0;
            if (Discovering != null) { Discovering.Add((Normalize(new string(path)), EffekseerResourceKind.Material)); return null; }
            Warn($"Effekseer: node material '{new string(path)}' is not supported yet; its parts are not drawn");
            return null;
        }

        [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
        static void UnloadMaterial(int id, void* handle) { }
    }

    public enum EffekseerResourceKind { Texture, Model, Curve, Material, Sound }
}
