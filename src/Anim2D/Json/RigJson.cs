using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Anim2D
{
    /// <summary>
    /// Reads and writes the readable project file (<c>.rig.json</c>). Every property is optional and has a default;
    /// the file names the oldest reader that understands it. No reflection: safe under ahead-of-time compilation.
    /// </summary>
    public static partial class RigJson
    {
        public const int FormatVersion = 1;
        public const string FormatName = "anim2d-rig";

        // ── Reading ──────────────────────────────────────────────────────────────────────────────────────

        /// <summary>Reads a project file. Image attachments are matched to <paramref name="pages"/> by path when given.</summary>
        public static SkeletonData Read(ReadOnlySpan<byte> utf8Json, TexturePages? pages = null, ReadOptions? options = null)
        {
            var reader = new Utf8JsonReader(utf8Json, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            if (root.TryGetProperty("format", out var fmt) && fmt.GetString() != FormatName)
                throw new InvalidDataException($"not a skeleton project file (format '{fmt.GetString()}')");
            int version = Int(root, "version", 1);
            int minReader = Int(root, "minReader", version);
            if (minReader > FormatVersion)
                throw new InvalidDataException($"this skeleton file needs reader version {minReader}; this runtime reads version {FormatVersion}");

            var data = new SkeletonData();
            if (root.TryGetProperty("skeleton", out var sk))
            {
                data.Name = Str(sk, "name") ?? "";
                data.Fps = Float(sk, "fps", 30f);
                data.ReferenceScale = Float(sk, "referenceScale", 100f);
                if (sk.TryGetProperty("guides", out var guides))
                {
                    if (guides.TryGetProperty("x", out var gx)) foreach (var g in gx.EnumerateArray()) data.GuidesX.Add(g.GetSingle());
                    if (guides.TryGetProperty("y", out var gy)) foreach (var g in gy.EnumerateArray()) data.GuidesY.Add(g.GetSingle());
                }
            }

            ReadFonts(root, data);

            if (root.TryGetProperty("bones", out var bones))
            {
                foreach (var be in bones.EnumerateArray())
                {
                    string name = Str(be, "name") ?? throw new InvalidDataException("a bone has no name");
                    BoneData? parent = null;
                    var pname = Str(be, "parent");
                    if (pname != null)
                        parent = data.FindBone(pname) ?? throw new InvalidDataException($"bone '{name}': parent '{pname}' must be listed before it");
                    var b = new BoneData(data.Bones.Count, name, parent)
                    {
                        Length = Float(be, "length", 0), X = Float(be, "x", 0), Y = Float(be, "y", 0),
                        Rotation = Float(be, "rotation", 0), ScaleX = Float(be, "scaleX", 1), ScaleY = Float(be, "scaleY", 1),
                        ShearX = Float(be, "shearX", 0), ShearY = Float(be, "shearY", 0),
                    };
                    if (be.TryGetProperty("inherit", out var inh))
                    {
                        b.InheritTranslation = Bool(inh, "translation", true); b.InheritRotation = Bool(inh, "rotation", true);
                        b.InheritScale = Bool(inh, "scale", true); b.InheritReflection = Bool(inh, "reflection", true);
                    }
                    b.SkinRequired = Bool(be, "skin", false);
                    data.Bones.Add(b);
                }
            }

            ReadLayouts(root, data);
            ReadScripts(root, data);

            if (root.TryGetProperty("slots", out var slots))
            {
                foreach (var se in slots.EnumerateArray())
                {
                    string name = Str(se, "name") ?? throw new InvalidDataException("a slot has no name");
                    string bname = Str(se, "bone") ?? throw new InvalidDataException($"slot '{name}' has no bone");
                    var bone = data.FindBone(bname) ?? throw new InvalidDataException($"slot '{name}': no bone '{bname}'");
                    var s = new SlotData(data.Slots.Count, name, bone)
                    {
                        Color = Color(se, "color", Rgba.White),
                        AttachmentName = Str(se, "attachment"),
                        Blend = ParseBlend(Str(se, "blend")),
                        Glow = MathF.Max(0, Float(se, "glow", 0)), GlowRadius = MathF.Max(0, Float(se, "glowRadius", 16)),
                    };
                    var dark = Str(se, "dark");
                    if (dark != null) s.DarkColor = Rgba.FromHex(dark);
                    s.Lit = Bool(se, "lit", false);
                    data.Slots.Add(s);
                }
            }

            // 2D lights (plan M12)
            data.Ambient = Color(root, "ambient", data.Ambient);
            if (root.TryGetProperty("lights", out var lightsEl) && lightsEl.ValueKind == JsonValueKind.Array)
                foreach (var le in lightsEl.EnumerateArray())
                {
                    string lname = Str(le, "name") ?? throw new InvalidDataException("a light has no name");
                    string lbone = Str(le, "bone") ?? "root";
                    var lb = data.FindBone(lbone) ?? throw new InvalidDataException($"light '{lname}': no bone '{lbone}'");
                    data.Lights.Add(new LightData(lname, lb)
                    {
                        Kind = Str(le, "kind") == "spot" ? LightKind.Spot : LightKind.Point,
                        X = Float(le, "x", 0), Y = Float(le, "y", 0), Rotation = Float(le, "rotation", 0),
                        Color = Color(le, "color", Rgba.White), Intensity = Float(le, "intensity", 1), Radius = Float(le, "radius", 300),
                        Falloff = Float(le, "falloff", 1.5f), Cone = Float(le, "cone", 35), Softness = Float(le, "softness", 0.4f),
                        Height = Float(le, "height", 80),
                    });
                }

            var links = new List<(MeshAttachment mesh, string skin, string slot, string parent)>();
            var skinConstraints = new List<(SkinData skin, string name)>();
            if (root.TryGetProperty("skins", out var skins))
            {
                foreach (var ke in skins.EnumerateArray())
                {
                    var skin = new SkinData(Str(ke, "name") ?? "default");
                    if (ke.TryGetProperty("attachments", out var byslot))
                    {
                        foreach (var sp in byslot.EnumerateObject())
                        {
                            var slot = data.FindSlot(sp.Name) ?? throw new InvalidDataException($"skin '{skin.Name}': no slot '{sp.Name}'");
                            foreach (var ap in sp.Value.EnumerateObject())
                            {
                                var att = ReadAttachment(ap.Name, ap.Value, pages, data);
                                if (att is MeshAttachment lm && Str(ap.Value, "type") == "linkedmesh")
                                    links.Add((lm, Str(ap.Value, "skin") ?? "default", Str(ap.Value, "parentSlot") ?? sp.Name,
                                               Str(ap.Value, "parent") ?? throw new InvalidDataException($"linked mesh '{ap.Name}' has no parent")));
                                skin.Set(slot.Index, ap.Name, att);
                            }
                        }
                    }
                    if (ke.TryGetProperty("bones", out var sb))
                        foreach (var n in sb.EnumerateArray()) skin.Bones.Add(NeedBone(data, n.GetString(), "skin " + skin.Name));
                    if (ke.TryGetProperty("constraints", out var sc))
                        foreach (var n in sc.EnumerateArray()) skinConstraints.Add((skin, n.GetString() ?? ""));
                    data.Skins.Add(skin);
                    if (skin.Name == "default") data.DefaultSkin = skin;
                }
            }
            foreach (var (mesh, skinName, slotName, parentName) in links)
            {
                var skin = data.FindSkin(skinName) ?? throw new InvalidDataException($"linked mesh '{mesh.Name}': no skin '{skinName}'");
                var slot = data.FindSlot(slotName) ?? throw new InvalidDataException($"linked mesh '{mesh.Name}': no slot '{slotName}'");
                if (skin.Get(slot.Index, parentName) is not MeshAttachment parent || parent.ParentMesh != null)
                    throw new InvalidDataException($"linked mesh '{mesh.Name}': '{parentName}' is not a mesh");
                mesh.LinkTo(parent);
                mesh.UpdateUvs();
            }

            if (root.TryGetProperty("drawRules", out var rules))
                foreach (var re in rules.EnumerateArray())
                    data.DrawRules.Add(new DrawRule
                    {
                        Slot = data.FindSlot(Str(re, "slot") ?? "") ?? throw new InvalidDataException("a draw rule names no slot"),
                        Target = data.FindSlot(Str(re, "target") ?? "") ?? throw new InvalidDataException("a draw rule names no target slot"),
                        Above = Bool(re, "above", true), Active = Bool(re, "active", true),
                    });
            if (root.TryGetProperty("solos", out var solos))
                foreach (var se in solos.EnumerateArray())
                {
                    var solo = new SoloData(Str(se, "name") ?? "solo") { Active = Int(se, "active", 0) };
                    if (se.TryGetProperty("slots", out var ss))
                        foreach (var n in ss.EnumerateArray()) solo.Slots.Add(data.FindSlot(n.GetString() ?? "") ?? throw new InvalidDataException($"solo '{solo.Name}': no slot '{n.GetString()}'"));
                    data.Solos.Add(solo);
                }

            if (root.TryGetProperty("events", out var events))
            {
                foreach (var ee in events.EnumerateArray())
                {
                    data.Events.Add(new EventData(Str(ee, "name") ?? throw new InvalidDataException("an event has no name"))
                    {
                        Int = Int(ee, "int", 0), Float = Float(ee, "float", 0), String = Str(ee, "string"),
                        AudioPath = Str(ee, "audio"), Volume = Float(ee, "volume", 1), Balance = Float(ee, "balance", 0),
                    });
                }
            }

            if (root.TryGetProperty("constraints", out var cons))
                foreach (var ce in cons.EnumerateArray()) data.Constraints.Add(ReadConstraint(ce, data));
            foreach (var (skin, cname) in skinConstraints)
                skin.Constraints.Add(data.Constraints.Find(c => c.Name == cname) ?? throw new InvalidDataException($"skin '{skin.Name}': no constraint '{cname}'"));

            if (root.TryGetProperty("animations", out var anims))
                foreach (var ae in anims.EnumerateArray()) data.Animations.Add(ReadAnimation(ae, data));

            foreach (var c in data.Constraints)
                if (c is SliderConstraintData sl)
                    sl.Animation = data.FindAnimation(sl.PendingName ?? "") ?? throw new InvalidDataException($"slider '{sl.Name}': no animation '{sl.PendingName}'");
            if (root.TryGetProperty("stateMachines", out var machines))
                foreach (var me in machines.EnumerateArray()) data.StateMachines.Add(ReadStateMachine(me, data));
            if (root.TryGetProperty("dataModels", out var models))
                foreach (var de in models.EnumerateArray()) data.DataModels.Add(ReadDataModel(de));
            ResolveScriptCurves(data);
            options?.Apply(data);

            return data;
        }

        static BoneData NeedBone(SkeletonData d, string? name, string what) =>
            (name != null ? d.FindBone(name) : null) ?? throw new InvalidDataException($"{what}: no bone '{name}'");

        static ConstraintData ReadConstraint(JsonElement e, SkeletonData d)
        {
            string name = Str(e, "name") ?? throw new InvalidDataException("a constraint has no name");
            string type = Str(e, "type") ?? "ik";
            ConstraintData c;
            switch (type)
            {
                case "ik":
                {
                    var ik = new IkConstraintData(name)
                    {
                        Target = NeedBone(d, Str(e, "target"), name), Mix = Float(e, "mix", 1), BendPositive = Bool(e, "bendPositive", true),
                        Softness = Float(e, "softness", 0), Stretch = Bool(e, "stretch", false), Compress = Bool(e, "compress", false),
                        KeepVolume = Bool(e, "keepVolume", false), Iterations = Int(e, "iterations", 10), Tolerance = Float(e, "tolerance", 0.01f),
                    };
                    if (e.TryGetProperty("bones", out var bs)) foreach (var b in bs.EnumerateArray()) ik.Bones.Add(NeedBone(d, b.GetString(), name));
                    if (ik.Bones.Count == 0) throw new InvalidDataException($"IK '{name}' has no bones");
                    c = ik;
                    break;
                }
                case "transform":
                {
                    var tc = new TransformConstraintData(name)
                    {
                        Source = NeedBone(d, Str(e, "source"), name), LocalSource = Bool(e, "localSource", false),
                        LocalTarget = Bool(e, "localTarget", false), Additive = Bool(e, "additive", false),
                    };
                    if (e.TryGetProperty("bones", out var bs)) foreach (var b in bs.EnumerateArray()) tc.Bones.Add(NeedBone(d, b.GetString(), name));
                    if (e.TryGetProperty("mix", out var mx))
                    {
                        tc.MixRotate = Float(mx, "rotate", 1); tc.MixX = Float(mx, "x", 1); tc.MixY = Float(mx, "y", 1);
                        tc.MixScaleX = Float(mx, "scaleX", 1); tc.MixScaleY = Float(mx, "scaleY", 1); tc.MixShearY = Float(mx, "shearY", 1);
                    }
                    if (e.TryGetProperty("maps", out var maps))
                        foreach (var m in maps.EnumerateArray())
                            tc.Maps.Add(new PropertyMap
                            {
                                From = ParseProp(Str(m, "from")), To = ParseProp(Str(m, "to") ?? Str(m, "from")),
                                Offset = Float(m, "offset", 0), Scale = Float(m, "scale", 1),
                                Clamp = m.TryGetProperty("min", out _) || m.TryGetProperty("max", out _),
                                Min = Float(m, "min", float.MinValue), Max = Float(m, "max", float.MaxValue),
                            });
                    c = tc;
                    break;
                }
                case "path":
                {
                    var pc = new PathConstraintData(name)
                    {
                        Target = d.FindSlot(Str(e, "target") ?? "") ?? throw new InvalidDataException($"path constraint '{name}': no target slot"),
                        PositionMode = Str(e, "positionMode") == "fixed" ? PathPositionMode.Fixed : PathPositionMode.Percent,
                        SpacingMode = Str(e, "spacingMode") switch { "fixed" => PathSpacingMode.Fixed, "percent" => PathSpacingMode.Percent, _ => PathSpacingMode.Length },
                        RotateMode = Str(e, "rotateMode") switch { "chain" => PathRotateMode.Chain, "chainScale" => PathRotateMode.ChainScale, _ => PathRotateMode.Tangent },
                        OffsetRotation = Float(e, "offsetRotation", 0), Position = Float(e, "position", 0), Spacing = Float(e, "spacing", 0),
                    };
                    if (e.TryGetProperty("bones", out var bs)) foreach (var b in bs.EnumerateArray()) pc.Bones.Add(NeedBone(d, b.GetString(), name));
                    if (e.TryGetProperty("mix", out var mx)) { pc.MixRotate = Float(mx, "rotate", 1); pc.MixX = Float(mx, "x", 1); pc.MixY = Float(mx, "y", 1); }
                    c = pc;
                    break;
                }
                case "distance":
                {
                    c = new DistanceConstraintData(name)
                    {
                        Bone = NeedBone(d, Str(e, "bone"), name), Target = NeedBone(d, Str(e, "target"), name),
                        Mode = Str(e, "mode") switch { "further" => DistanceMode.Further, "exact" => DistanceMode.Exact, _ => DistanceMode.Closer },
                        Distance = Float(e, "distance", 100), Mix = Float(e, "mix", 1),
                    };
                    break;
                }
                case "slider":
                {
                    var sl = new SliderConstraintData(name)
                    {
                        PendingName = Str(e, "animation") ?? throw new InvalidDataException($"slider '{name}' names no animation"),
                        Time = Float(e, "time", 0), Mix = Float(e, "mix", 1), Loop = Bool(e, "loop", false), Additive = Bool(e, "additive", false),
                    };
                    if (Str(e, "bone") is string bn)
                    {
                        sl.Bone = NeedBone(d, bn, name);
                        sl.Property = Str(e, "property") switch
                        {
                            null or "rotate" => SliderSource.Rotate, "x" => SliderSource.X, "y" => SliderSource.Y,
                            "scaleX" => SliderSource.ScaleX, "scaleY" => SliderSource.ScaleY,
                            var o => throw new InvalidDataException($"slider '{name}': unknown property '{o}'"),
                        };
                        sl.Scale = Float(e, "scale", 1); sl.Offset = Float(e, "offset", 0);
                    }
                    c = sl;
                    break;
                }
                case "physics":
                {
                    var ph = new PhysicsConstraintData(name)
                    {
                        Bone = NeedBone(d, Str(e, "bone"), name), Step = Float(e, "step", 1f / 60f), Inertia = Float(e, "inertia", 1),
                        Strength = Float(e, "strength", 100), Damping = Float(e, "damping", 0.4f), Mass = Float(e, "mass", 1),
                        Wind = Float(e, "wind", 0), Gravity = Float(e, "gravity", 0), Mix = Float(e, "mix", 1), Limit = Float(e, "limit", 5000),
                    };
                    if (e.TryGetProperty("affects", out var af))
                    {
                        ph.Affects = PhysicsAffects.None;
                        foreach (var v in af.EnumerateArray())
                            ph.Affects |= v.GetString() switch
                            {
                                "x" => PhysicsAffects.X, "y" => PhysicsAffects.Y, "rotate" => PhysicsAffects.Rotate,
                                "scaleX" => PhysicsAffects.ScaleX, "shearX" => PhysicsAffects.ShearX,
                                var o => throw new InvalidDataException($"physics '{name}': unknown value '{o}'"),
                            };
                    }
                    c = ph;
                    break;
                }
                default:
                    throw new InvalidDataException($"constraint '{name}': unknown type '{type}'");
            }
            c.Order = Int(e, "order", 0);
            c.SkinRequired = Bool(e, "skinRequired", false);
            return c;
        }

        static TransformProperty ParseProp(string? s) => s switch
        {
            "rotate" => TransformProperty.Rotate, "x" => TransformProperty.X, "y" => TransformProperty.Y,
            "scaleX" => TransformProperty.ScaleX, "scaleY" => TransformProperty.ScaleY, "shearY" => TransformProperty.ShearY,
            _ => throw new InvalidDataException("unknown transform property " + s),
        };

        static string PropName(TransformProperty p) => p switch
        {
            TransformProperty.Rotate => "rotate", TransformProperty.X => "x", TransformProperty.Y => "y",
            TransformProperty.ScaleX => "scaleX", TransformProperty.ScaleY => "scaleY", _ => "shearY",
        };

        static void WriteConstraint(Utf8JsonWriter w, ConstraintData c)
        {
            w.WriteStartObject();
            w.WriteString("name", c.Name);
            if (c.Order != 0) w.WriteNumber("order", c.Order);
            if (c.SkinRequired) w.WriteBoolean("skinRequired", true);
            switch (c)
            {
                case IkConstraintData ik:
                    w.WriteString("type", "ik");
                    w.WriteStartArray("bones"); foreach (var b in ik.Bones) w.WriteStringValue(b.Name); w.WriteEndArray();
                    w.WriteString("target", ik.Target.Name);
                    Num(w, "mix", ik.Mix, 1);
                    if (!ik.BendPositive) w.WriteBoolean("bendPositive", false);
                    Num(w, "softness", ik.Softness, 0);
                    if (ik.Stretch) w.WriteBoolean("stretch", true);
                    if (ik.Compress) w.WriteBoolean("compress", true);
                    if (ik.KeepVolume) w.WriteBoolean("keepVolume", true);
                    if (ik.Iterations != 10) w.WriteNumber("iterations", ik.Iterations);
                    Num(w, "tolerance", ik.Tolerance, 0.01f);
                    break;
                case TransformConstraintData tc:
                    w.WriteString("type", "transform");
                    w.WriteString("source", tc.Source.Name);
                    w.WriteStartArray("bones"); foreach (var b in tc.Bones) w.WriteStringValue(b.Name); w.WriteEndArray();
                    if (tc.LocalSource) w.WriteBoolean("localSource", true);
                    if (tc.LocalTarget) w.WriteBoolean("localTarget", true);
                    if (tc.Additive) w.WriteBoolean("additive", true);
                    w.WriteStartObject("mix");
                    w.WriteNumber("rotate", tc.MixRotate); w.WriteNumber("x", tc.MixX); w.WriteNumber("y", tc.MixY);
                    w.WriteNumber("scaleX", tc.MixScaleX); w.WriteNumber("scaleY", tc.MixScaleY); w.WriteNumber("shearY", tc.MixShearY);
                    w.WriteEndObject();
                    w.WriteStartArray("maps");
                    foreach (var m in tc.Maps)
                    {
                        w.WriteStartObject();
                        w.WriteString("from", PropName(m.From)); w.WriteString("to", PropName(m.To));
                        Num(w, "offset", m.Offset, 0); Num(w, "scale", m.Scale, 1);
                        if (m.Clamp) { w.WriteNumber("min", m.Min); w.WriteNumber("max", m.Max); }
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    break;
                case PathConstraintData pc:
                    w.WriteString("type", "path");
                    w.WriteStartArray("bones"); foreach (var b in pc.Bones) w.WriteStringValue(b.Name); w.WriteEndArray();
                    w.WriteString("target", pc.Target.Name);
                    if (pc.PositionMode == PathPositionMode.Fixed) w.WriteString("positionMode", "fixed");
                    if (pc.SpacingMode != PathSpacingMode.Length) w.WriteString("spacingMode", pc.SpacingMode == PathSpacingMode.Fixed ? "fixed" : "percent");
                    if (pc.RotateMode != PathRotateMode.Tangent) w.WriteString("rotateMode", pc.RotateMode == PathRotateMode.Chain ? "chain" : "chainScale");
                    Num(w, "offsetRotation", pc.OffsetRotation, 0); Num(w, "position", pc.Position, 0); Num(w, "spacing", pc.Spacing, 0);
                    w.WriteStartObject("mix");
                    w.WriteNumber("rotate", pc.MixRotate); w.WriteNumber("x", pc.MixX); w.WriteNumber("y", pc.MixY);
                    w.WriteEndObject();
                    break;
                case DistanceConstraintData dc:
                    w.WriteString("type", "distance");
                    w.WriteString("bone", dc.Bone.Name); w.WriteString("target", dc.Target.Name);
                    if (dc.Mode != DistanceMode.Closer) w.WriteString("mode", dc.Mode == DistanceMode.Further ? "further" : "exact");
                    Num(w, "distance", dc.Distance, 100); Num(w, "mix", dc.Mix, 1);
                    break;
                case SliderConstraintData sl:
                    w.WriteString("type", "slider");
                    w.WriteString("animation", sl.Animation.Name);
                    Num(w, "time", sl.Time, 0); Num(w, "mix", sl.Mix, 1);
                    if (sl.Loop) w.WriteBoolean("loop", true);
                    if (sl.Additive) w.WriteBoolean("additive", true);
                    if (sl.Bone != null)
                    {
                        w.WriteString("bone", sl.Bone.Name);
                        w.WriteString("property", sl.Property switch
                        {
                            SliderSource.Rotate => "rotate", SliderSource.X => "x", SliderSource.Y => "y", SliderSource.ScaleX => "scaleX", _ => "scaleY",
                        });
                        Num(w, "scale", sl.Scale, 1); Num(w, "offset", sl.Offset, 0);
                    }
                    break;
                case PhysicsConstraintData ph:
                    w.WriteString("type", "physics");
                    w.WriteString("bone", ph.Bone.Name);
                    w.WriteStartArray("affects");
                    foreach (var (flag, word) in new[] { (PhysicsAffects.X, "x"), (PhysicsAffects.Y, "y"), (PhysicsAffects.Rotate, "rotate"), (PhysicsAffects.ScaleX, "scaleX"), (PhysicsAffects.ShearX, "shearX") })
                        if ((ph.Affects & flag) != 0) w.WriteStringValue(word);
                    w.WriteEndArray();
                    Num(w, "step", ph.Step, 1f / 60f); Num(w, "inertia", ph.Inertia, 1); Num(w, "strength", ph.Strength, 100);
                    Num(w, "damping", ph.Damping, 0.4f); Num(w, "mass", ph.Mass, 1); Num(w, "wind", ph.Wind, 0);
                    Num(w, "gravity", ph.Gravity, 0); Num(w, "mix", ph.Mix, 1); Num(w, "limit", ph.Limit, 5000);
                    break;
                default:
                    throw new NotSupportedException("cannot write constraint type " + c.GetType().Name);
            }
            w.WriteEndObject();
        }

        static Sequence? ReadSequence(JsonElement e, string path, TexturePages? pages)
        {
            if (!e.TryGetProperty("sequence", out var se)) return null;
            int count = Int(se, "count", 1);
            if (count < 1 || count > 100000) throw new InvalidDataException("bad sequence frame count");
            var seq = new Sequence(count) { Start = Int(se, "start", 1), Digits = Int(se, "digits", 0), SetupIndex = Int(se, "setup", 0) };
            for (int i = 0; i < count; i++) seq.Regions[i] = pages?.Find(seq.FramePath(path, i));
            return seq;
        }

        static void ReadPolygonVertices(PolygonAttachment poly, float[] verts, SkeletonData data, string name)
        {
            if (verts.Length == poly.VertexCount * 2) { poly.Vertices = verts; return; }
            var bones = new List<int>(); var vals = new List<float>();
            int p = 0;
            for (int v = 0; v < poly.VertexCount; v++)
            {
                if (p >= verts.Length) throw new InvalidDataException($"'{name}': weighted vertices end early");
                int n = (int)verts[p++];
                if (n < 1 || n > 64 || p + n * 4 > verts.Length) throw new InvalidDataException($"'{name}': bad influence count");
                bones.Add(n);
                for (int k = 0; k < n; k++)
                {
                    int b = (int)verts[p++];
                    if (b < 0 || b >= data.Bones.Count) throw new InvalidDataException($"'{name}': bone index {b} out of range");
                    bones.Add(b); vals.Add(verts[p++]); vals.Add(verts[p++]); vals.Add(verts[p++]);
                }
            }
            poly.Bones = bones.ToArray(); poly.Vertices = vals.ToArray();
        }

        static float[] Floats(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out var a) || a.ValueKind != JsonValueKind.Array) return Array.Empty<float>();
            var r = new float[a.GetArrayLength()];
            int i = 0;
            foreach (var v in a.EnumerateArray()) r[i++] = v.GetSingle();
            return r;
        }

        static Attachment ReadAttachment(string name, JsonElement e, TexturePages? pages, SkeletonData data)
        {
            string type = Str(e, "type") ?? "image";
            switch (type)
            {
                case "image":
                {
                    var r = new RegionAttachment(name)
                    {
                        Path = Str(e, "path") ?? name,
                        X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0),
                        ScaleX = Float(e, "scaleX", 1), ScaleY = Float(e, "scaleY", 1),
                        Width = Float(e, "width", 32), Height = Float(e, "height", 32),
                        Color = Color(e, "color", Rgba.White), FitLayout = Bool(e, "fitLayout", false), Slice = ReadEdges(e, "slice"),
                    };
                    r.Sequence = ReadSequence(e, r.Path, pages);
                    r.Region = pages?.Find(r.Path) ?? r.Sequence?.Regions[r.Sequence.SetupIndex];
                    r.UpdateGeometry();
                    return r;
                }
                case "hitshape" when Str(e, "shape") is "rectangle" or "ellipse":
                {
                    var hs = new HitShapeAttachment(name);
                    hs.SetShape(Str(e, "shape") == "ellipse" ? HitShapeKind.Ellipse : HitShapeKind.Rectangle, Float(e, "x", 0), Float(e, "y", 0),
                                Float(e, "width", 0), Float(e, "height", 0), Float(e, "rotation", 0));
                    if (Str(e, "color") is string hc) hs.EditorColor = Rgba.FromHex(hc);
                    return hs;
                }
                case "hitshape":
                case "clip":
                {
                    PolygonAttachment poly = type == "clip"
                        ? new ClipAttachment(name) { EndSlot = Str(e, "end") is string en ? data.FindSlot(en) ?? throw new InvalidDataException($"clip '{name}': no slot '{en}'") : null }
                        : new HitShapeAttachment(name);
                    if (poly is ClipAttachment clipA) clipA.Inverse = Bool(e, "inverse", false);
                    poly.VertexCount = Int(e, "vertexCount", 0);
                    ReadPolygonVertices(poly, Floats(e, "vertices"), data, name);
                    if (Str(e, "color") is string pc) poly.EditorColor = Rgba.FromHex(pc);
                    return poly;
                }
                case "path":
                {
                    var path = new PathAttachment(name) { Closed = Bool(e, "closed", false), VertexCount = Int(e, "vertexCount", 0) };
                    if (path.VertexCount % 3 != 0) throw new InvalidDataException($"path '{name}': vertexCount must be 3 per knot");
                    ReadPolygonVertices(path, Floats(e, "vertices"), data, name);
                    return path;
                }
                case "shape":
                {
                    var shape = ReadShape(e, name);
                    foreach (var c in shape.Contours)
                        if (!c.ValidWeights(data.Bones.Count)) throw new InvalidDataException($"shape '{name}': damaged bone weights");
                    return shape;
                }
                case "text":
                    return ReadText(e, name);
                case "point":
                    return new PointAttachment(name) { X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0) };
                case "effect":
                {
                    string kindName = Str(e, "kind") ?? "beam";
                    int k = Array.IndexOf(EffectSettings.KindNames, kindName);
                    if (k < 0) throw new InvalidDataException($"effect '{name}': unknown kind '{kindName}'");
                    var fx = new EffectAttachment(name, (EffectKind)k)
                        { X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0), Target = Str(e, "target") ?? "" };
                    foreach (var st in EffectSettings.Of(fx.Kind))
                    {
                        if (st.Kind == EffectValueKind.Color) fx.SetColor(st.Name, Color(e, st.Name, st.DefaultColor));
                        else fx.Set(st.Name, st.Kind == EffectValueKind.Toggle ? (Bool(e, st.Name, st.Default != 0) ? 1 : 0) : Float(e, st.Name, st.Default));
                    }
                    return fx;
                }
                case "particles":
                    return new ParticleEffectAttachment(name)
                    {
                        Effect = Str(e, "effect") ?? "", X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0),
                        Scale = Float(e, "scale", 40), Speed = Float(e, "speed", 1), Loop = Bool(e, "loop", true), Color = Color(e, "color", Rgba.White),
                        ZForward = Bool(e, "zForward", true),
                    };
                case "nested":
                    return new NestedSkeletonAttachment(name)
                    {
                        Skeleton = Str(e, "skeleton") ?? name, Animation = Str(e, "animation"), Skin = Str(e, "skin"), Loop = Bool(e, "loop", true),
                        X = Float(e, "x", 0), Y = Float(e, "y", 0), Rotation = Float(e, "rotation", 0),
                        ScaleX = Float(e, "scaleX", 1), ScaleY = Float(e, "scaleY", 1),
                        Machine = Str(e, "machine"), Model = Str(e, "model"), StepX = Float(e, "stepX", 0), StepY = Float(e, "stepY", 0),
                    };
                case "mesh":
                case "linkedmesh":
                {
                    var m = new MeshAttachment(name)
                    {
                        Path = Str(e, "path") ?? name,
                        Color = Color(e, "color", Rgba.White),
                        Width = Float(e, "width", 0), Height = Float(e, "height", 0),
                        InheritDeform = Bool(e, "inheritDeform", true),
                    };
                    m.Sequence = ReadSequence(e, m.Path, pages);
                    m.Region = pages?.Find(m.Path) ?? m.Sequence?.Regions[m.Sequence.SetupIndex];
                    if (type == "linkedmesh") return m;   // shape filled in when the parent is known

                    m.RegionUvs = Floats(e, "uvs");
                    m.VertexCount = m.RegionUvs.Length / 2;
                    var tris = Floats(e, "triangles");
                    m.Triangles = new ushort[tris.Length];
                    for (int i = 0; i < tris.Length; i++)
                    {
                        int t = (int)tris[i];
                        if (t < 0 || t >= m.VertexCount) throw new InvalidDataException($"mesh '{name}': triangle index {t} out of range");
                        m.Triangles[i] = (ushort)t;
                    }
                    var verts = Floats(e, "vertices");
                    if (verts.Length == m.VertexCount * 2) m.Vertices = verts;
                    else
                    {
                        // Weighted: per vertex: influence count, then bone index, x, y, weight per influence.
                        var bones = new List<int>(); var vals = new List<float>();
                        int p = 0;
                        for (int v = 0; v < m.VertexCount; v++)
                        {
                            if (p >= verts.Length) throw new InvalidDataException($"mesh '{name}': weighted vertices end early");
                            int n = (int)verts[p++];
                            if (n < 1 || n > 64 || p + n * 4 > verts.Length) throw new InvalidDataException($"mesh '{name}': bad influence count");
                            bones.Add(n);
                            for (int k = 0; k < n; k++)
                            {
                                int b = (int)verts[p++];
                                if (b < 0 || b >= data.Bones.Count) throw new InvalidDataException($"mesh '{name}': bone index {b} out of range");
                                bones.Add(b); vals.Add(verts[p++]); vals.Add(verts[p++]); vals.Add(verts[p++]);
                            }
                        }
                        m.Bones = bones.ToArray(); m.Vertices = vals.ToArray();
                    }
                    m.HullLength = Int(e, "hull", m.VertexCount);
                    var edges = Floats(e, "edges");
                    if (edges.Length > 0) { m.Edges = new int[edges.Length]; for (int i = 0; i < edges.Length; i++) m.Edges[i] = (int)edges[i]; }
                    m.UpdateUvs();
                    return m;
                }
                default:
                    throw new InvalidDataException($"attachment '{name}': unknown type '{type}'");
            }
        }

        static AnimationData ReadAnimation(JsonElement ae, SkeletonData data)
        {
            var anim = new AnimationData(Str(ae, "name") ?? throw new InvalidDataException("an animation has no name"));

            if (ae.TryGetProperty("bones", out var bones))
            {
                foreach (var bp in bones.EnumerateObject())
                {
                    var bone = data.FindBone(bp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no bone '{bp.Name}'");
                    foreach (var tp in bp.Value.EnumerateObject())
                    {
                        var keys = tp.Value;
                        int n = keys.GetArrayLength();
                        if (n == 0) continue;
                        if (tp.Name == "inherit")
                        {
                            var it = new InheritTimeline(n, bone.Index);
                            int k = 0;
                            foreach (var ke in keys.EnumerateArray())
                                it.SetKey(k++, Float(ke, "time", 0), Bool(ke, "translation", true), Bool(ke, "rotation", true), Bool(ke, "scale", true), Bool(ke, "reflection", true));
                            anim.Timelines.Add(it);
                            continue;
                        }
                        var prop = tp.Name switch
                        {
                            "rotate" => BoneProperty.Rotate, "translate" => BoneProperty.Translate,
                            "translateX" => BoneProperty.TranslateX, "translateY" => BoneProperty.TranslateY,
                            "scale" => BoneProperty.Scale, "scaleX" => BoneProperty.ScaleX, "scaleY" => BoneProperty.ScaleY,
                            "shear" => BoneProperty.Shear, "shearX" => BoneProperty.ShearX, "shearY" => BoneProperty.ShearY,
                            _ => throw new InvalidDataException($"animation '{anim.Name}', bone '{bp.Name}': unknown timeline '{tp.Name}'"),
                        };
                        var tl = new BoneTimeline(n, bone.Index, prop);
                        bool pair = tl.Channels == 2;
                        float def = prop is BoneProperty.Scale or BoneProperty.ScaleX or BoneProperty.ScaleY ? 1f : 0f;
                        ReadCurveKeys(tl, keys, (ke, vals) =>
                        {
                            if (pair) { vals[0] = Float(ke, "x", def); vals[1] = Float(ke, "y", def); }
                            else vals[0] = Float(ke, "value", def);
                        });
                        anim.Timelines.Add(tl);
                    }
                }
            }

            if (ae.TryGetProperty("slots", out var slots))
            {
                foreach (var sp in slots.EnumerateObject())
                {
                    var slot = data.FindSlot(sp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no slot '{sp.Name}'");
                    foreach (var tp in sp.Value.EnumerateObject())
                    {
                        var keys = tp.Value;
                        int n = keys.GetArrayLength();
                        if (n == 0) continue;
                        if (tp.Name == "attachment")
                        {
                            var at = new AttachmentTimeline(n, slot.Index);
                            int k = 0;
                            foreach (var ke in keys.EnumerateArray()) at.SetKey(k++, Float(ke, "time", 0), Str(ke, "name"));
                            anim.Timelines.Add(at);
                            continue;
                        }
                        var kind = tp.Name switch
                        {
                            "rgba" => ColorChannels.Rgba, "rgb" => ColorChannels.Rgb, "alpha" => ColorChannels.Alpha,
                            "rgba2" => ColorChannels.RgbaDark, "rgb2" => ColorChannels.RgbDark,
                            _ => throw new InvalidDataException($"animation '{anim.Name}', slot '{sp.Name}': unknown timeline '{tp.Name}'"),
                        };
                        var ct = new SlotColorTimeline(n, slot.Index, kind);
                        ReadCurveKeys(ct, keys, (ke, vals) =>
                        {
                            switch (kind)
                            {
                                case ColorChannels.Alpha: vals[0] = Float(ke, "value", 1); break;
                                case ColorChannels.Rgb: { var c = Color(ke, "color", Rgba.White); vals[0] = c.R; vals[1] = c.G; vals[2] = c.B; break; }
                                case ColorChannels.Rgba: { var c = Color(ke, "color", Rgba.White); vals[0] = c.R; vals[1] = c.G; vals[2] = c.B; vals[3] = c.A; break; }
                                default:
                                {
                                    var c = Color(ke, "light", Rgba.White); var d = Color(ke, "dark", Rgba.Black);
                                    int o = 0;
                                    vals[o++] = c.R; vals[o++] = c.G; vals[o++] = c.B;
                                    if (kind == ColorChannels.RgbaDark) vals[o++] = c.A;
                                    vals[o++] = d.R; vals[o++] = d.G; vals[o] = d.B;
                                    break;
                                }
                            }
                        });
                        anim.Timelines.Add(ct);
                    }
                }
            }

            foreach (var section in new[] { "deform", "sequence" })
            {
                if (!ae.TryGetProperty(section, out var bySkin)) continue;
                foreach (var kp in bySkin.EnumerateObject())
                {
                    var skin = data.FindSkin(kp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no skin '{kp.Name}'");
                    foreach (var sp in kp.Value.EnumerateObject())
                    {
                        var slot = data.FindSlot(sp.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no slot '{sp.Name}'");
                        foreach (var ap in sp.Value.EnumerateObject())
                        {
                            var att = skin.Get(slot.Index, ap.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no attachment '{ap.Name}' in slot '{sp.Name}'");
                            int n = ap.Value.GetArrayLength();
                            if (n == 0) continue;
                            if (section == "deform")
                            {
                                if (att is not MeshAttachment mesh) throw new InvalidDataException($"animation '{anim.Name}': '{ap.Name}' is not a mesh");
                                var dt = new DeformTimeline(n, slot.Index, mesh);
                                int k = 0;
                                var curves = new List<(int key, JsonElement c)>();
                                foreach (var ke in ap.Value.EnumerateArray())
                                {
                                    float[]? offs = ke.TryGetProperty("offsets", out var oe) && oe.ValueKind == JsonValueKind.Array ? Floats(ke, "offsets") : null;
                                    if (offs != null && offs.Length != mesh.DeformLength)
                                        throw new InvalidDataException($"animation '{anim.Name}': '{ap.Name}' keys need {mesh.DeformLength} offsets");
                                    var curve = CurveType.Linear;
                                    if (ke.TryGetProperty("curve", out var ce))
                                    {
                                        if (ce.ValueKind == JsonValueKind.String && Curves.TryParse(ce.GetString(), out var named) && named != CurveType.Bezier) curve = named;
                                        else if (ce.ValueKind == JsonValueKind.Array) { curve = CurveType.Bezier; curves.Add((k, ce)); }
                                    }
                                    dt.SetKey(k++, Float(ke, "time", 0), offs, curve);
                                }
                                foreach (var (key, c) in curves)
                                    if (key < n - 1 && c.GetArrayLength() == 4)
                                        dt.Progress.SetBezier(key, 0, c[0].GetSingle(), c[1].GetSingle() + key, c[2].GetSingle(), c[3].GetSingle() + key);
                                anim.Timelines.Add(dt);
                            }
                            else
                            {
                                var st = new SequenceTimeline(n, slot.Index, att);
                                int k = 0;
                                foreach (var ke in ap.Value.EnumerateArray())
                                    st.SetKey(k++, Float(ke, "time", 0), ParseSequenceMode(Str(ke, "mode")), Int(ke, "index", 0), Float(ke, "delay", 1f / 30f));
                                anim.Timelines.Add(st);
                            }
                        }
                    }
                }
            }

            ReadShapeKeys(ae, data, anim);
            ReadTextKeys(ae, data, anim);

            if (ae.TryGetProperty("drawOrder", out var dor) && dor.GetArrayLength() > 0)
            {
                var dt = new DrawOrderTimeline(dor.GetArrayLength());
                int k = 0;
                foreach (var ke in dor.EnumerateArray())
                {
                    int[]? order = null;
                    if (ke.TryGetProperty("order", out var oe) && oe.ValueKind == JsonValueKind.Array)
                    {
                        // Slots the key does not list (added after it was made) keep their setup order, after the listed ones.
                        order = new int[data.Slots.Count];
                        var seen = new bool[order.Length];
                        int i = 0;
                        foreach (var se in oe.EnumerateArray())
                        {
                            var sname = se.GetString() ?? "";
                            int idx = (data.FindSlot(sname) ?? throw new InvalidDataException($"animation '{anim.Name}': draw order names no slot '{sname}'")).Index;
                            if (seen[idx]) throw new InvalidDataException($"animation '{anim.Name}': draw order lists '{sname}' twice");
                            seen[idx] = true;
                            order[i++] = idx;
                        }
                        for (int u = 0; u < order.Length; u++) if (!seen[u]) order[i++] = u;
                    }
                    dt.SetKey(k++, Float(ke, "time", 0), order);
                }
                anim.Timelines.Add(dt);
            }

            ReadScriptKeys(ae, data, anim);
            if (ae.TryGetProperty("constraints", out var cons))
            {
                foreach (var cp in cons.EnumerateObject())
                {
                    int ci = data.Constraints.FindIndex(c => c.Name == cp.Name);
                    if (ci < 0) throw new InvalidDataException($"animation '{anim.Name}': no constraint '{cp.Name}'");
                    foreach (var tp in cp.Value.EnumerateObject())
                    {
                        int n = tp.Value.GetArrayLength();
                        if (n == 0) continue;
                        if (tp.Name == "reset")
                        {
                            if (data.Constraints[ci] is not PhysicsConstraintData)
                                throw new InvalidDataException($"animation '{anim.Name}': '{cp.Name}' is not physics and cannot be reset");
                            anim.Timelines.Add(ReadResetKeys(tp.Value, ci));
                            continue;
                        }
                        if (!ConstraintValues.TryParse(tp.Name, out var v) || !ConstraintValues.TrySetup(data.Constraints[ci], v, out float def))
                            throw new InvalidDataException($"animation '{anim.Name}', constraint '{cp.Name}': no setting '{tp.Name}'");
                        var tl = new ConstraintTimeline(n, ci, v);
                        ReadCurveKeys(tl, tp.Value, (ke, vals) => vals[0] = Float(ke, "value", def));
                        anim.Timelines.Add(tl);
                    }
                }
            }

            if (ae.TryGetProperty("nested", out var nested))
                foreach (var np in nested.EnumerateObject())
                {
                    var slot = data.FindSlot(np.Name) ?? throw new InvalidDataException($"animation '{anim.Name}': no slot '{np.Name}'");
                    int n = np.Value.GetArrayLength();
                    if (n == 0) continue;
                    var nt = new NestedTimeline(n, slot.Index);
                    int k = 0;
                    foreach (var ke in np.Value.EnumerateArray())
                        nt.SetKey(k++, Float(ke, "time", 0), new NestedKey
                        {
                            Action = Str(ke, "action") switch
                            {
                                null or "play" => NestedAction.Play, "stop" => NestedAction.Stop, "seek" => NestedAction.Seek,
                                var o => throw new InvalidDataException($"animation '{anim.Name}': unknown nested action '{o}'"),
                            },
                            Animation = Str(ke, "animation"), Loop = Bool(ke, "loop", true), Time = Float(ke, "at", 0),
                        });
                    anim.Timelines.Add(nt);
                }

            if (ae.TryGetProperty("drawOrderGroups", out var groups))
                foreach (var ge in groups.EnumerateArray())
                {
                    var members = new List<int>();
                    foreach (var n in ge.GetProperty("slots").EnumerateArray())
                        members.Add((data.FindSlot(n.GetString() ?? "") ?? throw new InvalidDataException($"animation '{anim.Name}': draw order group names no slot '{n.GetString()}'")).Index);
                    members.Sort();
                    var keys = ge.GetProperty("keys");
                    var gt = new DrawOrderGroupTimeline(keys.GetArrayLength(), members.ToArray());
                    int k = 0;
                    foreach (var ke in keys.EnumerateArray())
                    {
                        int[]? order = null;
                        if (ke.TryGetProperty("order", out var oe) && oe.ValueKind == JsonValueKind.Array)
                        {
                            var list = new List<int>();
                            foreach (var n in oe.EnumerateArray()) list.Add((data.FindSlot(n.GetString() ?? "") ?? throw new InvalidDataException("draw order group: unknown slot")).Index);
                            order = list.ToArray();
                        }
                        gt.SetKey(k++, Float(ke, "time", 0), order);
                    }
                    anim.Timelines.Add(gt);
                }

            if (ae.TryGetProperty("solos", out var solok))
                foreach (var sp in solok.EnumerateObject())
                {
                    int si = data.Solos.FindIndex(x => x.Name == sp.Name);
                    if (si < 0) throw new InvalidDataException($"animation '{anim.Name}': no solo group '{sp.Name}'");
                    var st = new SoloTimeline(sp.Value.GetArrayLength(), si);
                    int k = 0;
                    foreach (var ke in sp.Value.EnumerateArray()) st.SetKey(k++, Float(ke, "time", 0), Int(ke, "active", 0));
                    anim.Timelines.Add(st);
                }

            if (ae.TryGetProperty("physicsReset", out var prs) && prs.GetArrayLength() > 0)
                anim.Timelines.Add(ReadResetKeys(prs, -1));

            if (ae.TryGetProperty("events", out var evs) && evs.GetArrayLength() > 0)
            {
                var et = new EventTimeline(evs.GetArrayLength());
                int k = 0;
                foreach (var ke in evs.EnumerateArray())
                {
                    string en = Str(ke, "name") ?? throw new InvalidDataException($"animation '{anim.Name}': an event key has no name");
                    var ed = data.FindEvent(en) ?? throw new InvalidDataException($"animation '{anim.Name}': no event '{en}'");
                    var ev = new AnimEvent(Float(ke, "time", 0), ed);
                    if (ke.TryGetProperty("int", out var vi)) ev.Int = vi.GetInt32();
                    if (ke.TryGetProperty("float", out var vf)) ev.Float = vf.GetSingle();
                    if (ke.TryGetProperty("string", out var vs)) ev.String = vs.GetString();
                    if (ke.TryGetProperty("volume", out var vv)) ev.Volume = vv.GetSingle();
                    if (ke.TryGetProperty("balance", out var vb)) ev.Balance = vb.GetSingle();
                    et.SetKey(k++, ev);
                }
                anim.Timelines.Add(et);
            }

            anim.Seal();
            anim.Duration = MathF.Max(anim.Duration, Float(ae, "duration", 0));
            return anim;
        }

        static PhysicsResetTimeline ReadResetKeys(JsonElement keys, int constraint)
        {
            var t = new PhysicsResetTimeline(keys.GetArrayLength(), constraint);
            int k = 0;
            foreach (var ke in keys.EnumerateArray()) t.SetKey(k++, Float(ke, "time", 0));
            return t;
        }

        delegate void KeyValues(JsonElement key, Span<float> values);

        static void ReadCurveKeys(CurveTimeline tl, JsonElement keys, KeyValues read)
        {
            int n = keys.GetArrayLength(), k = 0;
            Span<float> vals = stackalloc float[tl.Channels];
            var curves = new JsonElement[n];
            foreach (var ke in keys.EnumerateArray())
            {
                vals.Clear();
                read(ke, vals);
                var curve = CurveType.Linear;
                string? scriptCurve = null;
                if (ke.TryGetProperty("curve", out var ce))
                {
                    // "script:name": a curve script's use (plan M11)
                    if (ce.ValueKind == JsonValueKind.String && ce.GetString() is { } cs && cs.StartsWith("script:", StringComparison.Ordinal)) scriptCurve = cs.Substring(7);
                    else if (ce.ValueKind == JsonValueKind.String) curve = Curves.TryParse(ce.GetString(), out var named) && named is not (CurveType.Bezier or CurveType.Script) ? named : CurveType.Linear;
                    else if (ce.ValueKind == JsonValueKind.Array) curve = CurveType.Bezier;
                    curves[k] = ce;
                }
                tl.SetKey(k, Float(ke, "time", 0), vals, curve);
                if (scriptCurve != null) tl.SetScriptCurve(k, scriptCurve);
                k++;
            }
            for (k = 0; k < n - 1; k++)
            {
                if (tl.Curves[k] != CurveType.Bezier) continue;
                var c = curves[k];
                if (c.GetArrayLength() != tl.Channels * 4)
                    throw new InvalidDataException($"a Bezier curve needs {tl.Channels * 4} numbers (4 per channel)");
                for (int ch = 0; ch < tl.Channels; ch++)
                    tl.SetBezier(k, ch, c[ch * 4].GetSingle(), c[ch * 4 + 1].GetSingle(), c[ch * 4 + 2].GetSingle(), c[ch * 4 + 3].GetSingle());
            }
            if (n > 0 && tl.Curves[n - 1] == CurveType.Bezier) tl.Curves[n - 1] = CurveType.Linear;
        }

        // ── Writing ──────────────────────────────────────────────────────────────────────────────────────

        public static byte[] Write(SkeletonData data)
        {
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
            {
                w.WriteStartObject();
                w.WriteString("format", FormatName);
                w.WriteNumber("version", FormatVersion);
                w.WriteNumber("minReader", 1);

                w.WriteStartObject("skeleton");
                if (data.Name.Length > 0) w.WriteString("name", data.Name);
                w.WriteNumber("fps", data.Fps);
                Num(w, "referenceScale", data.ReferenceScale, 100f);
                if (data.GuidesX.Count > 0 || data.GuidesY.Count > 0)
                {
                    w.WriteStartObject("guides");
                    w.WriteStartArray("x"); for (int i = 0; i < data.GuidesX.Count; i++) w.WriteNumberValue(data.GuidesX[i]); w.WriteEndArray();
                    w.WriteStartArray("y"); for (int i = 0; i < data.GuidesY.Count; i++) w.WriteNumberValue(data.GuidesY[i]); w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndObject();
                WriteFonts(w, data);
                WriteLayouts(w, data);
                WriteScripts(w, data);

                w.WriteStartArray("bones");
                foreach (var b in data.Bones)
                {
                    w.WriteStartObject();
                    w.WriteString("name", b.Name);
                    if (b.Parent != null) w.WriteString("parent", b.Parent.Name);
                    Num(w, "length", b.Length, 0); Num(w, "x", b.X, 0); Num(w, "y", b.Y, 0); Num(w, "rotation", b.Rotation, 0);
                    Num(w, "scaleX", b.ScaleX, 1); Num(w, "scaleY", b.ScaleY, 1); Num(w, "shearX", b.ShearX, 0); Num(w, "shearY", b.ShearY, 0);
                    if (!(b.InheritTranslation && b.InheritRotation && b.InheritScale && b.InheritReflection))
                    {
                        w.WriteStartObject("inherit");
                        w.WriteBoolean("translation", b.InheritTranslation); w.WriteBoolean("rotation", b.InheritRotation);
                        w.WriteBoolean("scale", b.InheritScale); w.WriteBoolean("reflection", b.InheritReflection);
                        w.WriteEndObject();
                    }
                    if (b.SkinRequired) w.WriteBoolean("skin", true);
                    w.WriteEndObject();
                }
                w.WriteEndArray();

                w.WriteStartArray("slots");
                foreach (var s in data.Slots)
                {
                    w.WriteStartObject();
                    w.WriteString("name", s.Name);
                    w.WriteString("bone", s.Bone.Name);
                    if (!s.Color.Equals(Rgba.White)) w.WriteString("color", s.Color.ToHex());
                    if (s.DarkColor is Rgba d) w.WriteString("dark", d.ToHex());
                    if (s.AttachmentName != null) w.WriteString("attachment", s.AttachmentName);
                    if (s.Blend != SlotBlend.Normal) w.WriteString("blend", BlendNames[(int)s.Blend]);
                    if (s.Glow > 0) { Num(w, "glow", s.Glow, 0); Num(w, "glowRadius", s.GlowRadius, 16); }
                    if (s.Lit) w.WriteBoolean("lit", true);
                    w.WriteEndObject();
                }
                w.WriteEndArray();

                if (data.Lights.Count > 0 || !data.Ambient.Equals(new Rgba(0.25f, 0.25f, 0.3f, 1f)))
                {
                    if (!data.Ambient.Equals(new Rgba(0.25f, 0.25f, 0.3f, 1f))) w.WriteString("ambient", data.Ambient.ToHex());
                    w.WriteStartArray("lights");
                    foreach (var l in data.Lights)
                    {
                        w.WriteStartObject();
                        w.WriteString("name", l.Name);
                        w.WriteString("bone", l.Bone.Name);
                        if (l.Kind == LightKind.Spot) w.WriteString("kind", "spot");
                        Num(w, "x", l.X, 0); Num(w, "y", l.Y, 0); Num(w, "rotation", l.Rotation, 0);
                        if (!l.Color.Equals(Rgba.White)) w.WriteString("color", l.Color.ToHex());
                        Num(w, "intensity", l.Intensity, 1); Num(w, "radius", l.Radius, 300); Num(w, "falloff", l.Falloff, 1.5f);
                        Num(w, "cone", l.Cone, 35); Num(w, "softness", l.Softness, 0.4f); Num(w, "height", l.Height, 80);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }

                if (data.DrawRules.Count > 0)
                {
                    w.WriteStartArray("drawRules");
                    foreach (var r in data.DrawRules)
                    {
                        w.WriteStartObject(); w.WriteString("slot", r.Slot.Name); w.WriteString("target", r.Target.Name);
                        if (!r.Above) w.WriteBoolean("above", false);
                        if (!r.Active) w.WriteBoolean("active", false);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                if (data.Solos.Count > 0)
                {
                    w.WriteStartArray("solos");
                    foreach (var so in data.Solos)
                    {
                        w.WriteStartObject(); w.WriteString("name", so.Name);
                        w.WriteStartArray("slots"); foreach (var sl in so.Slots) w.WriteStringValue(sl.Name); w.WriteEndArray();
                        if (so.Active != 0) w.WriteNumber("active", so.Active);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }

                var owners = Owners(data);
                w.WriteStartArray("skins");
                foreach (var skin in data.Skins)
                {
                    w.WriteStartObject();
                    w.WriteString("name", skin.Name);
                    if (skin.Bones.Count > 0) { w.WriteStartArray("bones"); foreach (var b in skin.Bones) w.WriteStringValue(b.Name); w.WriteEndArray(); }
                    if (skin.Constraints.Count > 0) { w.WriteStartArray("constraints"); foreach (var c in skin.Constraints) w.WriteStringValue(c.Name); w.WriteEndArray(); }
                    w.WriteStartObject("attachments");
                    var bySlot = new SortedDictionary<int, List<(string name, Attachment a)>>();
                    foreach (var (slot, name, a) in skin.Entries())
                    {
                        if (!bySlot.TryGetValue(slot, out var list)) bySlot[slot] = list = new();
                        list.Add((name, a));
                    }
                    foreach (var kv in bySlot)
                    {
                        w.WriteStartObject(data.Slots[kv.Key].Name);
                        kv.Value.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
                        foreach (var (name, a) in kv.Value) WriteAttachment(w, name, a, data.Slots[kv.Key].Name, owners);
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                w.WriteEndArray();

                w.WriteStartArray("events");
                foreach (var e in data.Events)
                {
                    w.WriteStartObject();
                    w.WriteString("name", e.Name);
                    if (e.Int != 0) w.WriteNumber("int", e.Int);
                    Num(w, "float", e.Float, 0);
                    if (e.String != null) w.WriteString("string", e.String);
                    if (e.AudioPath != null) w.WriteString("audio", e.AudioPath);
                    Num(w, "volume", e.Volume, 1); Num(w, "balance", e.Balance, 0);
                    w.WriteEndObject();
                }
                w.WriteEndArray();

                if (data.Constraints.Count > 0)
                {
                    w.WriteStartArray("constraints");
                    foreach (var c in data.Constraints) WriteConstraint(w, c);
                    w.WriteEndArray();
                }

                w.WriteStartArray("animations");
                foreach (var a in data.Animations) WriteAnimation(w, a, data, owners);
                w.WriteEndArray();
                if (data.StateMachines.Count > 0) WriteStateMachines(w, data);
                if (data.DataModels.Count > 0) WriteDataModels(w, data);

                w.WriteEndObject();
            }
            return ms.ToArray();
        }

        static void WriteAttachment(Utf8JsonWriter w, string name, Attachment a, string slotName,
                                    Dictionary<Attachment, (string skin, string slot, string name)> owners)
        {
            w.WriteStartObject(name);
            switch (a)
            {
                case RegionAttachment r:
                    w.WriteString("type", "image");
                    if (r.Path != name) w.WriteString("path", r.Path);
                    Num(w, "x", r.X, 0); Num(w, "y", r.Y, 0); Num(w, "rotation", r.Rotation, 0);
                    Num(w, "scaleX", r.ScaleX, 1); Num(w, "scaleY", r.ScaleY, 1);
                    w.WriteNumber("width", r.Width); w.WriteNumber("height", r.Height);
                    if (!r.Color.Equals(Rgba.White)) w.WriteString("color", r.Color.ToHex());
                    if (r.FitLayout) { w.WriteBoolean("fitLayout", true); WriteEdges(w, "slice", r.Slice); }
                    WriteSequence(w, r.Sequence);
                    break;
                case HitShapeAttachment hs when hs.Kind != HitShapeKind.Polygon:
                    w.WriteString("type", "hitshape");
                    w.WriteString("shape", hs.Kind == HitShapeKind.Ellipse ? "ellipse" : "rectangle");
                    Num(w, "x", hs.X, 0); Num(w, "y", hs.Y, 0); w.WriteNumber("width", hs.Width); w.WriteNumber("height", hs.Height);
                    Num(w, "rotation", hs.Rotation, 0);
                    break;
                case PolygonAttachment poly:
                    w.WriteString("type", poly switch { ClipAttachment => "clip", PathAttachment => "path", _ => "hitshape" });
                    if (poly is ClipAttachment { Inverse: true }) w.WriteBoolean("inverse", true);
                    if (poly is PathAttachment { Closed: true }) w.WriteBoolean("closed", true);
                    if (poly is ClipAttachment { EndSlot: not null } ca) w.WriteString("end", ca.EndSlot.Name);
                    w.WriteNumber("vertexCount", poly.VertexCount);
                    w.WriteStartArray("vertices");
                    if (poly.Bones == null) foreach (var v in poly.Vertices) w.WriteNumberValue(v);
                    else
                    {
                        int bi = 0, fi = 0;
                        for (int v = 0; v < poly.VertexCount; v++)
                        {
                            int n = poly.Bones[bi++];
                            w.WriteNumberValue(n);
                            for (int k = 0; k < n; k++)
                            {
                                w.WriteNumberValue(poly.Bones[bi++]);
                                w.WriteNumberValue(poly.Vertices[fi++]); w.WriteNumberValue(poly.Vertices[fi++]); w.WriteNumberValue(poly.Vertices[fi++]);
                            }
                        }
                    }
                    w.WriteEndArray();
                    break;
                case ShapeAttachment sh:
                    w.WriteString("type", "shape");
                    WriteShape(w, sh);
                    break;
                case TextAttachment tx:
                    w.WriteString("type", "text");
                    WriteText(w, tx);
                    break;
                case PointAttachment pt:
                    w.WriteString("type", "point");
                    Num(w, "x", pt.X, 0); Num(w, "y", pt.Y, 0); Num(w, "rotation", pt.Rotation, 0);
                    break;
                case EffectAttachment fx:
                    w.WriteString("type", "effect");
                    w.WriteString("kind", EffectSettings.KindNames[(int)fx.Kind]);
                    Num(w, "x", fx.X, 0); Num(w, "y", fx.Y, 0); Num(w, "rotation", fx.Rotation, 0);
                    if (fx.Target.Length > 0) w.WriteString("target", fx.Target);
                    foreach (var st in EffectSettings.Of(fx.Kind))
                    {
                        if (st.Kind == EffectValueKind.Color)
                        {
                            var c = fx.GetColor(st.Name);
                            if (!c.Equals(st.DefaultColor)) w.WriteString(st.Name, c.ToHex());
                        }
                        else if (st.Kind == EffectValueKind.Toggle) { bool on = fx.Values[st.Offset] != 0; if (on != (st.Default != 0)) w.WriteBoolean(st.Name, on); }
                        else Num(w, st.Name, fx.Values[st.Offset], st.Default);
                    }
                    break;
                case ParticleEffectAttachment pe:
                    w.WriteString("type", "particles");
                    w.WriteString("effect", pe.Effect);
                    Num(w, "x", pe.X, 0); Num(w, "y", pe.Y, 0); Num(w, "rotation", pe.Rotation, 0);
                    Num(w, "scale", pe.Scale, 40); Num(w, "speed", pe.Speed, 1);
                    if (!pe.Loop) w.WriteBoolean("loop", false);
                    if (!pe.ZForward) w.WriteBoolean("zForward", false);
                    if (!pe.Color.Equals(Rgba.White)) w.WriteString("color", pe.Color.ToHex());
                    break;
                case NestedSkeletonAttachment ns:
                    w.WriteString("type", "nested");
                    if (ns.Skeleton != name) w.WriteString("skeleton", ns.Skeleton);
                    if (ns.Animation != null) w.WriteString("animation", ns.Animation);
                    if (ns.Skin != null) w.WriteString("skin", ns.Skin);
                    if (!ns.Loop) w.WriteBoolean("loop", false);
                    Num(w, "x", ns.X, 0); Num(w, "y", ns.Y, 0); Num(w, "rotation", ns.Rotation, 0);
                    Num(w, "scaleX", ns.ScaleX, 1); Num(w, "scaleY", ns.ScaleY, 1);
                    if (ns.Machine != null) w.WriteString("machine", ns.Machine);
                    if (ns.Model != null) w.WriteString("model", ns.Model);
                    Num(w, "stepX", ns.StepX, 0); Num(w, "stepY", ns.StepY, 0);
                    break;
                case MeshAttachment m:
                    if (m.ParentMesh != null)
                    {
                        w.WriteString("type", "linkedmesh");
                        var (pskin, pslot, pname) = owners[m.ParentMesh];
                        w.WriteString("parent", pname);
                        if (pskin != "default") w.WriteString("skin", pskin);
                        if (pslot != slotName) w.WriteString("parentSlot", pslot);
                        if (!m.InheritDeform) w.WriteBoolean("inheritDeform", false);
                        if (m.Path != name) w.WriteString("path", m.Path);
                        if (!m.Color.Equals(Rgba.White)) w.WriteString("color", m.Color.ToHex());
                        WriteSequence(w, m.Sequence);
                        break;
                    }
                    w.WriteString("type", "mesh");
                    if (m.Path != name) w.WriteString("path", m.Path);
                    if (!m.Color.Equals(Rgba.White)) w.WriteString("color", m.Color.ToHex());
                    Num(w, "width", m.Width, 0); Num(w, "height", m.Height, 0);
                    w.WriteStartArray("uvs"); foreach (var v in m.RegionUvs) w.WriteNumberValue(v); w.WriteEndArray();
                    w.WriteStartArray("triangles"); foreach (var t in m.Triangles) w.WriteNumberValue(t); w.WriteEndArray();
                    w.WriteStartArray("vertices");
                    if (m.Bones == null) foreach (var v in m.Vertices) w.WriteNumberValue(v);
                    else
                    {
                        int bi = 0, fi = 0;
                        for (int v = 0; v < m.VertexCount; v++)
                        {
                            int n = m.Bones[bi++];
                            w.WriteNumberValue(n);
                            for (int k = 0; k < n; k++)
                            {
                                w.WriteNumberValue(m.Bones[bi++]);
                                w.WriteNumberValue(m.Vertices[fi++]); w.WriteNumberValue(m.Vertices[fi++]); w.WriteNumberValue(m.Vertices[fi++]);
                            }
                        }
                    }
                    w.WriteEndArray();
                    if (m.HullLength != m.VertexCount) w.WriteNumber("hull", m.HullLength);
                    if (m.Edges != null) { w.WriteStartArray("edges"); foreach (var v in m.Edges) w.WriteNumberValue(v); w.WriteEndArray(); }
                    WriteSequence(w, m.Sequence);
                    break;
                default:
                    throw new NotSupportedException("cannot write attachment type " + a.GetType().Name);
            }
            w.WriteEndObject();
        }

        static void WriteSequence(Utf8JsonWriter w, Sequence? seq)
        {
            if (seq == null) return;
            w.WriteStartObject("sequence");
            w.WriteNumber("count", seq.Regions.Length);
            w.WriteNumber("start", seq.Start);
            if (seq.Digits != 0) w.WriteNumber("digits", seq.Digits);
            if (seq.SetupIndex != 0) w.WriteNumber("setup", seq.SetupIndex);
            w.WriteEndObject();
        }

        /// <summary>Where each attachment lives: skin name, slot name, placeholder.</summary>
        static Dictionary<Attachment, (string skin, string slot, string name)> Owners(SkeletonData data)
        {
            var d = new Dictionary<Attachment, (string, string, string)>(ReferenceEqualityComparer.Instance);
            foreach (var skin in data.Skins)
                foreach (var (slot, name, a) in skin.Entries())
                    d.TryAdd(a, (skin.Name, data.Slots[slot].Name, name));
            return d;
        }

        static void WriteAnimation(Utf8JsonWriter w, AnimationData a, SkeletonData data,
                                   Dictionary<Attachment, (string skin, string slot, string name)> owners)
        {
            w.WriteStartObject();
            w.WriteString("name", a.Name);
            float lastKey = 0;
            foreach (var t in a.Timelines) lastKey = MathF.Max(lastKey, t.Duration);
            if (a.Duration > lastKey) w.WriteNumber("duration", a.Duration);

            var boneTls = new SortedDictionary<int, List<Timeline>>();
            var slotTls = new SortedDictionary<int, List<Timeline>>();
            DrawOrderTimeline? dot = null; EventTimeline? evt = null; PhysicsResetTimeline? allReset = null;
            var conTls = new SortedDictionary<int, List<Timeline>>();
            var nestedTls = new List<NestedTimeline>();
            var groupTls = new List<DrawOrderGroupTimeline>();
            var soloTls = new List<SoloTimeline>();
            var deforms = new List<DeformTimeline>(); var seqs = new List<SequenceTimeline>();
            var shapeTls = new List<Timeline>();
            var textTls = new List<Timeline>();
            var scriptTls = new List<ScriptSettingTimeline>();
            foreach (var t in a.Timelines)
            {
                switch (t)
                {
                    case BoneTimeline bt: Add(boneTls, bt.BoneIndex, t); break;
                    case InheritTimeline it: Add(boneTls, it.BoneIndex, t); break;
                    case SlotColorTimeline ct: Add(slotTls, ct.SlotIndex, t); break;
                    case AttachmentTimeline at: Add(slotTls, at.SlotIndex, t); break;
                    case DrawOrderTimeline d: dot = d; break;
                    case DeformTimeline df: deforms.Add(df); break;
                    case SequenceTimeline sq: seqs.Add(sq); break;
                    case ShapeTimeline or ShapePathTimeline: shapeTls.Add(t); break;
                    case TextTimeline: textTls.Add(t); break;
                    case EventTimeline e: evt = e; break;
                    case ConstraintTimeline cv: Add(conTls, cv.ConstraintIndex, t); break;
                    case ScriptSettingTimeline sst: scriptTls.Add(sst); break;
                    case PhysicsResetTimeline pr when pr.ConstraintIndex < 0: allReset = pr; break;
                    case NestedTimeline nt: nestedTls.Add(nt); break;
                    case DrawOrderGroupTimeline gt: groupTls.Add(gt); break;
                    case SoloTimeline st: soloTls.Add(st); break;
                    case PhysicsResetTimeline pr: Add(conTls, pr.ConstraintIndex, t); break;
                }
            }

            if (boneTls.Count > 0)
            {
                w.WriteStartObject("bones");
                foreach (var kv in boneTls)
                {
                    w.WriteStartObject(data.Bones[kv.Key].Name);
                    foreach (var t in kv.Value)
                    {
                        if (t is InheritTimeline it)
                        {
                            w.WriteStartArray("inherit");
                            for (int k = 0; k < it.KeyCount; k++)
                            {
                                byte f = it.Flags[k];
                                w.WriteStartObject();
                                w.WriteNumber("time", it.Times[k]);
                                w.WriteBoolean("translation", (f & 1) != 0); w.WriteBoolean("rotation", (f & 2) != 0);
                                w.WriteBoolean("scale", (f & 4) != 0); w.WriteBoolean("reflection", (f & 8) != 0);
                                w.WriteEndObject();
                            }
                            w.WriteEndArray();
                            continue;
                        }
                        var bt = (BoneTimeline)t;
                        string pname = bt.Property switch
                        {
                            BoneProperty.Rotate => "rotate", BoneProperty.Translate => "translate", BoneProperty.TranslateX => "translateX",
                            BoneProperty.TranslateY => "translateY", BoneProperty.Scale => "scale", BoneProperty.ScaleX => "scaleX",
                            BoneProperty.ScaleY => "scaleY", BoneProperty.Shear => "shear", BoneProperty.ShearX => "shearX", _ => "shearY",
                        };
                        w.WriteStartArray(pname);
                        for (int k = 0; k < bt.KeyCount; k++)
                        {
                            w.WriteStartObject();
                            w.WriteNumber("time", bt.Times[k]);
                            if (bt.Channels == 2) { w.WriteNumber("x", bt.Values[k * 2]); w.WriteNumber("y", bt.Values[k * 2 + 1]); }
                            else w.WriteNumber("value", bt.Values[k]);
                            WriteCurve(w, bt, k);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }

            if (slotTls.Count > 0)
            {
                w.WriteStartObject("slots");
                foreach (var kv in slotTls)
                {
                    w.WriteStartObject(data.Slots[kv.Key].Name);
                    foreach (var t in kv.Value)
                    {
                        if (t is AttachmentTimeline at)
                        {
                            w.WriteStartArray("attachment");
                            for (int k = 0; k < at.KeyCount; k++)
                            {
                                w.WriteStartObject();
                                w.WriteNumber("time", at.Times[k]);
                                if (at.Names[k] != null) w.WriteString("name", at.Names[k]); else w.WriteNull("name");
                                w.WriteEndObject();
                            }
                            w.WriteEndArray();
                            continue;
                        }
                        var ct = (SlotColorTimeline)t;
                        string tname = ct.Kind switch
                        {
                            ColorChannels.Rgba => "rgba", ColorChannels.Rgb => "rgb", ColorChannels.Alpha => "alpha",
                            ColorChannels.RgbaDark => "rgba2", _ => "rgb2",
                        };
                        w.WriteStartArray(tname);
                        for (int k = 0; k < ct.KeyCount; k++)
                        {
                            w.WriteStartObject();
                            w.WriteNumber("time", ct.Times[k]);
                            var v = ct.Values.AsSpan(k * ct.Channels, ct.Channels);
                            switch (ct.Kind)
                            {
                                case ColorChannels.Alpha: w.WriteNumber("value", v[0]); break;
                                case ColorChannels.Rgb: w.WriteString("color", new Rgba(v[0], v[1], v[2]).ToHex()); break;
                                case ColorChannels.Rgba: w.WriteString("color", new Rgba(v[0], v[1], v[2], v[3]).ToHex()); break;
                                case ColorChannels.RgbaDark:
                                    w.WriteString("light", new Rgba(v[0], v[1], v[2], v[3]).ToHex());
                                    w.WriteString("dark", new Rgba(v[4], v[5], v[6]).ToHex()); break;
                                default:
                                    w.WriteString("light", new Rgba(v[0], v[1], v[2]).ToHex());
                                    w.WriteString("dark", new Rgba(v[3], v[4], v[5]).ToHex()); break;
                            }
                            WriteCurve(w, ct, k);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }

            WriteBySkin(w, "deform", deforms, t => t.Attachment, owners, (w2, t) =>
            {
                var dt = (DeformTimeline)t;
                for (int k = 0; k < dt.KeyCount; k++)
                {
                    w2.WriteStartObject();
                    w2.WriteNumber("time", dt.Times[k]);
                    var o = dt.Offsets[k];
                    if (o != null) { w2.WriteStartArray("offsets"); foreach (var v in o) w2.WriteNumberValue(v); w2.WriteEndArray(); }
                    if (k < dt.KeyCount - 1)
                    {
                        if (dt.Progress.Curves[k] == CurveType.Stepped) w2.WriteString("curve", "stepped");
                        else if (dt.Progress.TryGetBezier(k, 0, out var t1, out var v1, out var t2, out var v2))
                        {
                            w2.WriteStartArray("curve");
                            w2.WriteNumberValue(t1); w2.WriteNumberValue(v1 - k); w2.WriteNumberValue(t2); w2.WriteNumberValue(v2 - k);
                            w2.WriteEndArray();
                        }
                    }
                    w2.WriteEndObject();
                }
            });
            WriteBySkin(w, "sequence", seqs, t => t.Attachment, owners, (w2, t) =>
            {
                var st = (SequenceTimeline)t;
                for (int k = 0; k < st.KeyCount; k++)
                {
                    w2.WriteStartObject();
                    w2.WriteNumber("time", st.Times[k]);
                    if (st.Modes[k] != SequenceMode.Hold) w2.WriteString("mode", st.Modes[k].ToString().ToLowerInvariant());
                    if (st.Indices[k] != 0) w2.WriteNumber("index", st.Indices[k]);
                    w2.WriteNumber("delay", st.Delays[k]);
                    w2.WriteEndObject();
                }
            });
            WriteShapeKeys(w, shapeTls, owners);
            WriteTextKeys(w, textTls, owners);

            if (dot != null)
            {
                w.WriteStartArray("drawOrder");
                for (int k = 0; k < dot.KeyCount; k++)
                {
                    w.WriteStartObject();
                    w.WriteNumber("time", dot.Times[k]);
                    var order = dot.Orders[k];
                    if (order == null) w.WriteNull("order");
                    else
                    {
                        w.WriteStartArray("order");
                        foreach (int i in order) w.WriteStringValue(data.Slots[i].Name);
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            if (conTls.Count > 0)
            {
                w.WriteStartObject("constraints");
                foreach (var kv in conTls)
                {
                    w.WriteStartObject(data.Constraints[kv.Key].Name);
                    foreach (var t in kv.Value)
                    {
                        if (t is PhysicsResetTimeline pr) { WriteResetKeys(w, "reset", pr); continue; }
                        var cv = (ConstraintTimeline)t;
                        w.WriteStartArray(ConstraintValues.Name(cv.Value));
                        for (int k = 0; k < cv.KeyCount; k++)
                        {
                            w.WriteStartObject();
                            w.WriteNumber("time", cv.Times[k]);
                            w.WriteNumber("value", cv.Values[k]);
                            WriteCurve(w, cv, k);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            if (allReset != null) WriteResetKeys(w, "physicsReset", allReset);
            WriteScriptKeys(w, scriptTls);

            if (groupTls.Count > 0)
            {
                w.WriteStartArray("drawOrderGroups");
                foreach (var gt in groupTls)
                {
                    w.WriteStartObject();
                    w.WriteStartArray("slots"); foreach (int i in gt.Group) w.WriteStringValue(data.Slots[i].Name); w.WriteEndArray();
                    w.WriteStartArray("keys");
                    for (int k = 0; k < gt.KeyCount; k++)
                    {
                        w.WriteStartObject(); w.WriteNumber("time", gt.Times[k]);
                        if (gt.Orders[k] is { } order) { w.WriteStartArray("order"); foreach (int i in order) w.WriteStringValue(data.Slots[i].Name); w.WriteEndArray(); }
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            if (soloTls.Count > 0)
            {
                w.WriteStartObject("solos");
                foreach (var st in soloTls)
                {
                    w.WriteStartArray(data.Solos[st.SoloIndex].Name);
                    for (int k = 0; k < st.KeyCount; k++) { w.WriteStartObject(); w.WriteNumber("time", st.Times[k]); w.WriteNumber("active", st.Values[k]); w.WriteEndObject(); }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }

            if (nestedTls.Count > 0)
            {
                w.WriteStartObject("nested");
                foreach (var nt in nestedTls)
                {
                    w.WriteStartArray(data.Slots[nt.SlotIndex].Name);
                    for (int k = 0; k < nt.KeyCount; k++)
                    {
                        var key = nt.Keys[k];
                        w.WriteStartObject();
                        w.WriteNumber("time", nt.Times[k]);
                        w.WriteString("action", key.Action switch { NestedAction.Stop => "stop", NestedAction.Seek => "seek", _ => "play" });
                        if (key.Animation != null) w.WriteString("animation", key.Animation);
                        if (!key.Loop) w.WriteBoolean("loop", false);
                        if (key.Time != 0) w.WriteNumber("at", key.Time);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }

            if (evt != null)
            {
                w.WriteStartArray("events");
                for (int k = 0; k < evt.KeyCount; k++)
                {
                    var e = evt.Events[k];
                    w.WriteStartObject();
                    w.WriteNumber("time", e.Time);
                    w.WriteString("name", e.Data.Name);
                    if (e.Int != e.Data.Int) w.WriteNumber("int", e.Int);
                    if (e.Float != e.Data.Float) w.WriteNumber("float", e.Float);
                    if (e.String != e.Data.String && e.String != null) w.WriteString("string", e.String);
                    if (e.Volume != e.Data.Volume) w.WriteNumber("volume", e.Volume);
                    if (e.Balance != e.Data.Balance) w.WriteNumber("balance", e.Balance);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }

            w.WriteEndObject();
        }

        static void WriteResetKeys(Utf8JsonWriter w, string name, PhysicsResetTimeline t)
        {
            w.WriteStartArray(name);
            foreach (var time in t.Times) { w.WriteStartObject(); w.WriteNumber("time", time); w.WriteEndObject(); }
            w.WriteEndArray();
        }

        static void WriteCurve(Utf8JsonWriter w, CurveTimeline t, int k)
        {
            if (k >= t.KeyCount - 1) return;
            switch (t.Curves[k])
            {
                case CurveType.Stepped: case CurveType.EaseIn: case CurveType.EaseOut: case CurveType.EaseInOut:
                case CurveType.ElasticIn: case CurveType.ElasticOut: case CurveType.ElasticInOut:
                    w.WriteString("curve", Curves.Name(t.Curves[k])); break;
                case CurveType.Script:
                    w.WriteString("curve", "script:" + (t.ScriptCurveName(k) ?? "")); break;
                case CurveType.Bezier:
                    w.WriteStartArray("curve");
                    for (int ch = 0; ch < t.Channels; ch++)
                    {
                        if (!t.TryGetBezier(k, ch, out var t1, out var v1, out var t2, out var v2))
                        {
                            // A channel left linear: handles on the straight line give the same curve.
                            float ta = t.Times[k], tb = t.Times[k + 1];
                            float va = t.Values[k * t.Channels + ch], vb = t.Values[(k + 1) * t.Channels + ch];
                            t1 = ta + (tb - ta) / 3; v1 = va + (vb - va) / 3; t2 = ta + 2 * (tb - ta) / 3; v2 = va + 2 * (vb - va) / 3;
                        }
                        w.WriteNumberValue(t1); w.WriteNumberValue(v1); w.WriteNumberValue(t2); w.WriteNumberValue(v2);
                    }
                    w.WriteEndArray();
                    break;
            }
        }

        static void WriteBySkin<T>(Utf8JsonWriter w, string section, List<T> timelines, Func<T, Attachment> attachment,
                                   Dictionary<Attachment, (string skin, string slot, string name)> owners,
                                   Action<Utf8JsonWriter, Timeline> keys) where T : Timeline
        {
            if (timelines.Count == 0) return;
            var tree = new SortedDictionary<string, SortedDictionary<string, SortedDictionary<string, Timeline>>>(StringComparer.Ordinal);
            foreach (var t in timelines)
            {
                if (!owners.TryGetValue(attachment(t), out var o)) throw new InvalidDataException("a timeline names an attachment that is in no skin");
                if (!tree.TryGetValue(o.skin, out var bySlot)) tree[o.skin] = bySlot = new(StringComparer.Ordinal);
                if (!bySlot.TryGetValue(o.slot, out var byName)) bySlot[o.slot] = byName = new(StringComparer.Ordinal);
                byName[o.name] = t;
            }
            w.WriteStartObject(section);
            foreach (var sk in tree)
            {
                w.WriteStartObject(sk.Key);
                foreach (var sl in sk.Value)
                {
                    w.WriteStartObject(sl.Key);
                    foreach (var at in sl.Value) { w.WriteStartArray(at.Key); keys(w, at.Value); w.WriteEndArray(); }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            w.WriteEndObject();
        }

        static void Add(SortedDictionary<int, List<Timeline>> d, int key, Timeline t)
        {
            if (!d.TryGetValue(key, out var list)) d[key] = list = new();
            list.Add(t);
        }

        // ── Helpers ──────────────────────────────────────────────────────────────────────────────────────

        static void Num(Utf8JsonWriter w, string name, float v, float def) { if (v != def) w.WriteNumber(name, v); }

        static string? Str(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        static float Float(JsonElement e, string name, float def) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : def;

        static int Int(JsonElement e, string name, int def) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : def;

        static bool Bool(JsonElement e, string name, bool def) =>
            e.TryGetProperty(name, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False) ? v.GetBoolean() : def;

        static Rgba Color(JsonElement e, string name, Rgba def)
        {
            var s = Str(e, name);
            return s == null ? def : Rgba.FromHex(s);
        }

        static SequenceMode ParseSequenceMode(string? s) => s switch
        {
            null or "hold" => SequenceMode.Hold, "once" => SequenceMode.Once, "loop" => SequenceMode.Loop,
            "pingpong" => SequenceMode.PingPong, "oncereverse" => SequenceMode.OnceReverse,
            "loopreverse" => SequenceMode.LoopReverse, "pingpongreverse" => SequenceMode.PingPongReverse,
            _ => throw new InvalidDataException("unknown sequence mode " + s),
        };

        /// <summary>The blend modes' names in the file, in <see cref="SlotBlend"/> order.</summary>
        public static readonly string[] BlendNames =
        {
            "normal", "additive", "multiply", "screen", "overlay", "darken", "lighten", "colorDodge", "colorBurn", "hardLight",
            "softLight", "difference", "exclusion", "hue", "saturation", "color", "luminosity",
        };

        static SlotBlend ParseBlend(string? s)
        {
            if (s == null) return SlotBlend.Normal;
            for (int i = 0; i < BlendNames.Length; i++) if (string.Equals(BlendNames[i], s, StringComparison.OrdinalIgnoreCase)) return (SlotBlend)i;
            throw new InvalidDataException("unknown blend mode " + s);
        }
    }
}
