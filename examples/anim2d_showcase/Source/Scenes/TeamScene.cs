using System;
using System.Numerics;
using Anim2D;
using Anim2D.Render;
using Sokol;
using static Anim2D.StateMachineInstance;

/// <summary>
/// Scene 8: a team panel made in the GameEditor (art/author_team.py). The game fills the "members" list; the file repeats
/// its member card once per item, each card a nested part with its own state machine and data: the portrait is an image
/// value, the bar a number, the stars a number made text ("stars-3"), the gold ring a boolean. Tapping + / - / the banner
/// reports events; tapping a card bounces it and reports "cards/2/picked", which selects that member.
/// </summary>
sealed class TeamScene : IShowcaseScene
{
    byte[]? _pagesJson, _png, _rig, _cardPages, _cardPng, _cardRig;
    string? _error;
    SkeletonData? _data;
    SkeletonInstance? _team;
    StateMachineInstance? _machine;
    DataInstance? _values;
    DataList? _members;
    int _selected = -1, _added;
    static readonly string[] Faces = { "face-cat", "face-bunny", "face-robot" };
    static readonly string[] Banners = { "red", "blue", "green" };

    public bool Ready => _machine != null;
    public string Status => _error ?? (Ready
        ? $"{_values!.GetNumber("count"):0} members · selected: {(_selected < 0 ? "none" : "member " + (_selected + 1))} · banner {Banners[(int)_values.GetNumber("banner")]}"
        : "Loading…");

    public (string label, Action action)[] Controls => new (string, Action)[]
    {
        ("Add", Add),
        ("Remove", Remove),
        ("Score +", () => Score(0.2f)),
        ("Score −", () => Score(-0.2f)),
    };

    public void Load()
    {
        Fetch("anim2d/team.pages.json", b => _pagesJson = b);
        Fetch("anim2d/team.png", b => _png = b);
        Fetch("anim2d/team.rigb", b => _rig = b);
        Fetch("anim2d/card.pages.json", b => _cardPages = b);
        Fetch("anim2d/card.png", b => _cardPng = b);
        Fetch("anim2d/card.rigb", b => _cardRig = b);
    }

    void Fetch(string path, Action<byte[]> done) =>
        SFilesystem.LoadFileAsync(path, (p, bytes, status) =>
        {
            if (status == SFileLoadStatus.Success && bytes != null) { done(bytes); TryBuild(); }
            else _error = $"Could not load {p} ({status})";
        });

    void TryBuild()
    {
        if (_pagesJson == null || _png == null || _rig == null || _cardPages == null || _cardPng == null || _cardRig == null || _data != null) return;
        try
        {
            var pages = TexturePages.Read(_pagesJson);
            PageTextures.Load(pages.Pages[0], _png);
            _data = RigBinary.Read(_rig, pages);
            var cardPages = TexturePages.Read(_cardPages);
            PageTextures.Load(cardPages.Pages[0], _cardPng);
            _data.Nested["card"] = RigBinary.Read(_cardRig, cardPages);
            _team = new SkeletonInstance(_data);
            _machine = new StateMachineInstance(_team, _data.StateMachines.Find(m => m.Name == "team") ?? throw new InvalidOperationException("no 'team' state machine"));
            _values = new DataInstance(_team, _data.DataModels.Find(m => m.Name == "team") ?? throw new InvalidOperationException("no 'team' data model"), new[] { _machine });
            _machine.Bound = _values;
            _members = _values.GetList("members");
            // The file starts the team with three members; the game gives them faces and scores.
            for (int i = 0; i < _members.Count; i++) Fill(_members[i], i);
            _added = _members.Count;
            Select(0);
        }
        catch (Exception e) { _error = "Could not read the team: " + e.Message; }
    }

    static void Fill(DataInstance m, int i)
    {
        m.SetText("face", Faces[i % Faces.Length]);
        m.SetNumber("score", 0.35f + 0.6f * ((i * 37) % 10) / 10f);
        m.SetNumber("level", 1 + (i * 2) % 3);
    }

    void Add()
    {
        if (_members == null || _members.Count >= 5) return;
        Fill(_members.Add(), _added++);
        Select(_members.Count - 1);
    }

    void Remove()
    {
        if (_members == null || _members.Count == 0) return;
        _members.RemoveAt(_selected >= 0 ? _selected : _members.Count - 1);
        Select(Math.Min(_selected, _members.Count - 1));
    }

    void Score(float by)
    {
        if (_members == null || _selected < 0) return;
        var m = _members[_selected];
        float s = Math.Clamp(m.GetNumber("score") + by, 0, 1);
        m.SetNumber("score", s);
        m.SetNumber("level", s < 0.34f ? 1 : s < 0.67f ? 2 : 3);
    }

    void Select(int index)
    {
        if (_members == null) return;
        _selected = index;
        for (int i = 0; i < _members.Count; i++) _members[i].SetBoolean("selected", i == index);
    }

    public void Update(float dt)
    {
        if (_machine == null) return;
        _machine.Update(dt);
        foreach (var e in _machine.Events)
        {
            if (e == "add") Add();
            else if (e == "remove") Remove();
            else if (e == "banner") _values!.SetNumber("banner", ((int)_values.GetNumber("banner") + 1) % Banners.Length);
            else if (e.StartsWith("cards/", StringComparison.Ordinal) && e.EndsWith("/picked", StringComparison.Ordinal)
                     && int.TryParse(e.AsSpan(6, e.Length - 6 - 7), out int i)) Select(i);
        }
    }

    public void Pointer(float x, float y, bool press) => _machine?.Pointer(0, x, y, press ? PointerPhase.Down : PointerPhase.Move);
    public void PointerUp(float x, float y) => _machine?.Pointer(0, x, y, PointerPhase.Up);

    static readonly float[] QuadUv = new float[8];
    static readonly ushort[] QuadIx = { 0, 1, 2, 2, 3, 0 };

    public void Draw(SkeletonRenderer renderer, in Matrix4x4 viewProj, float x, float y, float w, float h)
    {
        if (_team == null) return;
        // The panel is 640 x 360 units; fitted with a margin.
        float scale = MathF.Min(w * 0.94f / 640f, h * 0.94f / 360f);
        _team.X = x + w * 0.5f; _team.Y = y + h * 0.5f - 180 * scale;
        _team.ScaleX = scale; _team.ScaleY = scale;
        _team.UpdateWorldTransform();
        renderer.Begin(viewProj);
        Span<float> bg = stackalloc float[] { x, y, x + w, y, x + w, y + h, x, y + h };
        renderer.Batch.AddTriangles(null, BlendState.Normal, bg, QuadUv, QuadIx, new Rgba(0.24f, 0.36f, 0.3f).Pack(), Rgba.Black.Pack());
        renderer.Draw(_team);
        renderer.End();
    }
}
