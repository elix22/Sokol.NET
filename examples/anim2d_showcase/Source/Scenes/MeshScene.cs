using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Anim2D;
using Anim2D.Render;
using Sokol;

/// <summary>
/// Scene 3: a snake painted as ONE image, made into a mesh and weighted to a chain of six bones in the GameEditor, so it
/// bends smoothly. "Mesh" shows its triangles.
/// </summary>
sealed class MeshScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _snake;
    bool _wire;
    string _anim = "slither";

    public bool Ready => _snake != null;
    public string Status => _error ?? (Ready
        ? $"One image as a mesh on six bones · {_anim} · mesh {(_wire ? "shown" : "hidden")}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Slither", () => Play("slither", true)),
        ("Coil", () => Play("coil", true)),
        ("Rear up", () => Play("rear", true)),
        ("Mesh", () => _wire = !_wire),
    };

    void Play(string name, bool loop)
    {
        if (_snake == null) return;
        _anim = name;
        _snake.Tracks.Play(0, _data!, name, loop);
    }

    public void Load()
    {
        Fetch("anim2d/noodle.pages.json", b => _pagesJson = b);
        Fetch("anim2d/noodle.png", b => _png = b);
        Fetch("anim2d/noodle.rigb", b => _rig = b);
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) { done(bytes); TryBuild(); }
            else _error = $"Could not load {p} ({status})";
        });

    void TryBuild()
    {
        if (_pagesJson == null || _png == null || _rig == null || _data != null) return;
        try
        {
            var pages = TexturePages.Read(_pagesJson);
            PageTextures.Load(pages.Pages[0], _png);
            _data = RigBinary.Read(_rig, pages);
            _snake = new SkeletonInstance(_data);
            _snake.Tracks.Mixes.DefaultMix = 0.3f;
            Play("slither", true);
        }
        catch (Exception e) { _error = "Could not read the character: " + e.Message; }
    }

    public void Update(float dt) => _snake?.Update(dt);

    static readonly float[] QuadUv = new float[8];
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };
    float[] _world = new float[1024];

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_snake == null) return;
        // Fit the whole length across, and the coil's height (about 600 units) above the ground.
        float scale = MathF.Min(w * 0.7f / 960f, h * 0.7f / 600f);
        _snake.X = x + w * 0.5f; _snake.Y = y + h * 0.3f - 120 * scale;
        _snake.ScaleX = scale; _snake.ScaleY = scale;
        _snake.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> floor = stackalloc float[] { x, y, x + w, y, x + w, y + h * 0.3f, x, y + h * 0.3f };
        renderer.Batch.AddTriangles(null, BlendState.Normal, floor, QuadUv, QuadIx, new Rgba(0.82f, 0.74f, 0.55f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_snake);
        if (_wire) DrawWire(renderer, 1.2f);
        renderer.End();
    }

    /// <summary>The meshes' triangle edges as thin lines, so the bending mesh can be seen.</summary>
    void DrawWire(SkeletonRenderer renderer, float width)
    {
        uint col = new Rgba(1f, 1f, 1f, 0.55f).Pack(), dark = Rgba.Black.Pack();
        Span<float> q = stackalloc float[8];
        foreach (var slot in _snake!.DrawOrder)
        {
            if (slot.Attachment is not MeshAttachment m) continue;
            int n = m.VertexCount * 2;
            if (_world.Length < n) _world = new float[n];
            m.ComputeWorldVertices(slot, CollectionsMarshal.AsSpan(slot.Deform), _world);
            var tris = m.Triangles;
            for (int t = 0; t < tris.Length; t += 3)
                for (int e = 0; e < 3; e++)
                {
                    int a = tris[t + e], b = tris[t + (e + 1) % 3];
                    if (a > b) continue;   // each shared edge once (enough to read the mesh)
                    float ax = _world[a * 2], ay = _world[a * 2 + 1], bx = _world[b * 2], by = _world[b * 2 + 1];
                    float dx = bx - ax, dy = by - ay, l = MathF.Sqrt(dx * dx + dy * dy);
                    if (l < 1e-4f) continue;
                    float nx = -dy / l * width * 0.5f, ny = dx / l * width * 0.5f;
                    q[0] = ax + nx; q[1] = ay + ny; q[2] = bx + nx; q[3] = by + ny; q[4] = bx - nx; q[5] = by - ny; q[6] = ax - nx; q[7] = ay - ny;
                    renderer.Batch.AddTriangles(null, BlendState.Normal, q, QuadUv, QuadIx, col, dark);
                }
        }
    }
}
