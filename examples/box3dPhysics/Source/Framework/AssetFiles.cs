// SPDX-License-Identifier: MIT
// The samples' data files (data/meshes/*.obj, data/hulls/*.txt, data/trees/*.txt). The native samples read them with
// fopen from the working directory; on Android they sit inside the APK, on the web they are fetched over HTTP, and on
// iOS they are in the app bundle. So every file is preloaded once at start through SFilesystem (which knows each
// platform), and the samples read them synchronously from memory through this class.

namespace Box3DSamples;

public static class AssetFiles
{
    // Every data file a sample reads (Assets/data is copied next to the app on every platform).
    static readonly string[] s_files =
    {
        "data/meshes/building.obj",
        "data/meshes/collision_mesh_01.obj",
        "data/meshes/conveyor.obj",
        "data/meshes/single_triangle.obj",
        "data/meshes/stairs.obj",
        "data/meshes/test_map01.obj",
        "data/meshes/voxel_mesh_01.obj",
        "data/meshes/voxel_mesh_02.obj",
        "data/meshes/voxel_mesh_03.obj",
        "data/meshes/voxel_mesh_04.obj",
        "data/hulls/axe.txt",
        "data/trees/bounds01.txt",
        "data/trees/bounds02.txt",
        "data/trees/bounds03.txt",
    };

    static readonly Dictionary<string, byte[]> s_cache = new();
    static int s_pending = -1;

    /// <summary>True once every data file has loaded (or failed).</summary>
    public static bool Ready => s_pending == 0;

    public static void Preload()
    {
        if (s_pending >= 0) return;
        s_pending = s_files.Length;
        foreach (string file in s_files)
        {
            string path = file;
            SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
            {
                if (status == SFileLoadStatus.Success && bytes != null)
                {
                    s_cache[Normalize(path)] = bytes;
                }
                else
                {
                    SLog.Warning($"data file not loaded: {path} ({status})", "box3d");
                }
                s_pending--;
            });
        }
    }

    static string Normalize(string path) => path.Replace('\\', '/').TrimStart('.', '/');

    public static bool TryReadAllBytes(string path, out byte[] bytes)
    {
        if (s_cache.TryGetValue(Normalize(path), out var cached))
        {
            bytes = cached;
            return true;
        }
#if !WEB && !__ANDROID__
        // desktop/iOS: a file outside the preloaded set (e.g. a user-picked path)
        try
        {
            if (System.IO.File.Exists(path))
            {
                bytes = System.IO.File.ReadAllBytes(path);
                return true;
            }
        }
        catch
        {
        }
#endif
        bytes = Array.Empty<byte>();
        return false;
    }

    public static byte[] ReadAllBytes(string path)
    {
        if (TryReadAllBytes(path, out var bytes)) return bytes;
        throw new System.IO.FileNotFoundException("data file not found", path);
    }

    public static string ReadAllText(string path) => System.Text.Encoding.UTF8.GetString(ReadAllBytes(path));

    public static string[] ReadAllLines(string path) =>
        ReadAllText(path).Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n').Split('\n');
}
