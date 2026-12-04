using System;
using System.Collections.Generic;
using Anim2D;
using Anim2D.Render;
using GameEditor.Framework.Core;
using Sokol;

namespace GameEditor.Framework.Assets
{
    /// <summary>
    /// Reads the 2D skeletons a <see cref="ECS.Components.Skeleton2DRenderer"/> names: the GameEditor's export ("Skeletons/pip.rigb")
    /// with its texture pages ("Skeletons/pip.pages.json") and their images beside it. A skeleton shown inside a slot of
    /// another (a nested skeleton named "hero") is the file "hero.rigb" in the same folder, read the same way. Answers are
    /// kept, so asking every frame costs a lookup. Main thread only.
    /// </summary>
    public static class SkeletonLibrary
    {
        /// <summary>Reads a file's bytes by key; null when there is none. When set, it alone is asked (a test, a tool).</summary>
        public static Func<string, byte[]?>? Reader { get; set; }

        sealed class Entry
        {
            public SkeletonData? Data;
            public TexturePages? Pages;
            public bool Failed;
            public int Waiting;                        // files still on their way (a built game)
            public bool NestedDone;                    // every skeleton shown inside a slot has been read
            public byte[]? Rig, PagesJson;
            public readonly Dictionary<string, byte[]> Images = new(StringComparer.Ordinal);
        }

        static readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

        /// <summary>The skeleton under <paramref name="key"/>. Loading: its files are on their way, ask again.</summary>
        public static SpriteLibrary.Answer Find(string? key, out SkeletonData? data)
        {
            data = null;
            if (string.IsNullOrEmpty(key)) return SpriteLibrary.Answer.Missing;
            if (!_entries.TryGetValue(key, out var e))
            {
                e = new Entry();
                _entries[key] = e;
                if (Reader != null || ConfigManager.HasProject) ReadNow(key, e);
                else Ask(key, e);
            }
            if (e.Failed) return SpriteLibrary.Answer.Missing;
            if (e.Data == null) return SpriteLibrary.Answer.Loading;
            if (!e.NestedDone) e.NestedDone = ResolveNested(key, e.Data);
            data = e.Data;
            return SpriteLibrary.Answer.Ready;
        }

        static string PagesKey(string key) =>
            (key.EndsWith(".rigb", StringComparison.OrdinalIgnoreCase) ? key[..^5] : key) + ".pages.json";

        static string Folder(string key) { int s = key.LastIndexOf('/'); return s < 0 ? "" : key[..(s + 1)]; }

        static byte[]? ReadFile(string key)
        {
            if (Reader != null) return Reader(key);
            string path = System.IO.Path.Combine(ConfigManager.ProjectFolder!, "Assets", key);
            try { return System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : null; }
            catch (System.IO.IOException) { return null; }
        }

        static void ReadNow(string key, Entry e)
        {
            e.Rig = ReadFile(key);
            e.PagesJson = ReadFile(PagesKey(key));
            if (e.Rig == null) { Fail(key, e, "could not be read"); return; }
            if (e.PagesJson != null)
            {
                TexturePages pages;
                try { pages = TexturePages.Read(e.PagesJson); }
                catch (Exception x) { Fail(key, e, x.Message); return; }
                foreach (var page in pages.Pages)
                    if (ReadFile(Folder(key) + page.ImagePath) is { } img) e.Images[page.ImagePath] = img;
            }
            Build(key, e);
        }

        // A built game: the files arrive one by one.
        static void Ask(string key, Entry e)
        {
            e.Waiting = 2;
            Load(key, b => e.Rig = b, e, key);
            Load(PagesKey(key), b =>
            {
                e.PagesJson = b;
                if (b == null) return;
                try
                {
                    foreach (var page in TexturePages.Read(b).Pages)
                    {
                        e.Waiting++;
                        string name = page.ImagePath;
                        Load(Folder(key) + name, img => { if (img != null) e.Images[name] = img; }, e, key);
                    }
                }
                catch (Exception x) { Fail(key, e, x.Message); }
            }, e, key);
        }

        static void Load(string file, Action<byte[]?> arrived, Entry e, string key) =>
            SFilesystem.LoadFileAsync(file, (path, buffer, status) =>
            {
                arrived(status == SFileLoadStatus.Success ? buffer : null);
                if (--e.Waiting == 0 && !e.Failed)
                {
                    if (e.Rig == null) Fail(key, e, "could not be read");
                    else Build(key, e);
                }
            });

        static void Build(string key, Entry e)
        {
            try
            {
                TexturePages? pages = e.PagesJson != null ? TexturePages.Read(e.PagesJson) : null;
                if (pages != null)
                    foreach (var page in pages.Pages)
                    {
                        if (e.Images.TryGetValue(page.ImagePath, out var img)) PageTextures.Load(page, img);
                        else Logger.Warning($"[Skeleton2DRenderer] '{key}': image '{page.ImagePath}' could not be read.");
                    }
                e.Pages = pages;
                e.Data = RigBinary.Read(e.Rig!, pages);
            }
            catch (Exception x) { Fail(key, e, x.Message); }
            e.Rig = null; e.PagesJson = null; e.Images.Clear();
        }

        static void Fail(string key, Entry e, string why)
        {
            e.Failed = true;
            Logger.Warning($"[Skeleton2DRenderer] '{key}': {why}.");
        }

        // Skeletons shown inside slots: "name" is name.rigb beside the one that shows it. Asked until read (or missing);
        // true when nothing is left to ask for.
        static bool ResolveNested(string key, SkeletonData data)
        {
            bool done = true;
            foreach (var skin in data.Skins)
                foreach (var (_, _, att) in skin.Entries())
                {
                    if (att is not NestedSkeletonAttachment na || data.Nested.ContainsKey(na.Skeleton)) continue;
                    string other = Folder(key) + na.Skeleton + ".rigb";
                    if (other == key) continue;
                    var answer = Find(other, out var nd);
                    if (answer == SpriteLibrary.Answer.Ready) data.Nested[na.Skeleton] = nd!;
                    else if (answer == SpriteLibrary.Answer.Loading) done = false;
                }
            return done;
        }

        /// <summary>Forgets the skeleton under <paramref name="key"/> and frees its textures: it is read again when next asked.</summary>
        public static void Forget(string key)
        {
            if (!_entries.Remove(key, out var e)) return;
            if (e.Pages != null) foreach (var p in e.Pages.Pages) PageTextures.Unload(p);
            // Skeletons that showed it inside a slot read it again too.
            foreach (var other in _entries.Values)
                if (other.Data != null && e.Data != null)
                    foreach (var kv in new List<KeyValuePair<string, SkeletonData>>(other.Data.Nested))
                        if (kv.Value == e.Data) other.Data.Nested.Remove(kv.Key);
        }

        /// <summary>Forgets every skeleton and frees its textures: when another project is opened.</summary>
        public static void Clear()
        {
            foreach (var key in new List<string>(_entries.Keys)) Forget(key);
        }
    }
}
