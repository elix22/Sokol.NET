// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_issues.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Issues;

public unsafe class Crash : Sample
{
    public Crash(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 15.0f, V3(0.0f, 2.0f, 0.0f));
        }

        b3BodyId groundId;
        {
            b3BodyDef groundDef = b3DefaultBodyDef();
            groundDef.position = V3(0.0f, -1.0f, 0.0f);
            groundId = b3CreateBody(m_worldId, in groundDef);

            b3ShapeDef groundShapeDef = b3DefaultShapeDef();
            m_gridMesh = b3CreateGridMesh(20, 20, 2, 0, true);
            b3CreateMeshShape(groundId, in groundShapeDef, in *m_gridMesh, b3Vec3_one);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(2.0f, 4.0f, 0.0f);
        m_bodyId1 = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        b3CreateHullShape(m_bodyId1, in shapeDef, in box._base);

        bodyDef.position = V3(-2.0f, 4.0f, 0.0f);
        m_bodyId2 = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(m_bodyId2, in shapeDef, in box._base);
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_gridMesh);
        base.Dispose();
    }

    public override bool DrawControls()
    {
        if (UI.Button("Add Joint"))
        {
            b3WeldJointDef jointDef = b3DefaultWeldJointDef();
            jointDef._base.bodyIdA = m_bodyId1;
            jointDef._base.bodyIdB = m_bodyId2;
            b3CreateWeldJoint(m_worldId, in jointDef);
        }

        return true;
    }

    public b3BodyId m_bodyId1;
    public b3BodyId m_bodyId2;
    public b3MeshData* m_gridMesh;
}

public unsafe class MultiplePrismatic : Sample
{
    public MultiplePrismatic(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 0.0f, 25.0f, V3(0.0f, 5.0f, 0.0f));
        }

        b3BodyId groundId;
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            groundId = b3CreateBody(m_worldId, in bodyDef);
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        b3PrismaticJointDef jointDef = b3DefaultPrismaticJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.localFrameA.p = V3(0.0f, 0.0f, 0.0f);
        jointDef._base.localFrameB.p = V3(0.0f, -0.6f, 0.0f);
        jointDef._base.drawScale = 2.0f;
        jointDef._base.constraintHertz = 240.0f;
        jointDef.lowerTranslation = -6.0f;
        jointDef.upperTranslation = 6.0f;
        jointDef.enableLimit = true;

        for (int i = 0; i < 6; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 0.6f + 1.2f * i, 0.0f);
            bodyDef.type = b3_dynamicBody;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);

            jointDef._base.bodyIdB = bodyId;
            b3CreatePrismaticJoint(m_worldId, in jointDef);

            jointDef._base.bodyIdA = bodyId;
            jointDef._base.localFrameA.p = V3(0.0f, 0.6f, 0.0f);
        }

        // huge mouse force
        m_mouseForceScale = 1000000.0f;
    }
}

// Inline point sets are scaled from centimeters. A null point array is a file in data/hulls.
struct HullSource
{
    public string name;
    public b3Vec3[]? points;
    public int count;
    public float scale;
}

static unsafe class IssueData
{
    // C double literals converted to float, as the C aggregate initializers do
    public static b3Vec3 V3d(double x, double y, double z) => V3((float)x, (float)y, (float)z);

    // bad hull SM_Waterfall_MED_Wide_01
    public static readonly b3Vec3[] waterfallPoints =
    {
        V3d(0.100183107, -498.925385, -1275.39966), V3d(0.100183107, -498.925415, 0.125000000),
        V3d(0.100183107, 486.343750, 0.125000000),  V3d(0.100183107, 486.343719, -1275.39966),
        V3d(-395.117462, 486.343781, -1462.43750),  V3d(-395.117462, 486.343750, -96.7426758),
        V3d(-395.117462, -498.925415, -96.7424469), V3d(-395.117462, -498.925446, -1462.52612),
        V3d(-186.979691, 486.294891, -1462.47949),  V3d(-298.250000, 486.294891, 0.125000000),
        V3d(-395.121216, 486.294891, -1462.52612),  V3d(-186.984360, -498.913361, -1462.48413),
        V3d(-298.250000, -498.913361, 0.125000000),
    };

    public static readonly b3Vec3[] quadPoints =
    {
        V3d(100.000000, -142.292389, 130.826111),  V3d(99.5354385, -71.3011093, 130.826111),
        V3d(99.5930862, -80.1112213, -100.000000), V3d(100.000000, -142.292389, -100.000000),
        V3d(99.5930862, -80.1112213, 130.826111),
    };

    public static readonly b3Vec3[] thinBoxPoints =
    {
        V3d(-11.3861933, -24.2451687, -12.0037909), V3d(-11.3889809, -24.2466526, -11.9013014),
        V3d(-11.3804407, -24.3151531, -12.0046492), V3d(-11.3832273, -24.3166409, -11.9021587),
        V3d(-14.4396200, -24.3636723, -12.1324549), V3d(-14.4432650, -24.3655701, -12.0299988),
        V3d(-14.4356947, -24.4337788, -12.1336164), V3d(-14.4393377, -24.4356804, -12.0311594),
    };

    public static readonly HullSource[] hullSources =
    {
        new HullSource { name = "waterfall", points = waterfallPoints, count = waterfallPoints.Length, scale = 0.01f },
        new HullSource { name = "quad", points = quadPoints, count = quadPoints.Length, scale = 0.01f },
        new HullSource { name = "thin box", points = thinBoxPoints, count = thinBoxPoints.Length, scale = 0.01f },
        new HullSource { name = "axe.txt", points = null, count = 0, scale = 1.0f },
    };

    public static readonly int hullSourceCount = hullSources.Length;

    public static readonly string[] hullSourceNames = BuildNames();

    static string[] BuildNames()
    {
        string[] names = new string[hullSources.Length];
        for (int i = 0; i < hullSources.Length; ++i)
        {
            names[i] = hullSources[i].name;
        }
        return names;
    }

    static bool IsSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\v' || c == '\f' || c == '\r';

    static bool IsDigit(char c) => c >= '0' && c <= '9';

    static int HexValue(char c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }

    static bool MatchNoCase(char[] text, int pos, string word)
    {
        for (int i = 0; i < word.Length; ++i)
        {
            char c = text[pos + i];
            if (c == '\0' || char.ToLowerInvariant(c) != word[i])
            {
                return false;
            }
        }
        return true;
    }

    // strtof: leading space, sign, decimal or hex digits with an optional exponent, inf and nan.
    // stop == start when no number was read. The text is '\0' terminated.
    static float StrToF(char[] text, int start, out int stop)
    {
        int p = start;
        while (IsSpace(text[p]))
        {
            ++p;
        }

        bool negative = false;
        if (text[p] == '+' || text[p] == '-')
        {
            negative = text[p] == '-';
            ++p;
        }

        if (MatchNoCase(text, p, "inf"))
        {
            p += MatchNoCase(text, p, "infinity") ? 8 : 3;
            stop = p;
            return negative ? float.NegativeInfinity : float.PositiveInfinity;
        }

        if (MatchNoCase(text, p, "nan"))
        {
            stop = p + 3;
            return float.NaN;
        }

        if (text[p] == '0' && (text[p + 1] == 'x' || text[p + 1] == 'X') &&
            (HexValue(text[p + 2]) >= 0 || (text[p + 2] == '.' && HexValue(text[p + 3]) >= 0)))
        {
            p += 2;
            double mantissa = 0.0;
            int exponent = 0;
            while (HexValue(text[p]) >= 0)
            {
                mantissa = mantissa * 16.0 + HexValue(text[p]);
                ++p;
            }
            if (text[p] == '.')
            {
                ++p;
                while (HexValue(text[p]) >= 0)
                {
                    mantissa = mantissa * 16.0 + HexValue(text[p]);
                    exponent -= 4;
                    ++p;
                }
            }
            if ((text[p] == 'p' || text[p] == 'P') &&
                (IsDigit(text[p + 1]) || ((text[p + 1] == '+' || text[p + 1] == '-') && IsDigit(text[p + 2]))))
            {
                ++p;
                bool expNegative = text[p] == '-';
                if (text[p] == '+' || text[p] == '-')
                {
                    ++p;
                }
                int e = 0;
                while (IsDigit(text[p]))
                {
                    e = Math.Min(e * 10 + (text[p] - '0'), 100000);
                    ++p;
                }
                exponent += expNegative ? -e : e;
            }
            stop = p;
            float hexValue = (float)(mantissa * Math.Pow(2.0, exponent));
            return negative ? -hexValue : hexValue;
        }

        int numberStart = p;
        int digits = 0;
        while (IsDigit(text[p]))
        {
            ++p;
            ++digits;
        }
        if (text[p] == '.')
        {
            ++p;
            while (IsDigit(text[p]))
            {
                ++p;
                ++digits;
            }
        }

        if (digits == 0)
        {
            stop = start;
            return 0.0f;
        }

        if ((text[p] == 'e' || text[p] == 'E') &&
            (IsDigit(text[p + 1]) || ((text[p + 1] == '+' || text[p + 1] == '-') && IsDigit(text[p + 2]))))
        {
            p += 2;
            while (IsDigit(text[p]))
            {
                ++p;
            }
        }

        stop = p;
        float value = float.Parse(new string(text, numberStart, p - numberStart), System.Globalization.NumberStyles.Float,
                                  System.Globalization.CultureInfo.InvariantCulture);
        return negative ? -value : value;
    }

    // Reads x, y, z triples separated by commas or whitespace. A C source repro is
    // also accepted: only the first initializer list is parsed, so counts and other
    // numbers in the surrounding code are ignored.
    public static bool LoadHullPoints(string path, List<b3Vec3> points)
    {
        points.Clear();

        byte[] bytes;
        try
        {
            bytes = AssetFiles.ReadAllBytes(path);
        }
        catch (Exception)
        {
            SLog.Error(CFormat.Format("Failed to open '%s'", path), "box3d");
            return false;
        }

        int readCount = bytes.Length;
        char[] text = new char[readCount + 4];
        for (int i = 0; i < readCount; ++i)
        {
            text[i] = (char)bytes[i];
        }
        text[readCount] = '\0';

        int begin = 0;
        int end = begin + readCount;
        for (int c = begin; text[c] != '\0'; ++c)
        {
            if (text[c] != '{')
            {
                continue;
            }

            int prev = c - 1;
            while (prev >= begin && IsSpace(text[prev]))
            {
                --prev;
            }

            if (prev < begin || text[prev] != '=')
            {
                continue;
            }

            begin = c + 1;
            int depth = 1;
            for (end = begin; text[end] != '\0'; ++end)
            {
                if (text[end] == '{')
                {
                    depth += 1;
                }
                else if (text[end] == '}' && --depth == 0)
                {
                    break;
                }
            }

            break;
        }

        text[end] = '\0';

        List<float> values = new List<float>();
        int cursor = begin;
        while (text[cursor] != '\0')
        {
            float value = StrToF(text, cursor, out int stop);
            if (stop == cursor)
            {
                cursor += 1;
                continue;
            }

            values.Add(value);
            cursor = stop;
        }

        if (values.Count % 3 != 0)
        {
            SLog.Error(CFormat.Format("'%s' has %d values, not a multiple of 3", path, values.Count), "box3d");
        }

        int count = values.Count / 3;
        for (int i = 0; i < count; ++i)
        {
            points.Add(V3(values[3 * i], values[3 * i + 1], values[3 * i + 2]));
        }

        return count > 0;
    }
}

public unsafe class HullCrash : Sample
{
    public HullCrash(SampleContext context) : base(context)
    {
        m_hull = null;
        m_sourceIndex = 3;
        m_maxVertexCount = B3_MAX_HULL_VERTICES;

        LoadPoints();
        CreateHull();

        if (m_context.restart == false)
        {
            FrameView();
        }
    }

    public override void Dispose()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
        }
        base.Dispose();
    }

    public void LoadPoints()
    {
        HullSource source = IssueData.hullSources[m_sourceIndex];
        if (source.points != null)
        {
            m_points.Clear();
            for (int i = 0; i < source.count; ++i)
            {
                m_points.Add(source.points[i]);
            }
        }
        else
        {
            string path = CFormat.Format("data/hulls/%s", source.name);
            IssueData.LoadHullPoints(path, m_points);
        }

        Span<b3Vec3> points = CollectionsMarshal.AsSpan(m_points);
        for (int i = 0; i < points.Length; ++i)
        {
            points[i] = source.scale * points[i];
        }

        // The reported failure used the point count as the limit
        m_maxVertexCount = b3ClampInt(m_points.Count, 4, B3_MAX_HULL_VERTICES);
    }

    public void CreateHull()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }

        int count = m_points.Count;
        if (count >= 4)
        {
            Span<b3Vec3> points = CollectionsMarshal.AsSpan(m_points);
            m_hull = b3CreateHull(in points[0], count, m_maxVertexCount);
        }
    }

    public void FrameView()
    {
        if (m_points.Count == 0)
        {
            return;
        }

        b3AABB bounds = b3MakeAABB(CollectionsMarshal.AsSpan(m_points), m_points.Count, 0.0f);
        float radius = b3Length(b3AABB_Extents(bounds));
        m_camera.SetView(0.0f, 15.0f, b3MaxFloat(3.0f * radius, 1.0f), b3ToPos(b3AABB_Center(bounds)));
    }

    public override bool DrawControls()
    {
        DrawTextLine("points = %d", m_points.Count);

        if (m_hull != null)
        {
            DrawTextLine("hull: vertices = %d, edges = %d, faces = %d", m_hull->vertexCount, m_hull->edgeCount / 2,
                         m_hull->faceCount);
        }
        else
        {
            DrawTextLine("hull creation failed");
        }

        // C: BeginCombo + Selectable list
        int sourceIndex = m_sourceIndex;
        if (UI.Combo("Source", ref sourceIndex, IssueData.hullSourceNames, IssueData.hullSourceCount))
        {
            m_sourceIndex = sourceIndex;
            LoadPoints();
            CreateHull();
            FrameView();
        }

        if (UI.SliderInt("Max Vertices", ref m_maxVertexCount, 4, B3_MAX_HULL_VERTICES))
        {
            CreateHull();
        }

        return true;
    }

    public override void Render()
    {
        if (m_hull != null)
        {
            DrawHull(b3WorldTransform_identity, in *m_hull, MakeColor(b3_colorYellow));
        }
        else
        {
            foreach (b3Vec3 point in m_points)
            {
                DrawPoint(b3ToPos(point), 5.0f, MakeColor(b3_colorWhite));
            }
        }

        DrawAxes(b3WorldTransform_identity, 1.0f);

        base.Render();
    }

    public List<b3Vec3> m_points = new List<b3Vec3>();
    public b3HullData* m_hull;
    public int m_sourceIndex;
    public int m_maxVertexCount;
}

// Issue #225: hull of random points in a thin slab used to hang. Thin input may now fail and return null.
public unsafe class ThinSlabHull : Sample
{
    public ThinSlabHull(SampleContext context) : base(context)
    {
        m_hull = null;
        m_pointSet = 0;
        m_thickness = 0.05f;
        m_maxVertexCount = 32;

        CreateHull();

        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 20.0f, b3Pos_zero);
        }
    }

    public override void Dispose()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
        }
        base.Dispose();
    }

    static float SlabRandom(ref uint state)
    {
        state = unchecked(state * 1664525u + 1013904223u);
        return (float)(state >> 8) / 16777216.0f;
    }

    public void CreateHull()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }

        // Point set zero is the one from the issue
        uint state = 12345u + (uint)m_pointSet;
        for (int i = 0; i < m_pointCount; ++i)
        {
            m_points[i].x = SlabRandom(ref state) * 10.0f - 5.0f;
            m_points[i].y = (SlabRandom(ref state) - 0.5f) * m_thickness;
            m_points[i].z = SlabRandom(ref state) * 10.0f - 5.0f;
        }

        m_hull = b3CreateHull(in m_points[0], m_pointCount, m_maxVertexCount);
    }

    public override bool DrawControls()
    {
        if (m_hull != null)
        {
            DrawTextLine("hull: vertices = %d, edges = %d, faces = %d", m_hull->vertexCount, m_hull->edgeCount / 2,
                         m_hull->faceCount);
        }
        else
        {
            DrawTextLine("hull creation failed");
        }

        if (UI.SliderInt("Point Set", ref m_pointSet, 0, 99))
        {
            CreateHull();
        }

        // C: ImGuiSliderFlags_Logarithmic | ImGuiSliderFlags_AlwaysClamp (flags dropped by the facade)
        float thicknessCm = 100.0f * m_thickness;
        if (UI.SliderFloat("Thickness", ref thicknessCm, 0.01f, 100.0f, "%.2f cm"))
        {
            m_thickness = 0.01f * thicknessCm;
            CreateHull();
        }

        if (UI.SliderInt("Max Vertices", ref m_maxVertexCount, 4, B3_MAX_HULL_VERTICES))
        {
            CreateHull();
        }

        return true;
    }

    public override void Render()
    {
        DrawGroundGrid(20);

        if (m_hull != null)
        {
            DrawHull(b3WorldTransform_identity, in *m_hull, MakeColor(b3_colorYellow));
        }

        b3HexColor pointColor = m_hull != null ? b3_colorWhite : b3_colorRed;
        for (int i = 0; i < m_pointCount; ++i)
        {
            DrawPoint(b3ToPos(m_points[i]), 5.0f, MakeColor(pointColor));
        }

        DrawAxes(b3WorldTransform_identity, 1.0f);

        base.Render();
    }

    public const int m_pointCount = 400;
    public b3Vec3[] m_points = new b3Vec3[m_pointCount];
    public b3HullData* m_hull;
    public int m_pointSet;
    public float m_thickness;
    public int m_maxVertexCount;
}

public unsafe class ConvexJitter : Sample
{
    public ConvexJitter(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 10.0f, V3(0.0f, 2.0f, 0.0f));
        }

        AddGroundBox(10.0f);

        float s = 0.01f;

        {
            b3Vec3 b = V3(-459.292877f, 217.398331f, 1.00115335f);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(s * b.x, s * b.z + 2.0f, s * b.y);
            bodyDef.rotation = Q(0.0f, -0.707106769f, 0.0f, 0.707106769f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();

            const int count = 16;
            b3Vec3* points = stackalloc b3Vec3[count];
            points[0] = IssueData.V3d(-44.8770714, -91.6598053, -1.92012548);
            points[1] = IssueData.V3d(-92.5001831, 51.0151291, 15.8006573);
            points[2] = IssueData.V3d(-91.0282211, -9.44371605, 15.6148796);
            points[3] = IssueData.V3d(90.2375641, 77.3870087, 15.9356089);
            points[4] = IssueData.V3d(-85.5353241, 91.3750992, -1.36629653);
            points[5] = IssueData.V3d(88.9092178, -87.2975464, -1.86754704);
            points[6] = IssueData.V3d(83.7932816, -89.8572235, 15.4168339);
            points[7] = IssueData.V3d(87.0243988, 88.9776535, -1.32423306);
            points[8] = IssueData.V3d(-91.6564941, -85.4949493, 15.3782759);
            points[9] = IssueData.V3d(-90.2922516, -87.2074127, -1.92012548);
            points[10] = IssueData.V3d(-87.2944870, 89.9510498, 15.9215889);
            points[11] = IssueData.V3d(79.2338104, 89.9690781, 15.9724140);
            points[12] = IssueData.V3d(-91.6744461, 81.0823212, -1.39959598);
            points[13] = IssueData.V3d(90.3452759, -76.4459610, 15.4588966);
            points[14] = IssueData.V3d(-87.4021912, -89.2263107, 15.3677588);
            points[15] = IssueData.V3d(76.3258057, 92.0059967, 1.82873762);

            for (int i = 0; i < count; ++i)
            {
                b3Vec3 p = points[i];
                points[i] = V3(s * p.x, s * p.z, s * p.y);
            }

            b3HullData* hull = b3CreateHull(in points[0], count, count);

            b3CreateHullShape(bodyId, in shapeDef, in *hull);
            b3DestroyHull(hull);
        }

        {
            b3Vec3 b = V3(-402.321838f, 157.310364f, 16.8169250f);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(s * b.x, s * b.z + 2.0f, s * b.y);
            bodyDef.rotation = Q(0.0f, -0.00152086187f, 0.0f, 0.999998868f);
            bodyDef.type = b3_dynamicBody;

            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.rollingResistance = 0.1f;

            const int count = 18;
            b3Vec3* points = stackalloc b3Vec3[count];
            points[0] = IssueData.V3d(29.5000000, 17.1488495, 0.175081104);
            points[1] = IssueData.V3d(29.5000000, -17.2990532, 0.125000000);
            points[2] = IssueData.V3d(29.4840164, -17.3057766, 24.0200863);
            points[3] = IssueData.V3d(29.4840164, 17.1648350, 24.1781254);
            points[4] = IssueData.V3d(-29.1345520, 17.5529804, 0.125000000);
            points[5] = IssueData.V3d(-29.1345520, 17.5529804, 23.7899799);
            points[6] = IssueData.V3d(-29.1441040, 16.9679585, 24.3750000);
            points[7] = IssueData.V3d(-29.1345520, -17.2990532, 24.3750000);
            points[8] = IssueData.V3d(-29.1345520, -17.2990532, 0.175081253);
            points[9] = IssueData.V3d(29.0720215, 17.5529785, 0.125000000);
            points[10] = IssueData.V3d(29.0859070, 17.5629406, 23.8120594);
            points[11] = IssueData.V3d(29.1401348, -17.2990532, 24.3750000);
            points[12] = IssueData.V3d(29.1123581, 16.9722290, 24.4027710);
            points[13] = IssueData.V3d(29.3944912, 17.2543602, 24.1206398);
            points[14] = IssueData.V3d(-29.1345520, -17.2990532, 24.0759430);
            points[15] = IssueData.V3d(-29.1345520, -16.9722252, 24.4027710);
            points[16] = IssueData.V3d(29.1123619, -16.9722271, 24.4027729);
            points[17] = IssueData.V3d(29.5000000, 17.3429642, 24.0000000);

            for (int i = 0; i < count; ++i)
            {
                b3Vec3 p = points[i];
                points[i] = V3(s * p.x, s * p.z, s * p.y);
            }

            b3HullData* hull = b3CreateHull(in points[0], count, count);

            b3CreateHullShape(bodyId, in shapeDef, in *hull);
            b3DestroyHull(hull);
        }
    }
}

public unsafe class SBoxMover : Sample
{
    public SBoxMover(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 12.0f, b3Pos_zero);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(-10.0f, 0.0f, -10.0f);
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            m_heightField = b3CreateGrid(40, 40, V3(0.5f, 1.0f, 0.5f), false);
            // m_heightField = b3CreateWave( 40, 40, {1.0f, 2.0f, 1.0f}, 0.02f, 0.04f, false );
            b3CreateHeightFieldShape(groundId, in shapeDef, in *m_heightField);

            m_gridMesh = b3CreateGridMesh(40, 40, 0.5f, 1, true);
            // b3CreateMeshShape( groundId, &shapeDef, m_gridMesh, b3Vec3_one );
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

            // m_boxMesh = b3CreateBoxMesh( { 0.0f, 1.0f, 0.0f }, { 1.0f, 1.0f, 1.0f }, true );
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            m_boxMesh = b3CreatePlatformMesh(V3(0.0f, 0.5f, 0.0f), 1.0f, 2.0f, 5.0f);
            b3Vec3 scale = b3Vec3_one;
            b3CreateMeshShape(groundId, in shapeDef, in *m_boxMesh, scale);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 3.5f, 0.0f);
            bodyDef.fixedRotation = true;
            bodyDef.enableContactRecycling = false;
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BoxHull box = b3MakeBoxHull(0.25f, 1.0f, 0.25f);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_boxMesh);
        b3DestroyHeightField(m_heightField);
        b3DestroyMesh(m_gridMesh);
        base.Dispose();
    }

    public override void Render()
    {
        base.Render();
        b3Transform transform = T(V3(0.0f, 1.1f, 0.0f), b3Quat_identity);
        DrawAxes(b3MakeWorldTransform(transform), 3.0f);
    }

    public b3MeshData* m_boxMesh;
    public b3HeightFieldData* m_heightField;
    public b3MeshData* m_gridMesh;
}

public unsafe class CapsuleMeshBug : Sample
{
    public CapsuleMeshBug(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(20.0f, 10.0f, 30.0f, V3(0.0f, 2.0f, 0.0f));
        }

        // --- Ground plane ---
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BoxHull ground = b3MakeBoxHull(50.0f, 0.1f, 50.0f);
            b3CreateHullShape(body, in shapeDef, in ground._base);
        }

        // --- Building mesh on top of ground ---
        m_building = CreateMeshData("data/meshes/building.obj", 1.0f, false, false, true, true);
        if (m_building != null)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(0.0f, 0.1f, 0.0f);
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateMeshShape(body, in shapeDef, in *m_building, b3Vec3_one);
        }

        // --- Locked capsule (same setup as player controller body) ---
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 4.0f, 10.0f);
            bodyDef.fixedRotation = true;
            bodyDef.enableSleep = false;
            bodyDef.enableContactRecycling = false;
            b3BodyId body = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.friction = 0.3f;
            shapeDef.baseMaterial.customColor = (uint)b3_colorMagenta;

            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, -0.5f, 0.0f), center2 = V3(0.0f, 0.5f, 0.0f), radius = 0.3f };
            b3CreateCapsuleShape(body, in shapeDef, in capsule);
        }
    }

    public override void Dispose()
    {
        if (m_building != null)
        {
            b3DestroyMesh(m_building);
        }
        base.Dispose();
    }

    public b3MeshData* m_building = null;
}

// Reproduces s&box rigid body character ghost collisions on a FLAT floor.
//
// The s&box player is a fixed rotation dynamic body (zero radius box hull) moved by setting
// velocity. The floor here is modeled on an s&box map area that ghosts badly: concrete slabs
// and a run of parallel chamfered beams over deep pits. Every walkable vertex is at exactly
// y = 0 - there is nothing to climb and nothing to trip on. The only mesh features are AT or
// BELOW the walkable plane: chamfer facets sloping down from beam tops, pit walls and floors,
// T-junction seams between tiles tessellated at different resolutions, and a chunk seam where
// two mesh shapes meet (separate contact pairs, like s&box world chunks).
//
// Walking back and forth still launches the body upward (60-190 inch/s at run speed). No shape
// casts, no step up, no ground snapping - any upward velocity spike is a ghost collision from
// speculative hull vs triangle contacts against below-plane geometry.
public unsafe class SBoxGhostCollisions : Sample
{
    // s&box works in inches: 1 unit = 0.0254 m (40 units per meter)
    public const float SRC = 0.0254f;

    // Floor layout (s&box inches)
    public const int m_halfLengthU = 256; // strip half length along x
    public const int m_halfWidthU = 64;   // strip half width along z
    public const int m_tileSizeU = 32;    // slab tile stride

    // Beam section: beams run along z, the character walks along x across them.
    // Tops are 12 wide with 1.5 chamfers, pits between are 10 wide and 24 deep.
    // The 16 wide hull always spans the 13 gap between flat tops.
    public const float m_beamPitchU = 22.0f;
    public const float m_beamWidthU = 12.0f;
    public const float m_chamferWidthU = 1.5f;
    public const float m_chamferDropU = 1.0f;
    public const float m_pitDepthU = 24.0f;
    public const int m_beamCount = 9;
    public const float m_beamRegion0 = -94.0f; // first beam start
    public const float m_beamRegion1 = 94.0f;  // last beam end

    // Character (s&box player: 16 wide zero radius box hull, 72 tall, mass 500)
    public const float m_bodyHalfWidth = 16.0f * SRC;
    public const float m_bodyHalfHeight = 36.0f * SRC;
    public const float m_characterMass = 500.0f;

    public SBoxGhostCollisions(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(90.0f, 25.0f, 10.0f, V3(0.0f, 1.0f, 0.0f));
        }

        m_fixWinding = true;
        m_combineChunks = true;
        m_remesh = true;
        m_simplifyErrorMillimeters = 10.0f;
        m_repeatSimplify = true;
        CreateFloor();

        // Character
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(-m_walkRangeX, m_bodyHalfHeight + 0.1f, 0.0f);
            bodyDef.fixedRotation = true;
            bodyDef.enableSleep = false;

            // With current ghost mitigation this seems unnecessary
            // bodyDef.enableContactRecycling = false;

            bodyDef.gravityScale = 2.03f; // s&box gravity: 800 inch/s^2
            bodyDef.name = "character";
            bodyDef.safetyFactor = 0.05f;
            m_characterId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.baseMaterial.friction = 0.0f;
            shapeDef.baseMaterial.restitution = 0.0f;
            // shapeDef.baseMaterial.customColor = b3_colorLimeGreen;

            float volume = 8.0f * m_bodyHalfWidth * m_bodyHalfHeight * m_bodyHalfWidth;
            shapeDef.density = m_characterMass / volume;

            // With current ghost mitigation this seems unnecessary
            // shapeDef.enableSpeculativeContact = false;

            b3BoxHull box = b3MakeBoxHull(m_bodyHalfWidth, m_bodyHalfHeight, m_bodyHalfWidth);
            b3CreateHullShape(m_characterId, in shapeDef, in box._base);
        }

        m_walkDirectionX = 1.0f;
        m_walkDirectionZ = 1.0f;
        m_walkSpeedX = 350.0f * SRC; // s&box run speed
        m_walkSpeedZ = 20.0f * SRC;
        m_launchCount = 0;
        m_maxLaunchSpeed = 0.0f;
        m_launchMarkerCount = 0;
        m_wasLaunched = false;

        m_stepWhilePaused = true;
    }

    public override void Dispose()
    {
        for (int i = 0; i < 2; ++i)
        {
            if (m_chunkMesh[i] != null)
            {
                b3DestroyMesh(m_chunkMesh[i]);
            }
        }
        base.Dispose();
    }

    public void CreateFloor()
    {
        m_chunkTriangleCount[1] = 0;
        m_simplifyPassCount[1] = 0;

        if (m_combineChunks)
        {
            CreateFloorChunk(0, -(float)m_halfLengthU, (float)m_halfLengthU);
            return;
        }

        // Two chunks meeting at x = 0, each its own body and mesh shape, so seam contacts live
        // in separate contact pairs like s&box world mesh chunks. A beam top straddles the seam.
        CreateFloorChunk(0, -(float)m_halfLengthU, 0.0f);
        CreateFloorChunk(1, 0.0f, (float)m_halfLengthU);
    }

    public void DestroyFloor()
    {
        for (int i = 0; i < 2; ++i)
        {
            if (B3_IS_NON_NULL(m_chunkBodyIds[i]))
            {
                b3DestroyBody(m_chunkBodyIds[i]);
                b3DestroyMesh(m_chunkMesh[i]);
            }

            m_chunkBodyIds[i] = b3_nullBodyId;
            m_chunkMesh[i] = null;
        }
    }

    // Deterministic integer hash for tile tessellation selection
    static uint Hash(uint x)
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }
    }

    static void EmitTriangle(List<b3Vec3> vertices, List<int> indices, b3Vec3 a, b3Vec3 b, b3Vec3 c)
    {
        int @base = vertices.Count;
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        indices.Add(@base);
        indices.Add(@base + 1);
        indices.Add(@base + 2);
    }

    // Horizontal patch at height y spanning [x0,x1]x[z0,z1] (inches), normal +y
    static void EmitPatch(List<b3Vec3> vertices, List<int> indices, float x0, float x1, float z0, float z1, float y, float cell)
    {
        if (x1 - x0 < 0.01f)
        {
            return;
        }

        int countX = (int)((x1 - x0) / cell + 0.99f);
        int countZ = (int)((z1 - z0) / cell + 0.99f);

        for (int ix = 0; ix < countX; ++ix)
        {
            for (int iz = 0; iz < countZ; ++iz)
            {
                float cx0 = x0 + (x1 - x0) * (float)ix / (float)countX;
                float cx1 = x0 + (x1 - x0) * (float)(ix + 1) / (float)countX;
                float cz0 = z0 + (z1 - z0) * (float)iz / (float)countZ;
                float cz1 = z0 + (z1 - z0) * (float)(iz + 1) / (float)countZ;

                b3Vec3 a = V3(SRC * cx0, SRC * y, SRC * cz0);
                b3Vec3 b = V3(SRC * cx1, SRC * y, SRC * cz0);
                b3Vec3 c = V3(SRC * cx1, SRC * y, SRC * cz1);
                b3Vec3 d = V3(SRC * cx0, SRC * y, SRC * cz1);

                // Alternate the split diagonal like typical cooked map data
                if (((ix + iz) & 1) != 0)
                {
                    EmitTriangle(vertices, indices, a, d, c);
                    EmitTriangle(vertices, indices, a, c, b);
                }
                else
                {
                    EmitTriangle(vertices, indices, a, d, b);
                    EmitTriangle(vertices, indices, b, d, c);
                }
            }
        }
    }

    // Sloped strip from edge (xLow, yLow) to edge (xHigh, yHigh) spanning the full z width
    static void EmitSlope(List<b3Vec3> vertices, List<int> indices, float xLow, float yLow, float xHigh, float yHigh,
                          float zCell, bool fixWinding)
    {
        // The original winding only faces out for a slope rising toward +x
        bool flip = fixWinding && xHigh < xLow;

        int countZ = (int)(2.0f * (float)m_halfWidthU / zCell + 0.99f);
        for (int iz = 0; iz < countZ; ++iz)
        {
            float z0 = -(float)m_halfWidthU + 2.0f * (float)m_halfWidthU * (float)iz / (float)countZ;
            float z1 = -(float)m_halfWidthU + 2.0f * (float)m_halfWidthU * (float)(iz + 1) / (float)countZ;

            b3Vec3 l0 = V3(SRC * xLow, SRC * yLow, SRC * z0);
            b3Vec3 l1 = V3(SRC * xLow, SRC * yLow, SRC * z1);
            b3Vec3 h0 = V3(SRC * xHigh, SRC * yHigh, SRC * z0);
            b3Vec3 h1 = V3(SRC * xHigh, SRC * yHigh, SRC * z1);

            if (flip)
            {
                EmitTriangle(vertices, indices, l0, h1, l1);
                EmitTriangle(vertices, indices, l0, h0, h1);
            }
            else
            {
                EmitTriangle(vertices, indices, l0, l1, h1);
                EmitTriangle(vertices, indices, l0, h1, h0);
            }
        }
    }

    // Vertical wall at x from y0 (bottom) to y1 (top). facing = +1 faces +x, -1 faces -x
    static void EmitWall(List<b3Vec3> vertices, List<int> indices, float x, float y0, float y1, int facing, float zCell,
                         bool fixWinding)
    {
        // The original winding faced every wall into the solid
        bool faceNegativeX = fixWinding ? facing < 0 : facing > 0;

        int countZ = (int)(2.0f * (float)m_halfWidthU / zCell + 0.99f);
        for (int iz = 0; iz < countZ; ++iz)
        {
            float z0 = -(float)m_halfWidthU + 2.0f * (float)m_halfWidthU * (float)iz / (float)countZ;
            float z1 = -(float)m_halfWidthU + 2.0f * (float)m_halfWidthU * (float)(iz + 1) / (float)countZ;

            b3Vec3 b0 = V3(SRC * x, SRC * y0, SRC * z0);
            b3Vec3 b1 = V3(SRC * x, SRC * y0, SRC * z1);
            b3Vec3 t0 = V3(SRC * x, SRC * y1, SRC * z0);
            b3Vec3 t1 = V3(SRC * x, SRC * y1, SRC * z1);

            if (faceNegativeX)
            {
                EmitTriangle(vertices, indices, b0, b1, t1);
                EmitTriangle(vertices, indices, b0, t1, t0);
            }
            else
            {
                EmitTriangle(vertices, indices, b0, t0, t1);
                EmitTriangle(vertices, indices, b0, t1, b1);
            }
        }
    }

    // Clip [a0,a1] to [c0,c1]
    static bool ClipSpan(float a0, float a1, float c0, float c1, out float o0, out float o1)
    {
        o0 = a0 > c0 ? a0 : c0;
        o1 = a1 < c1 ? a1 : c1;
        return o1 - o0 > 0.01f;
    }

    // Weld exact duplicates, then let meshoptimizer collapse every edge that leaves the surface in
    // place. A t-junction vertex sits on an open border, so it can slide along that border onto a
    // corner, which closes the seam. Flat collapses still cost a little from the simplifier's
    // vertex regularization, so the error limit has to clear that while staying far below the inch
    // scale cost of collapsing a real crease. Regularize options raise that cost. Vertex kinds are
    // fixed per call, so a corner locked by a t-junction stays locked after its seam closes.
    // Repeating reclassifies, but the error limit applies per pass, so deviation can accumulate.
    // Winding is not repaired. Returns the number of passes.
    static int Remesh(List<b3Vec3> vertices, List<int> indices, float errorLimit, uint options, bool repeat)
    {
        int indexCount = indices.Count;
        uint[] sourceIndices = new uint[indexCount];
        for (int i = 0; i < indexCount; ++i)
        {
            sourceIndices[i] = (uint)indices[i];
        }

        b3Vec3[] sourceVertices = vertices.ToArray();

        uint[] remap = new uint[sourceVertices.Length];
        int vertexCount = Meshopt.meshopt_generateVertexRemap(remap, sourceIndices, indexCount, sourceVertices,
                                                               sourceVertices.Length);

        uint[] welded = new uint[indexCount];
        Meshopt.meshopt_remapIndexBuffer(welded, sourceIndices, indexCount, remap);
        int weldedCount = indexCount;

        b3Vec3[] positions = new b3Vec3[vertexCount];
        Meshopt.meshopt_remapVertexBuffer(positions, sourceVertices, sourceVertices.Length, remap);

        uint[] simplified = new uint[indexCount];
        int passCount = 0;
        for (;;)
        {
            int simplifiedCount = Meshopt.meshopt_simplify(simplified, welded, weldedCount, positions, vertexCount, 0, errorLimit,
                                                           Meshopt.meshopt_SimplifyErrorAbsolute | options);
            passCount += 1;

            bool reduced = simplifiedCount < weldedCount;
            Array.Copy(simplified, welded, simplifiedCount);
            weldedCount = simplifiedCount;

            if (repeat == false || reduced == false)
            {
                break;
            }
        }

        int usedCount = Meshopt.meshopt_optimizeVertexFetch(positions, welded, weldedCount, positions, vertexCount);

        vertices.Clear();
        for (int i = 0; i < usedCount; ++i)
        {
            vertices.Add(positions[i]);
        }

        indices.Clear();
        for (int i = 0; i < weldedCount; ++i)
        {
            indices.Add((int)welded[i]);
        }

        return passCount;
    }

    public void CreateFloorChunk(int chunk, float x0U, float x1U)
    {
        List<b3Vec3> vertices = new List<b3Vec3>();
        List<int> indices = new List<int>();

        float s0, s1;

        // --- Concrete slabs at y = 0 outside the beam region ---
        // Tiles tessellate at a hash-picked resolution so neighbors meet with T-junctions,
        // like cooked s&box map collision.
        float* slabSpans = stackalloc float[4] { -(float)m_halfLengthU, m_beamRegion0, m_beamRegion1, (float)m_halfLengthU };
        float* cells = stackalloc float[3] { 4.0f, 8.0f, 16.0f };
        for (int i = 0; i < 2; ++i)
        {
            if (ClipSpan(slabSpans[2 * i + 0], slabSpans[2 * i + 1], x0U, x1U, out s0, out s1) == false)
            {
                continue;
            }

            for (float tx = s0; tx < s1; tx += (float)m_tileSizeU)
            {
                float tx1 = b3MinFloat(tx + (float)m_tileSizeU, s1);
                for (int tz = -m_halfWidthU; tz < m_halfWidthU; tz += m_tileSizeU)
                {
                    // Seeded by side rather than chunk so combined and split floors tessellate the
                    // same
                    uint side = tx < 0.0f ? 0u : 1u;
                    uint h = unchecked(Hash((uint)((int)tx * 73856093) ^ (uint)(tz * 19349663) ^ (uint)(side * 2654435761u)));
                    EmitPatch(vertices, indices, tx, tx1, (float)tz, (float)(tz + m_tileSizeU), 0.0f, cells[h % 3]);
                }
            }
        }

        // --- Beam section: flat tops at y = 0, chamfers dropping to pits ---
        float pitTop = -m_chamferDropU;
        float pitBottom = -m_pitDepthU;

        // Coarse walls and pit floors leave t-junctions against the 8 inch chamfer cells
        float wellCell = 16.0f;

        for (int k = 0; k < m_beamCount; ++k)
        {
            float bx = m_beamRegion0 + m_beamPitchU * (float)k;
            bool pitLeft = k > 0;
            bool pitRight = k < m_beamCount - 1;

            // Flat top (flush with the slab on outer sides)
            float top0 = pitLeft ? bx + m_chamferWidthU : bx;
            float top1 = pitRight ? bx + m_beamWidthU - m_chamferWidthU : bx + m_beamWidthU;
            if (ClipSpan(top0, top1, x0U, x1U, out s0, out s1))
            {
                EmitPatch(vertices, indices, s0, s1, -(float)m_halfWidthU, (float)m_halfWidthU, 0.0f, 8.0f);
            }

            // Chamfers sloping below the walkable plane
            if (pitLeft && bx >= x0U && bx < x1U)
            {
                EmitSlope(vertices, indices, bx, pitTop, bx + m_chamferWidthU, 0.0f, 8.0f, m_fixWinding);
            }
            if (pitRight && bx + m_beamWidthU > x0U && bx + m_beamWidthU <= x1U)
            {
                EmitSlope(vertices, indices, bx + m_beamWidthU, pitTop, bx + m_beamWidthU - m_chamferWidthU, 0.0f, 8.0f,
                          m_fixWinding);
            }

            // Pit to the right of this beam
            if (pitRight)
            {
                float pitL = bx + m_beamWidthU;
                float pitR = bx + m_beamPitchU;
                if (pitL >= x0U && pitL < x1U)
                {
                    EmitWall(vertices, indices, pitL, pitBottom, pitTop, +1, wellCell, m_fixWinding);
                }
                if (pitR > x0U && pitR <= x1U)
                {
                    EmitWall(vertices, indices, pitR, pitBottom, pitTop, -1, wellCell, m_fixWinding);
                }
                if (ClipSpan(pitL, pitR, x0U, x1U, out s0, out s1))
                {
                    EmitPatch(vertices, indices, s0, s1, -(float)m_halfWidthU, (float)m_halfWidthU, pitBottom, wellCell);
                }
            }
        }

        if (m_remesh)
        {
            m_simplifyPassCount[chunk] = Remesh(vertices, indices, 0.001f * m_simplifyErrorMillimeters, 0, m_repeatSimplify);
        }

        m_chunkTriangleCount[chunk] = indices.Count / 3;

        fixed (b3Vec3* vertexData = CollectionsMarshal.AsSpan(vertices))
        fixed (int* indexData = CollectionsMarshal.AsSpan(indices))
        {
            b3MeshDef meshDef = default;
            meshDef.vertices = vertexData;
            meshDef.indices = indexData;
            meshDef.vertexCount = vertices.Count;
            meshDef.triangleCount = indices.Count / 3;
            meshDef.weldVertices = true;
            meshDef.weldTolerance = 0.005f; // == B3_LINEAR_SLOP, same as s&box
            meshDef.identifyEdges = true;

            m_chunkMesh[chunk] = b3CreateMesh(in meshDef, ref Unsafe.NullRef<int>(), 0);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        m_chunkBodyIds[chunk] = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(m_chunkBodyIds[chunk], in shapeDef, in *m_chunkMesh[chunk], b3Vec3_one);
    }

    public override void Step()
    {
        // Drive the character with pure velocity control: keep the solver's vertical velocity,
        // set the horizontal velocity. This is how the s&box player controller moves.
        b3Pos position = b3Body_GetPosition(m_characterId);
        if (position.x > m_walkRangeX)
        {
            m_walkDirectionX = -1.0f;
        }
        else if (position.x < -m_walkRangeX)
        {
            m_walkDirectionX = 1.0f;
        }

        if (position.z > m_walkRangeZ)
        {
            m_walkDirectionZ = -1.0f;
        }
        else if (position.z < -m_walkRangeZ)
        {
            m_walkDirectionZ = 1.0f;
        }

        b3Vec3 velocity = b3Body_GetLinearVelocity(m_characterId);
        velocity.x = m_walkDirectionX * m_walkSpeedX;
        velocity.z = m_walkDirectionZ * m_walkSpeedZ;
        b3Body_SetLinearVelocity(m_characterId, velocity);

        base.Step();

        if (m_didStep)
        {
            // The walkable plane is exactly y = 0, so the grounded body center never rises above
            // rest height. Any upward velocity spike while grounded is a ghost collision: there
            // is nothing to climb and nothing to bounce off.
            position = b3Body_GetPosition(m_characterId);
            velocity = b3Body_GetLinearVelocity(m_characterId);

            bool grounded = position.y < m_bodyHalfHeight + 0.01f + 4.0f * SRC;
            bool launched = velocity.y > m_launchThreshold;

            if (grounded && launched && m_wasLaunched == false)
            {
                m_launchCount += 1;
                m_maxLaunchSpeed = b3MaxFloat(m_maxLaunchSpeed, velocity.y);

                if (m_launchMarkerCount < m_markerCapacity)
                {
                    m_launchMarkers[m_launchMarkerCount] = position;
                    m_launchMarkerCount += 1;
                }
            }

            m_wasLaunched = launched;
        }

        for (int i = 0; i < m_launchMarkerCount; ++i)
        {
            DrawPoint(m_launchMarkers[i], 8.0f, MakeColor(b3_colorRed));
        }

        b3Vec3 currentVelocity = b3Body_GetLinearVelocity(m_characterId);
        DrawTextLine("ghost launches: %d, worst: %.2f m/s (%.0f inch/s)", m_launchCount, m_maxLaunchSpeed,
                     m_maxLaunchSpeed / SRC);
        DrawTextLine("vertical velocity: %.2f m/s", currentVelocity.y);
        if (m_combineChunks)
        {
            DrawTextLine("floor triangles: %d", m_chunkTriangleCount[0]);
        }
        else
        {
            DrawTextLine("floor triangles: %d (chunks %d + %d)", m_chunkTriangleCount[0] + m_chunkTriangleCount[1],
                         m_chunkTriangleCount[0], m_chunkTriangleCount[1]);
        }

        if (m_remesh)
        {
            DrawTextLine(m_combineChunks ? "simplify passes: %d" : "simplify passes: %d + %d", m_simplifyPassCount[0],
                         m_simplifyPassCount[1]);
        }
    }

    public override bool DrawControls()
    {
        float speedUX = m_walkSpeedX / SRC;
        if (UI.SliderFloat("Walk Speed X (inch/s)", ref speedUX, 100.0f, 400.0f, "%.0f"))
        {
            m_walkSpeedX = speedUX * SRC;
        }

        float speedUZ = m_walkSpeedZ / SRC;
        if (UI.SliderFloat("Walk Speed Z (inch/s)", ref speedUZ, 10.0f, 100.0f, "%.0f"))
        {
            m_walkSpeedZ = speedUZ * SRC;
        }

        bool rebuild = UI.Checkbox("Fix Winding", ref m_fixWinding);
        rebuild = UI.Checkbox("Combine Chunks", ref m_combineChunks) || rebuild;
        rebuild = UI.Checkbox("Remesh (meshoptimizer)", ref m_remesh) || rebuild;

        // C: ImGuiSliderFlags_Logarithmic (flag dropped by the facade)
        UI.SliderFloat("Simplify Error (mm)", ref m_simplifyErrorMillimeters, 0.1f, 50.0f, "%.1f");
        rebuild = (UI.IsItemDeactivatedAfterEdit() && m_remesh) || rebuild;

        rebuild = (UI.Checkbox("Repeat Simplify", ref m_repeatSimplify) && m_remesh) || rebuild;

        if (rebuild)
        {
            DestroyFloor();
            CreateFloor();
        }

        if (UI.Button("Reset Counters") || rebuild)
        {
            m_launchCount = 0;
            m_maxLaunchSpeed = 0.0f;
            m_launchMarkerCount = 0;
        }

        UI.Text("Launches: %d", m_launchCount);
        return true;
    }

    public const float m_walkRangeX = 3.5f;      // turn around beyond +/- this x (meters)
    public const float m_walkRangeZ = 0.5f;      // turn around beyond +/- this x (meters)
    public const float m_launchThreshold = 0.5f; // upward m/s counted as a ghost launch (~20 inch/s)
    public const int m_markerCapacity = 64;

    public b3MeshData*[] m_chunkMesh = new b3MeshData*[2];
    public b3BodyId[] m_chunkBodyIds = { b3_nullBodyId, b3_nullBodyId };
    public bool m_fixWinding;
    public bool m_combineChunks;
    public bool m_remesh;
    public float m_simplifyErrorMillimeters;
    public bool m_repeatSimplify;
    public int[] m_simplifyPassCount = new int[2];
    public int[] m_chunkTriangleCount = new int[2];
    public b3BodyId m_characterId;
    public float m_walkDirectionX;
    public float m_walkDirectionZ;
    public float m_walkSpeedX;
    public float m_walkSpeedZ;
    public int m_launchCount;
    public float m_maxLaunchSpeed;
    public bool m_wasLaunched;
    public b3Pos[] m_launchMarkers = new b3Pos[m_markerCapacity];
    public int m_launchMarkerCount;
}

struct WheelHullSpan
{
    public int offset;
    public int count;

    public WheelHullSpan(int offset, int count)
    {
        this.offset = offset;
        this.count = count;
    }
}

static class WheelData
{
    public static readonly b3Vec3[] s_metalWheel1Verts =
    {
        V3( 0.010279f, 0.086341f, 0.051768f ), V3( -0.010314f, -0.084708f, 0.051804f ),
        V3( 0.010279f, -0.084708f, 0.051768f ), V3( -0.010314f, 0.086341f, 0.051804f ),
        V3( 0.029138f, -0.084708f, -0.043911f ), V3( 0.043724f, -0.084708f, -0.029376f ),
        V3( 0.010098f, -0.084708f, -0.051759f ), V3( -0.010494f, -0.084708f, -0.051723f ),
        V3( 0.051638f, -0.084708f, -0.010364f ), V3( 0.051674f, -0.084708f, 0.010229f ),
        V3( 0.043827f, -0.084708f, 0.029268f ), V3( 0.029291f, -0.084708f, 0.043855f ),
        V3( -0.029353f, -0.084708f, 0.043957f ), V3( -0.051889f, -0.084708f, -0.010183f ),
        V3( -0.051853f, -0.084708f, 0.010409f ), V3( -0.043939f, -0.084708f, 0.029421f ),
        V3( -0.029506f, -0.084708f, -0.043809f ), V3( -0.044042f, -0.084708f, -0.029222f ),
        V3( -0.029353f, 0.086341f, 0.043957f ), V3( 0.043724f, 0.086341f, -0.029376f ),
        V3( 0.029138f, 0.086341f, -0.043911f ), V3( 0.010098f, 0.086341f, -0.051759f ),
        V3( 0.051638f, 0.086341f, -0.010364f ), V3( 0.051674f, 0.086341f, 0.010229f ),
        V3( -0.044042f, 0.086341f, -0.029222f ), V3( 0.043827f, 0.086341f, 0.029268f ),
        V3( -0.051889f, 0.086341f, -0.010183f ), V3( -0.043939f, 0.086341f, 0.029421f ),
        V3( -0.029506f, 0.086341f, -0.043809f ), V3( 0.035354f, 0.070897f, 0.035658f ),
        V3( 0.035354f, -0.069397f, 0.035658f ), V3( -0.035498f, 0.070897f, 0.035658f ),
        V3( -0.035498f, -0.069397f, 0.035658f ), V3( 0.035354f, -0.069397f, 0.365503f ),
        V3( 0.035354f, 0.070897f, 0.365503f ), V3( -0.035498f, 0.070897f, 0.365503f ),
        V3( -0.035498f, -0.069397f, 0.365503f ), V3( 0.035354f, 0.070897f, -0.365033f ),
        V3( 0.035354f, -0.069397f, -0.365033f ), V3( -0.035498f, 0.070897f, -0.365033f ),
        V3( -0.035498f, -0.069397f, -0.365033f ), V3( 0.035354f, -0.069397f, -0.035187f ),
        V3( 0.035354f, 0.070897f, -0.035187f ), V3( -0.035498f, 0.070897f, -0.035187f ),
        V3( -0.035498f, -0.069397f, -0.035187f ), V3( -0.035494f, -0.069397f, -0.035191f ),
        V3( -0.365340f, -0.069397f, -0.035191f ), V3( -0.035494f, 0.070897f, -0.035191f ),
        V3( -0.365340f, 0.070897f, -0.035191f ), V3( -0.365340f, -0.069397f, 0.035661f ),
        V3( -0.035494f, -0.069397f, 0.035661f ), V3( -0.035494f, 0.070897f, 0.035661f ),
        V3( -0.365340f, 0.070897f, 0.035661f ), V3( 0.035350f, 0.070897f, -0.035191f ),
        V3( 0.365196f, 0.070897f, -0.035191f ), V3( 0.035350f, -0.069397f, -0.035191f ),
        V3( 0.365196f, -0.069397f, -0.035191f ), V3( 0.365196f, 0.070897f, 0.035661f ),
        V3( 0.035350f, 0.070897f, 0.035661f ), V3( 0.035350f, -0.069397f, 0.035661f ),
        V3( 0.365196f, -0.069397f, 0.035661f ), V3( -0.070802f, 0.086337f, 0.355420f ),
        V3( -0.070802f, -0.084705f, 0.355420f ), V3( -0.097081f, 0.086335f, 0.487537f ),
        V3( -0.097081f, -0.084704f, 0.487537f ), V3( -0.000108f, 0.086337f, 0.362383f ),
        V3( -0.000108f, 0.086335f, 0.497088f ), V3( -0.000108f, -0.084704f, 0.497088f ),
        V3( -0.000108f, -0.084705f, 0.362383f ), V3( -0.138787f, -0.084705f, 0.334799f ),
        V3( -0.138787f, 0.086337f, 0.334799f ), V3( -0.070810f, -0.084705f, 0.355419f ),
        V3( -0.070810f, 0.086337f, 0.355419f ), V3( -0.097090f, 0.086335f, 0.487536f ),
        V3( -0.190336f, 0.086335f, 0.459250f ), V3( -0.190336f, -0.084704f, 0.459250f ),
        V3( -0.097090f, -0.084704f, 0.487536f ), V3( -0.138795f, 0.086337f, 0.334796f ),
        V3( -0.138795f, -0.084705f, 0.334796f ), V3( -0.201442f, 0.086337f, 0.301310f ),
        V3( -0.201442f, -0.084705f, 0.301310f ), V3( -0.276280f, -0.084704f, 0.413313f ),
        V3( -0.276280f, 0.086335f, 0.413313f ), V3( -0.190344f, 0.086335f, 0.459247f ),
        V3( -0.190344f, -0.084704f, 0.459247f ), V3( -0.201450f, -0.084705f, 0.301306f ),
        V3( -0.256361f, -0.084705f, 0.256241f ), V3( -0.201450f, 0.086337f, 0.301306f ),
        V3( -0.256361f, 0.086337f, 0.256241f ), V3( -0.351612f, 0.086335f, 0.351492f ),
        V3( -0.351612f, -0.084704f, 0.351492f ), V3( -0.276288f, 0.086335f, 0.413309f ),
        V3( -0.276288f, -0.084704f, 0.413309f ), V3( -0.301431f, -0.084705f, 0.201325f ),
        V3( -0.413435f, -0.084704f, 0.276163f ), V3( -0.413435f, 0.086335f, 0.276163f ),
        V3( -0.301431f, 0.086337f, 0.201325f ), V3( -0.256367f, -0.084705f, 0.256236f ),
        V3( -0.256367f, 0.086337f, 0.256236f ), V3( -0.351618f, 0.086335f, 0.351487f ),
        V3( -0.351618f, -0.084704f, 0.351487f ), V3( -0.334922f, -0.084705f, 0.138670f ),
        V3( -0.459374f, -0.084704f, 0.190220f ), V3( -0.459374f, 0.086335f, 0.190220f ),
        V3( -0.334922f, 0.086337f, 0.138670f ), V3( -0.301436f, 0.086337f, 0.201318f ),
        V3( -0.301436f, -0.084705f, 0.201318f ), V3( -0.413440f, 0.086335f, 0.276156f ),
        V3( -0.413440f, -0.084704f, 0.276156f ), V3( -0.487663f, -0.084704f, 0.096966f ),
        V3( -0.355546f, -0.084705f, 0.070686f ), V3( -0.459377f, -0.084704f, 0.190212f ),
        V3( -0.334926f, -0.084705f, 0.138663f ), V3( -0.355546f, 0.086337f, 0.070686f ),
        V3( -0.334926f, 0.086337f, 0.138663f ), V3( -0.487663f, 0.086335f, 0.096966f ),
        V3( -0.459377f, 0.086335f, 0.190212f ), V3( -0.362511f, -0.084705f, -0.000016f ),
        V3( -0.355549f, -0.084705f, 0.070678f ), V3( -0.497217f, -0.084704f, -0.000016f ),
        V3( -0.487665f, -0.084704f, 0.096957f ), V3( -0.497217f, 0.086335f, -0.000016f ),
        V3( -0.362511f, 0.086337f, -0.000016f ), V3( -0.355549f, 0.086337f, 0.070678f ),
        V3( -0.487665f, 0.086335f, 0.096957f ), V3( -0.362512f, 0.086337f, -0.000024f ),
        V3( -0.362512f, -0.084705f, -0.000024f ), V3( -0.355549f, 0.086337f, -0.070717f ),
        V3( -0.355549f, -0.084705f, -0.070717f ), V3( -0.497217f, -0.084704f, -0.000024f ),
        V3( -0.487666f, -0.084704f, -0.096997f ), V3( -0.497217f, 0.086335f, -0.000024f ),
        V3( -0.487666f, 0.086335f, -0.096997f ), V3( -0.334927f, -0.084705f, -0.138702f ),
        V3( -0.355548f, 0.086337f, -0.070726f ), V3( -0.355548f, -0.084705f, -0.070726f ),
        V3( -0.334927f, 0.086337f, -0.138702f ), V3( -0.487665f, -0.084704f, -0.097005f ),
        V3( -0.459379f, -0.084704f, -0.190252f ), V3( -0.487665f, 0.086335f, -0.097005f ),
        V3( -0.459379f, 0.086335f, -0.190252f ), V3( -0.413442f, -0.084704f, -0.276196f ),
        V3( -0.301439f, -0.084705f, -0.201358f ), V3( -0.334925f, -0.084705f, -0.138710f ),
        V3( -0.459376f, -0.084704f, -0.190260f ), V3( -0.334925f, 0.086337f, -0.138710f ),
        V3( -0.301439f, 0.086337f, -0.201358f ), V3( -0.459376f, 0.086335f, -0.190260f ),
        V3( -0.413442f, 0.086335f, -0.276196f ), V3( -0.256370f, -0.084705f, -0.256276f ),
        V3( -0.301434f, 0.086337f, -0.201365f ), V3( -0.301434f, -0.084705f, -0.201365f ),
        V3( -0.256370f, 0.086337f, -0.256276f ), V3( -0.413438f, 0.086335f, -0.276203f ),
        V3( -0.351621f, 0.086335f, -0.351527f ), V3( -0.413438f, -0.084704f, -0.276203f ),
        V3( -0.351621f, -0.084704f, -0.351527f ), V3( -0.256364f, -0.084705f, -0.256283f ),
        V3( -0.201453f, 0.086337f, -0.301347f ), V3( -0.256364f, 0.086337f, -0.256283f ),
        V3( -0.201453f, -0.084705f, -0.301347f ), V3( -0.276292f, -0.084704f, -0.413350f ),
        V3( -0.351615f, -0.084704f, -0.351534f ), V3( -0.351615f, 0.086335f, -0.351534f ),
        V3( -0.276292f, 0.086335f, -0.413350f ), V3( -0.201447f, -0.084705f, -0.301352f ),
        V3( -0.276285f, -0.084704f, -0.413355f ), V3( -0.138799f, -0.084705f, -0.334838f ),
        V3( -0.190349f, -0.084704f, -0.459289f ), V3( -0.276285f, 0.086335f, -0.413355f ),
        V3( -0.201447f, 0.086337f, -0.301352f ), V3( -0.190349f, 0.086335f, -0.459289f ),
        V3( -0.138799f, 0.086337f, -0.334838f ), V3( -0.190341f, 0.086335f, -0.459293f ),
        V3( -0.190341f, -0.084704f, -0.459293f ), V3( -0.138791f, -0.084705f, -0.334842f ),
        V3( -0.138791f, 0.086337f, -0.334842f ), V3( -0.070815f, 0.086337f, -0.355462f ),
        V3( -0.070815f, -0.084705f, -0.355462f ), V3( -0.097095f, 0.086335f, -0.487579f ),
        V3( -0.097095f, -0.084704f, -0.487579f ), V3( -0.070807f, 0.086337f, -0.355464f ),
        V3( -0.097086f, 0.086335f, -0.487581f ), V3( -0.097086f, -0.084704f, -0.487581f ),
        V3( -0.070807f, -0.084705f, -0.355464f ), V3( -0.000113f, -0.084705f, -0.362427f ),
        V3( -0.000113f, 0.086337f, -0.362427f ), V3( -0.000113f, 0.086335f, -0.497132f ),
        V3( -0.000113f, -0.084704f, -0.497132f ), V3( 0.070588f, 0.086337f, -0.355465f ),
        V3( 0.096868f, -0.084704f, -0.487582f ), V3( 0.096868f, 0.086335f, -0.487582f ),
        V3( 0.070588f, -0.084705f, -0.355465f ), V3( -0.000105f, 0.086337f, -0.362427f ),
        V3( -0.000105f, 0.086335f, -0.497133f ), V3( -0.000105f, -0.084704f, -0.497133f ),
        V3( -0.000105f, -0.084705f, -0.362427f ), V3( 0.190123f, -0.084704f, -0.459294f ),
        V3( 0.190123f, 0.086335f, -0.459294f ), V3( 0.138573f, -0.084705f, -0.334843f ),
        V3( 0.138573f, 0.086337f, -0.334843f ), V3( 0.070597f, 0.086337f, -0.355463f ),
        V3( 0.070597f, -0.084705f, -0.355463f ), V3( 0.096876f, -0.084704f, -0.487580f ),
        V3( 0.096876f, 0.086335f, -0.487580f ), V3( 0.201229f, -0.084705f, -0.301354f ),
        V3( 0.276067f, -0.084704f, -0.413358f ), V3( 0.201229f, 0.086337f, -0.301354f ),
        V3( 0.138581f, -0.084705f, -0.334840f ), V3( 0.138581f, 0.086337f, -0.334840f ),
        V3( 0.190131f, 0.086335f, -0.459292f ), V3( 0.276067f, 0.086335f, -0.413358f ),
        V3( 0.190131f, -0.084704f, -0.459292f ), V3( 0.201236f, 0.086337f, -0.301350f ),
        V3( 0.256147f, -0.084705f, -0.256286f ), V3( 0.256147f, 0.086337f, -0.256286f ),
        V3( 0.201236f, -0.084705f, -0.301350f ), V3( 0.351398f, -0.084704f, -0.351537f ),
        V3( 0.351398f, 0.086335f, -0.351537f ), V3( 0.276074f, -0.084704f, -0.413353f ),
        V3( 0.276074f, 0.086335f, -0.413353f ), V3( 0.301218f, -0.084705f, -0.201369f ),
        V3( 0.301218f, 0.086337f, -0.201369f ), V3( 0.256154f, -0.084705f, -0.256280f ),
        V3( 0.256154f, 0.086337f, -0.256280f ), V3( 0.413221f, 0.086335f, -0.276207f ),
        V3( 0.413221f, -0.084704f, -0.276207f ), V3( 0.351405f, 0.086335f, -0.351531f ),
        V3( 0.351405f, -0.084704f, -0.351531f ), V3( 0.334709f, 0.086337f, -0.138715f ),
        V3( 0.301223f, 0.086337f, -0.201362f ), V3( 0.334709f, -0.084705f, -0.138715f ),
        V3( 0.301223f, -0.084705f, -0.201362f ), V3( 0.459160f, -0.084704f, -0.190264f ),
        V3( 0.459160f, 0.086335f, -0.190264f ), V3( 0.413226f, 0.086335f, -0.276200f ),
        V3( 0.413226f, -0.084704f, -0.276200f ), V3( 0.334713f, -0.084705f, -0.138707f ),
        V3( 0.355333f, -0.084705f, -0.070731f ), V3( 0.334713f, 0.086337f, -0.138707f ),
        V3( 0.355333f, 0.086337f, -0.070731f ), V3( 0.459164f, 0.086335f, -0.190257f ),
        V3( 0.487450f, 0.086335f, -0.097010f ), V3( 0.487450f, -0.084704f, -0.097010f ),
        V3( 0.459164f, -0.084704f, -0.190257f ), V3( 0.355335f, -0.084705f, -0.070722f ),
        V3( 0.362298f, -0.084705f, -0.000029f ), V3( 0.355335f, 0.086337f, -0.070722f ),
        V3( 0.362298f, 0.086337f, -0.000029f ), V3( 0.497003f, -0.084704f, -0.000029f ),
        V3( 0.497003f, 0.086335f, -0.000029f ), V3( 0.487452f, 0.086335f, -0.097002f ),
        V3( 0.487452f, -0.084704f, -0.097002f ), V3( 0.362298f, -0.084705f, -0.000021f ),
        V3( 0.497003f, -0.084704f, -0.000021f ), V3( 0.355336f, -0.084705f, 0.070673f ),
        V3( 0.487453f, -0.084704f, 0.096952f ), V3( 0.497003f, 0.086335f, -0.000021f ),
        V3( 0.362298f, 0.086337f, -0.000021f ), V3( 0.355336f, 0.086337f, 0.070673f ),
        V3( 0.487453f, 0.086335f, 0.096952f ), V3( 0.355334f, -0.084705f, 0.070681f ),
        V3( 0.355334f, 0.086337f, 0.070681f ), V3( 0.487451f, 0.086335f, 0.096961f ),
        V3( 0.487451f, -0.084704f, 0.096961f ), V3( 0.334714f, -0.084705f, 0.138658f ),
        V3( 0.459165f, -0.084704f, 0.190207f ), V3( 0.334714f, 0.086337f, 0.138658f ),
        V3( 0.459165f, 0.086335f, 0.190207f ), V3( 0.334711f, 0.086337f, 0.138666f ),
        V3( 0.301225f, 0.086337f, 0.201313f ), V3( 0.459163f, 0.086335f, 0.190215f ),
        V3( 0.413229f, 0.086335f, 0.276151f ), V3( 0.334711f, -0.084705f, 0.138666f ),
        V3( 0.301225f, -0.084705f, 0.201313f ), V3( 0.413229f, -0.084704f, 0.276151f ),
        V3( 0.459163f, -0.084704f, 0.190215f ), V3( 0.301221f, -0.084705f, 0.201321f ),
        V3( 0.256157f, -0.084705f, 0.256232f ), V3( 0.301221f, 0.086337f, 0.201321f ),
        V3( 0.256157f, 0.086337f, 0.256232f ), V3( 0.413224f, -0.084704f, 0.276159f ),
        V3( 0.413224f, 0.086335f, 0.276159f ), V3( 0.351408f, 0.086335f, 0.351483f ),
        V3( 0.351408f, -0.084704f, 0.351483f ), V3( 0.201240f, -0.084705f, 0.301302f ),
        V3( 0.201240f, 0.086337f, 0.301302f ), V3( 0.256151f, -0.084705f, 0.256238f ),
        V3( 0.256151f, 0.086337f, 0.256238f ), V3( 0.351402f, 0.086335f, 0.351489f ),
        V3( 0.351402f, -0.084704f, 0.351489f ), V3( 0.276078f, 0.086335f, 0.413305f ),
        V3( 0.276078f, -0.084704f, 0.413305f ), V3( 0.138586f, -0.084705f, 0.334793f ),
        V3( 0.201233f, -0.084705f, 0.301307f ), V3( 0.190135f, -0.084704f, 0.459244f ),
        V3( 0.276071f, -0.084704f, 0.413311f ), V3( 0.201233f, 0.086337f, 0.301307f ),
        V3( 0.138586f, 0.086337f, 0.334793f ), V3( 0.276071f, 0.086335f, 0.413311f ),
        V3( 0.190135f, 0.086335f, 0.459244f ), V3( 0.138578f, -0.084705f, 0.334797f ),
        V3( 0.070602f, -0.084705f, 0.355417f ), V3( 0.138578f, 0.086337f, 0.334797f ),
        V3( 0.070602f, 0.086337f, 0.355417f ), V3( 0.190127f, 0.086335f, 0.459248f ),
        V3( 0.190127f, -0.084704f, 0.459248f ), V3( 0.096881f, 0.086335f, 0.487534f ),
        V3( 0.096881f, -0.084704f, 0.487534f ), V3( 0.070593f, -0.084705f, 0.355419f ),
        V3( 0.096873f, 0.086335f, 0.487536f ), V3( 0.096873f, -0.084704f, 0.487536f ),
        V3( 0.070593f, 0.086337f, 0.355419f ), V3( -0.000100f, 0.086337f, 0.362382f ),
        V3( -0.000100f, 0.086335f, 0.497087f ), V3( -0.000100f, -0.084704f, 0.497087f ),
        V3( -0.000100f, -0.084705f, 0.362382f ),
    };

    public static readonly WheelHullSpan[] s_metalWheel1Hulls =
    {
        new(0, 29),   new(29, 8),  new(37, 8),  new(45, 8),  new(53, 8),  new(61, 8),  new(69, 8),  new(77, 8),
        new(85, 8),   new(93, 8),  new(101, 8), new(109, 8), new(117, 8), new(125, 8), new(133, 8), new(141, 8),
        new(149, 8),  new(157, 8), new(165, 8), new(173, 8), new(181, 8), new(189, 8), new(197, 8), new(205, 8),
        new(213, 8),  new(221, 8), new(229, 8), new(237, 8), new(245, 8), new(253, 8), new(261, 8), new(269, 8),
        new(277, 8),  new(285, 8), new(293, 8), new(301, 8), new(309, 8),
    };

    public const int s_metalWheel1HullCount = 37;
}

// 30 metal_wheel1 props (37-piece convex decompositions) stacked. Body-pair contact merging
// lets them settle and sleep instead of wobbling.
public unsafe class WheelStack : Sample
{
    public WheelStack(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 12.0f, 5.0f, V3(0.0f, 0.85f, 0.0f));
        }

        AddGroundBox(10.0f);

        const int N = 512;
        b3Vec3* buffer = stackalloc b3Vec3[N];
        int bufferCount = 0;
        for (int h = 0; h < WheelData.s_metalWheel1HullCount; ++h)
        {
            WheelHullSpan span = WheelData.s_metalWheel1Hulls[h];
            m_hulls[h] = b3CreateHull(in WheelData.s_metalWheel1Verts[span.offset], span.count, span.count);

            b3Vec3* points = b3GetHullPoints(m_hulls[h]);
            for (int j = 0; j < m_hulls[h]->vertexCount && bufferCount < N; ++j)
            {
                buffer[bufferCount] = points[j];
                ++bufferCount;
            }
        }

        // Create a single hull that wraps the input hulls.
        b3HullData* wheelHull = b3CreateHull(in buffer[0], bufferCount, bufferCount);

        const float height = 0.171f;
        const float spacing = height + 0.006f;
        const float startY = 0.5f * height + 0.004f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.6f;

        for (int i = 0; i < m_wheelCount; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.name = "wheel";
            bodyDef.position = V3(0.0f, startY + i * spacing, 0.0f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            // for ( int h = 0; h < s_metalWheel1HullCount; ++h )
            //{
            //	b3CreateHullShape( bodyId, &shapeDef, m_hulls[h] );
            // }

            // Using a single hull improves the simulation.
            b3CreateHullShape(bodyId, in shapeDef, in *wheelHull);
        }

        b3DestroyHull(wheelHull);

        b3World_SetContactTuning(m_worldId, 240.0f, 10.0f, 3.0f);
    }

    public override void Dispose()
    {
        for (int h = 0; h < WheelData.s_metalWheel1HullCount; ++h)
        {
            b3DestroyHull(m_hulls[h]);
        }
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        b3Profile p = b3World_GetProfile(m_worldId);
        float substepRate = m_context.hertz * m_context.subStepCount;

        DrawTextLine("wheels %d, hull pieces/wheel %d (%d total shapes)", m_wheelCount, WheelData.s_metalWheel1HullCount,
                     m_wheelCount * WheelData.s_metalWheel1HullCount);
        DrawTextLine("step %.0f hz, sub-steps %d -> substep rate %.0f hz", m_context.hertz, m_context.subStepCount,
                     substepRate);
        DrawTextLine("eff contact hz = min(240, %.0f) = %.0f", 0.125f * substepRate, b3MinFloat(240.0f, 0.125f * substepRate));
        DrawTextLine("step %.3f ms | collide %.3f ms (%.0f%%) | solve %.3f ms (%.0f%%)", p.step, p.collide,
                     p.step > 0.0f ? 100.0f * p.collide / p.step : 0.0f, p.solve,
                     p.step > 0.0f ? 100.0f * p.solve / p.step : 0.0f);
    }

    public b3HullData*[] m_hulls = new b3HullData*[WheelData.s_metalWheel1HullCount];
    public const int m_wheelCount = 30;
}

// There was a problem where this bouncing box could gain energy. This has been fixed by the
// deferred restitution update.
public unsafe class RestitutionOvershoot : Sample
{
    public const float m_boxHalf = 0.5f;
    public const float m_floorHalfXZ = 0.375f;
    public const float m_floorHalfY = 0.25f;
    public const float m_dropHeight = 10.0f;
    public const float m_tolerance = 0.05f;

    public RestitutionOvershoot(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 0.0f, 28.0f, V3(0.0f, m_dropHeight + m_boxHalf, 0.0f));
        }

        b3BoxHull floor = b3MakeBoxHull(m_floorHalfXZ, m_floorHalfY, m_floorHalfXZ);
        b3BodyDef floorDef = b3DefaultBodyDef();
        floorDef.type = b3_staticBody;
        floorDef.position = V3(0.0f, -m_floorHalfY, 0.0f);
        b3BodyId floorBody = b3CreateBody(m_worldId, in floorDef);

        b3ShapeDef floorShape = b3DefaultShapeDef();
        b3CreateHullShape(floorBody, in floorShape, in floor._base);

        b3BoxHull box = b3MakeBoxHull(m_boxHalf, m_boxHalf, m_boxHalf);
        b3BodyDef boxDef = b3DefaultBodyDef();
        boxDef.type = b3_dynamicBody;
        boxDef.position = V3(0.0f, m_dropHeight, 0.0f);
        boxDef.safetyFactor = 0.1f;
        m_boxBody = b3CreateBody(m_worldId, in boxDef);

        b3ShapeDef boxShape = b3DefaultShapeDef();
        boxShape.baseMaterial.restitution = 1.0f;
        b3CreateHullShape(m_boxBody, in boxShape, in box._base);

        m_currentY = m_dropHeight;
        m_maxBounceY = 0.0f;
        m_bounced = false;
        m_failed = false;
        b3BodyId boxBody = m_boxBody;
        m_startEnergy = MeasureEnergy(m_worldId, &boxBody, 1).Total();
        m_maxEnergy = m_startEnergy;
        m_energyFailed = false;
    }

    public override void Step()
    {
        base.Step();

        if (B3_IS_NON_NULL(m_boxBody) == false)
        {
            return;
        }

        b3Pos position = b3Body_GetPosition(m_boxBody);
        m_currentY = position.y;

        b3Vec3 velocity = b3Body_GetLinearVelocity(m_boxBody);
        if (m_bounced == false && velocity.y > 0.0f)
        {
            m_bounced = true;
        }

        if (m_bounced)
        {
            if (position.y > m_maxBounceY)
            {
                m_maxBounceY = position.y;
            }
            if (position.y > m_dropHeight + m_tolerance)
            {
                m_failed = true;
            }
        }

        b3Pos markerPoint = V3(0.0f, m_dropHeight + m_boxHalf, 0.0f);
        DrawPlane(b3Vec3_axisY, markerPoint, MakeColor(b3_colorYellow));

        // Perfect restitution and no friction, so the total energy may only decrease. It is the
        // honest invariant here: the height check cannot tell a bounce that gained potential energy
        // from one that converted it into spin, and this drop does both.
        b3BodyId boxBody = m_boxBody;
        MechanicalEnergy energy = MeasureEnergy(m_worldId, &boxBody, 1);
        float total = energy.Total();

        if (total > m_maxEnergy)
        {
            m_maxEnergy = total;
        }

        if (m_bounced && total > m_startEnergy * (1.0f + m_energyTolerance))
        {
            m_energyFailed = true;
        }

        DrawTextLine("drop height = %.2f m", m_dropHeight);
        DrawTextLine("current y   = %.2f m", m_currentY);
        DrawTextLine("max bounce  = %.2f m", m_maxBounceY);
        DrawTextLine("kinetic     = %.0f J linear + %.0f J angular", energy.linear, energy.angular);
        DrawTextLine("potential   = %.0f J", energy.potential);
        DrawTextLine("total       = %.0f J (%.2f%% of start, peak %.2f%%)", total, 100.0f * total / m_startEnergy,
                     100.0f * m_maxEnergy / m_startEnergy);

        if (m_bounced == false)
        {
            DrawTextLine("waiting for first bounce...");
        }
        else if (m_failed)
        {
            DrawTextLine("FAIL: box exceeded drop height");
        }
        else
        {
            DrawTextLine("PASS: bounce stays at or below drop height");
        }

        if (m_energyFailed)
        {
            DrawTextLine("FAIL: total energy increased");
        }
        else if (m_bounced)
        {
            DrawTextLine("PASS: total energy did not increase");
        }
    }

    public const float m_energyTolerance = 0.001f;

    public b3BodyId m_boxBody = default;
    public float m_currentY = 0.0f;
    public float m_maxBounceY = 0.0f;
    public float m_startEnergy = 0.0f;
    public float m_maxEnergy = 0.0f;
    public bool m_bounced = false;
    public bool m_failed = false;
    public bool m_energyFailed = false;
}

public unsafe class SlideTwistOffCenterShape : Sample
{
    public SlideTwistOffCenterShape(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-30.0f, 17.0f, 30.0f, V3(0.0f, 5.0f, 0.0f));
        }

        AddGroundBox(50.0f);

        b3Quat orientation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 20.0f * B3_DEG_TO_RAD);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        b3ShapeDef shapeDef = b3DefaultShapeDef();

        bodyDef.position = V3(0.0f, 4.0f, 0.0f);
        bodyDef.rotation = orientation;
        b3BodyId planeBody = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull plane = b3MakeBoxHull(10.0f, 0.5f, 10.0f);
        shapeDef.baseMaterial.friction = 0.6f;
        b3CreateHullShape(planeBody, in shapeDef, in plane._base);

        b3Vec3 boxLocalCenter = V3(1.0f, 0.5f, 1.0f);
        b3Vec3 boxOffset = b3RotateVector(orientation, boxLocalCenter);

        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(-boxOffset.x, 5.0f - boxOffset.y, -boxOffset.z);
        bodyDef.rotation = orientation;
        // bodyDef.angularVelocity = 25.0f * b3RotateVector( orientation, b3Vec3_axisY );
        b3BodyId boxBody = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull mBox = b3MakeOffsetBoxHull(1.0f, 0.5f, 1.0f, boxLocalCenter);
        shapeDef.baseMaterial.friction = 0.3f;
        b3CreateHullShape(boxBody, in shapeDef, in mBox._base);

        b3Body_SetAngularVelocity(boxBody, 25.0f * b3RotateVector(orientation, b3Vec3_axisY));
    }
}

// Very large dynamic bodies have overflow when computing the inertia tensor.
public unsafe class HugeBox : Sample
{
    public HugeBox(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 25.0f, 10.0f, b3Pos_zero);
        }

        AddGroundBox(400.0f);

        {
            float a = 100.0f;

            b3BoxHull cube = b3MakeCubeHull(a);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "cube";
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, a, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(V3(0.0f, 0.0f, 1.0f), 0.2f);
            m_bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(m_bodyId, in shapeDef, in cube._base);
        }
    }

    public b3BodyId m_bodyId;
}

// A tilted cylinder whose bounds cover more than 512 height field triangles
public unsafe class HeightfieldIssue : Sample
{
    public HeightfieldIssue(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-90.0f, 5.0f, 50.0f, V3(50.0f, 10.0f, 50.0f));
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BodyDef bodyDef = b3DefaultBodyDef();

        m_heightField = b3CreateGrid(100, 100, V3(1, 1, 1), false);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHeightFieldShape(groundId, in shapeDef, in *m_heightField);

        b3HullData* hull = b3CreateCylinder(20, 5, -10, 24);
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(50, 20, 50);
        bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, B3_PI / 4);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3CreateHullShape(bodyId, in shapeDef, in *hull);
        b3DestroyHull(hull);
    }

    public override void Dispose()
    {
        b3DestroyHeightField(m_heightField);
        base.Dispose();
    }

    public b3HeightFieldData* m_heightField;
}

// Issue #135: the quasi static push out idiom, zero the velocity then step, drives a deeply
// overlapping body out through a thin static wall instead of back into the room. The solver
// resolves along the shallow exit, so once the mover center crosses the wall mid plane every
// step compounds the error outward. Interior is -x, exterior is +x. The wire box marks where
// a mover resting flush against the interior face belongs.
// This is NOT a bug. This is just how the separating axis works. I'm keeping this sample
// in case there is further discussion.
public unsafe class ThinWallPushOut : Sample
{
    public const float m_wallHalfThickness = 0.1f;
    public const float m_wallHalfHeight = 1.5f;
    public const float m_moverHalfExtent = 0.5f;
    public const float m_tolerance = 0.01f;

    public ThinWallPushOut(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 15.0f, 6.0f, V3(0.0f, m_wallHalfHeight, 0.0f));
        }

        // Furniture is dragged into place, never dropped
        b3World_SetGravity(m_worldId, b3Vec3_zero);

        AddGroundBox(20.0f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BodyDef bodyDef = b3DefaultBodyDef();

        bodyDef.name = "wall";
        bodyDef.position = V3(0.0f, m_wallHalfHeight, 0.0f);
        b3BodyId wallId = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull wall = b3MakeBoxHull(m_wallHalfThickness, m_wallHalfHeight, 2.0f);
        b3CreateHullShape(wallId, in shapeDef, in wall._base);

        bodyDef.name = "mover";
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = V3(m_startX, m_wallHalfHeight, 0.0f);

        // Velocity is zeroed every step, so without this the mover falls asleep on the first one
        bodyDef.enableSleep = false;

        m_moverId = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull mover = b3MakeBoxHull(m_moverHalfExtent, m_moverHalfExtent, m_moverHalfExtent);
        shapeDef.baseMaterial.friction = 0.0f;
        b3CreateHullShape(m_moverId, in shapeDef, in mover._base);

        // A room planner slides items on the floor plane and yaws them to face a wall
        LockMotion(m_moverId, new MotionLockFlags { linearY = true, rotation = MotionRotation.e_spinY });
    }

    public void PlaceMover()
    {
        b3Body_SetTransform(m_moverId, V3(m_startX, m_wallHalfHeight, 0.0f), b3Quat_identity);
        b3Body_SetLinearVelocity(m_moverId, b3Vec3_zero);
        b3Body_SetAngularVelocity(m_moverId, b3Vec3_zero);
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        // Anywhere past the wall mid plane tunnels out, even while the near face is far deeper
        bool changed = UI.SliderFloat("Start X", ref m_startX, -0.6f, 0.6f, "%.2f");
        changed = changed || UI.Button("Reset Mover");

        if (changed)
        {
            PlaceMover();
        }

        UI.PopItemWidth();
        return true;
    }

    public override void Step()
    {
        // The reported idiom. Zeroing the velocity leaves the penetration correction as the
        // only thing that can move the body.
        b3Body_SetLinearVelocity(m_moverId, b3Vec3_zero);
        b3Body_SetAngularVelocity(m_moverId, b3Vec3_zero);

        base.Step();

        float interiorRestX = -m_wallHalfThickness - m_moverHalfExtent;
        float exteriorRestX = m_wallHalfThickness + m_moverHalfExtent;

        b3Vec3 lower = V3(interiorRestX - m_moverHalfExtent, m_wallHalfHeight - m_moverHalfExtent, -m_moverHalfExtent);
        b3Vec3 upper = V3(interiorRestX + m_moverHalfExtent, m_wallHalfHeight + m_moverHalfExtent, m_moverHalfExtent);
        DrawAabb(lower, upper, MakeColor(b3_colorLime));

        float x = (float)b3Body_GetPosition(m_moverId).x;
        DrawTextLine("start x         = %.3f m", m_startX);
        DrawTextLine("current x       = %.3f m", x);
        DrawTextLine("interior rest x = %.3f m", interiorRestX);

        if (b3AbsFloat(x - exteriorRestX) < m_tolerance)
        {
            DrawTextLine("FAIL: mover pushed out of the room");
        }
        else if (b3AbsFloat(x - interiorRestX) < m_tolerance)
        {
            DrawTextLine("PASS: mover pushed back into the room");
        }
        else
        {
            DrawTextLine("relaxing ...");
        }
    }

    public b3BodyId m_moverId = default;
    public float m_startX = 0.2f;
}

// Two crates resting on a rolling deck, one each side of the roll axis: the orange crate with
// contact recycling (the default), the blue crate with it off for its body.
//
// A recycled contact keeps the normal and anchors it was made with, fixed in the world, while each
// body turns less than B3_CONTACT_RECYCLE_ANGULAR_DISTANCE (10 degrees) from where the contact was
// made and the two stay within the recycle distance (5 cm). Only the separation is updated. A deck
// and the cargo resting on it turn together, so their contact is recycled through the roll. Its
// normal stays the deck's up as it was, and its anchors stay at the same world offsets from each
// body's center of mass, so the orange crate moves as the deck moves at that fixed spot in space,
// not as the deck under it moves. It goes straight up and down instead of along its arc, and slides
// out across the deck by about offset * (1 - cos(roll)). While that stays under the recycle
// distance the crate sways out and back. Past it (8 m and 8 degrees here, 78 mm) the contact is
// made again partway through, at the deck's angle then, and frozen there, so the crate walks off
// across the deck roll by roll. The angular tolerance doesn't stop that: at 12 or 15 degrees the
// contact is made again more often and the crate walks all the same. The blue crate rides with the
// deck. The slide arrows on the deck are drawn ten times longer.
//
// The fix is to disable recycling on the deck, which stops both crates from recycling. The Deck
// Recycling checkbox turns it back on to show the walk.
public unsafe class RollingDeck : Sample
{
    public const float m_deckHalfLength = 2.0f;
    public const float m_deckHalfWidth = 10.0f;
    public const float m_deckHalfThickness = 0.25f;
    public const float m_crateHalf = 0.5f;
    public const float m_crateOffset = 8.0f;
    public const float m_friction = 1.0f;
    public const float m_settleTime = 1.0f;
    public const float m_slideScale = 10.0f;

    public RollingDeck(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(75.0f, 15.0f, 32.0f, V3(0.0f, 0.5f, 0.0f));
        }

        m_rollDegrees = 8.0f;
        m_period = 6.0f;
        m_deckRecycling = false;
        m_deckId = default;
        m_crateIds[0] = default;
        m_crateIds[1] = default;

        CreateScene();
    }

    public void CreateScene()
    {
        if (B3_IS_NON_NULL(m_deckId))
        {
            b3DestroyBody(m_deckId);
            b3DestroyBody(m_crateIds[0]);
            b3DestroyBody(m_crateIds[1]);
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = m_friction;

        // The deck rolls about the world x axis through its center
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.enableContactRecycling = m_deckRecycling;
            m_deckId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull deckBox = b3MakeBoxHull(m_deckHalfLength, m_deckHalfThickness, m_deckHalfWidth);
            shapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;
            b3CreateHullShape(m_deckId, in shapeDef, in deckBox._base);
        }

        // The crates rest on the level deck, m_crateOffset either side of the roll axis
        b3BoxHull box = b3MakeBoxHull(m_crateHalf, m_crateHalf, m_crateHalf);
        for (int i = 0; i < 2; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, m_deckHalfThickness + m_crateHalf, i == 0 ? m_crateOffset : -m_crateOffset);

            // The orange crate recycles its contact with the deck, the blue crate doesn't. Both
            // stay awake, so a small roll can't put them to sleep.
            bodyDef.enableContactRecycling = i == 0;
            bodyDef.enableSleep = false;
            m_crateIds[i] = b3CreateBody(m_worldId, in bodyDef);

            shapeDef.baseMaterial.customColor = (uint)(i == 0 ? b3_colorOrange : b3_colorDodgerBlue);
            b3CreateHullShape(m_crateIds[i], in shapeDef, in box._base);

            m_start[i] = b3Vec3_zero;
            m_maxSlide[i] = 0.0f;
            m_maxNormalError[i] = 0.0f;
        }

        m_time = 0.0f;
        m_started = false;
    }

    // The roll angle in radians at a time since the start: still while the crates settle, then
    // rolling, eased in over the first quarter roll so the crates aren't jolted by a deck starting
    // at full speed.
    public float RollAngle(float time)
    {
        float t = time - m_settleTime;
        if (t <= 0.0f)
        {
            return 0.0f;
        }

        float ease = 1.0f;
        if (t < 0.25f * m_period)
        {
            float u = t / (0.25f * m_period);
            ease = u * u * (3.0f - 2.0f * u);
        }

        return ease * m_rollDegrees * B3_PI / 180.0f * MathF.Sin(2.0f * B3_PI * t / m_period);
    }

    public override bool DrawControls()
    {
        // Changing the roll starts the scene again, so the contacts are made with the deck level.
        UI.SliderFloat("Roll (deg)", ref m_rollDegrees, 0.0f, 15.0f, "%.1f");
        if (UI.IsItemDeactivatedAfterEdit())
        {
            CreateScene();
        }

        UI.SliderFloat("Period (s)", ref m_period, 2.0f, 12.0f, "%.1f");
        if (UI.IsItemDeactivatedAfterEdit())
        {
            CreateScene();
        }

        if (UI.Checkbox("Deck Recycling", ref m_deckRecycling))
        {
            CreateScene();
        }

        if (UI.Button("Reset"))
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        if (m_context.pause && m_context.singleStep == 0)
        {
            timeStep = 0.0f;
        }

        if (timeStep > 0.0f)
        {
            b3Quat rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisX, RollAngle(m_time + timeStep));
            b3Body_SetTargetTransform(m_deckId, T(V3(0.0f, 0.0f, 0.0f), rotation), timeStep, true);
        }

        base.Step();

        m_time += timeStep;

        // Where the crates settled, in the deck's frame, measured from as the deck starts to roll
        if (m_started == false && m_time >= m_settleTime)
        {
            for (int i = 0; i < 2; ++i)
            {
                m_start[i] = b3Body_GetLocalPoint(m_deckId, b3Body_GetPosition(m_crateIds[i]));
            }
            m_started = true;
        }

        b3Vec3 deckUp = b3Body_GetWorldVector(m_deckId, b3Vec3_axisY);
        float* slide = stackalloc float[2] { 0.0f, 0.0f };
        float* normalError = stackalloc float[2] { 0.0f, 0.0f };
        b3Vec3* corners = stackalloc b3Vec3[4];

        for (int i = 0; i < 2; ++i)
        {
            Vec4 color = i == 0 ? MakeColor(b3_colorOrange) : MakeColor(b3_colorDodgerBlue);
            b3Pos center = b3Body_GetPosition(m_crateIds[i]);

            // The deck's up (white) and the crate's contact normal (in the crate's color), from the
            // crate's center
            DrawArrow(center, b3OffsetPos(center, b3MulSV(2.5f, deckUp)), MakeColor(b3_colorWhite));

            b3ContactData contactData;
            if (b3Body_GetContactData(m_crateIds[i], &contactData, 1) == 1 && contactData.manifoldCount > 0)
            {
                b3Vec3 normal = contactData.manifolds[0].normal;
                if (b3Dot(normal, deckUp) < 0.0f)
                {
                    normal = b3Neg(normal);
                }

                DrawArrow(center, b3OffsetPos(center, b3MulSV(2.5f, normal)), color);
                normalError[i] = MathF.Acos(b3MinFloat(b3Dot(normal, deckUp), 1.0f)) * 180.0f / B3_PI;
            }

            DrawString3D(b3OffsetPos(center, b3MulSV(3.0f, deckUp)), color, i == 0 ? "recycling on" : "recycling off");

            if (m_started == false)
            {
                continue;
            }

            // Where the crate settled, outlined on the deck's top, and how far it has slid from
            // there across the deck, drawn m_slideScale times longer
            b3Vec3 local = b3Body_GetLocalPoint(m_deckId, center);
            b3Vec3 offset = b3Sub(local, m_start[i]);
            offset.y = 0.0f;
            slide[i] = b3Length(offset);

            float top = m_deckHalfThickness + 0.01f;
            b3Vec3 mark = V3(m_start[i].x, top, m_start[i].z);
            corners[0] = V3(mark.x - m_crateHalf, top, mark.z - m_crateHalf);
            corners[1] = V3(mark.x + m_crateHalf, top, mark.z - m_crateHalf);
            corners[2] = V3(mark.x + m_crateHalf, top, mark.z + m_crateHalf);
            corners[3] = V3(mark.x - m_crateHalf, top, mark.z + m_crateHalf);
            for (int j = 0; j < 4; ++j)
            {
                DrawLine(b3Body_GetWorldPoint(m_deckId, corners[j]), b3Body_GetWorldPoint(m_deckId, corners[(j + 1) % 4]), color);
            }

            b3Vec3 tip = b3MulAdd(mark, m_slideScale, offset);
            DrawArrow(b3Body_GetWorldPoint(m_deckId, mark), b3Body_GetWorldPoint(m_deckId, tip), color);

            m_maxSlide[i] = b3MaxFloat(m_maxSlide[i], slide[i]);
            m_maxNormalError[i] = b3MaxFloat(m_maxNormalError[i], normalError[i]);
        }

        float roll = RollAngle(m_time) * 180.0f / B3_PI;
        float expected = m_crateOffset * (1.0f - MathF.Cos(m_rollDegrees * B3_PI / 180.0f));

        DrawTextLine("deck rolls %.1f deg each way every %.1f s (now %+.1f deg), crates %.0f m " +
                     "from the roll axis, friction %.0f",
                     m_rollDegrees, m_period, roll, m_crateOffset, m_friction);
        DrawTextLine("a contact is recycled while each body turns < 10 deg from where it was made " +
                     "(B3_CONTACT_RECYCLE_ANGULAR_DISTANCE)");
        DrawTextLine("deck recycling %s, contacts recycled this step: %d", m_deckRecycling ? "on" : "off",
                     b3World_GetCounters(m_worldId).recycledContactCount);
        DrawTextLine("orange, recycling on : normal %4.1f deg off the deck's up (most %4.1f), " +
                     "slid %5.1f mm (most %5.1f)",
                     normalError[0], m_maxNormalError[0], 1000.0f * slide[0], 1000.0f * m_maxSlide[0]);
        DrawTextLine("blue,   recycling off: normal %4.1f deg off the deck's up (most %4.1f), " +
                     "slid %5.1f mm (most %5.1f)",
                     normalError[1], m_maxNormalError[1], 1000.0f * slide[1], 1000.0f * m_maxSlide[1]);
        DrawTextLine("recycled, the crate moves straight up and down: offset * (1 - cos(roll)) = %.1f mm at " +
                     "each end; past the " +
                     "%.0f cm recycle distance the contact is made again tilted and the crate walks off",
                     1000.0f * expected, 100.0f * b3World_GetContactRecycleDistance(m_worldId));
        DrawTextLine("arrows: white is the deck's up, colored is the contact normal; slide arrows " +
                     "on the deck are drawn %.0fx",
                     m_slideScale);
    }

    public b3BodyId m_deckId;
    public b3BodyId[] m_crateIds = new b3BodyId[2];
    public b3Vec3[] m_start = new b3Vec3[2];
    public float[] m_maxSlide = new float[2];
    public float[] m_maxNormalError = new float[2];
    public float m_rollDegrees;
    public float m_period;
    public float m_time;
    public bool m_started;
    public bool m_deckRecycling;
}

// Issue #215: two 25 kg boxes resting on a kinematic platform spinning about the vertical axis at a
// constant rate, one each side of the axis. The orange box recycles its contact with the platform
// (the default), the blue box has recycling off for its body.
//
// The box keeps a constant pose relative to the platform, so its contact is recycled until either
// body turns past B3_CONTACT_RECYCLE_ANGULAR_DISTANCE (10 degrees). The recycled anchors keep the
// world orientation they were made with, so friction holds the box to the platform's velocity at a
// point up to 10 degrees behind on the arc. The orange box spirals outward, about omega * r * sin(5 deg)
// on average, and the slide grows with the spin rate and the radius. The blue box stays put. Same
// mechanism as the Rolling Deck sample, about a vertical axis instead of a horizontal one.
//
// The fix is to disable recycling on the platform, which stops both boxes from recycling. The
// Platform Recycling checkbox turns it back on to show the drift.
public unsafe class TurningPlatform : Sample
{
    public const float m_platformHalfLength = 4.0f;
    public const float m_platformHalfThickness = 0.25f;
    public const float m_platformHalfWidth = 1.5f;
    public const float m_boxHalf = 0.25f;
    public const float m_boxMass = 25.0f;
    public const float m_settleTime = 1.0f;

    public TurningPlatform(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(30.0f, 40.0f, 14.0f, V3(0.0f, 0.0f, 0.0f));
        }

        m_spinRate = 0.12f;
        m_radius = 1.75f;
        m_platformRecycling = false;
        m_platformId = default;
        m_boxIds[0] = default;
        m_boxIds[1] = default;

        CreateScene();
    }

    public void CreateScene()
    {
        if (B3_IS_NON_NULL(m_platformId))
        {
            b3DestroyBody(m_platformId);
            b3DestroyBody(m_boxIds[0]);
            b3DestroyBody(m_boxIds[1]);
        }

        b3Vec3 omega = V3(0.0f, m_spinRate, 0.0f);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_kinematicBody;
            bodyDef.angularVelocity = omega;
            bodyDef.enableContactRecycling = m_platformRecycling;
            m_platformId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull platformBox = b3MakeBoxHull(m_platformHalfLength, m_platformHalfThickness, m_platformHalfWidth);
            b3ShapeDef platformShapeDef = b3DefaultShapeDef();
            platformShapeDef.baseMaterial.customColor = (uint)b3_colorSlateGray;
            b3CreateHullShape(m_platformId, in platformShapeDef, in platformBox._base);
        }

        b3BoxHull box = b3MakeBoxHull(m_boxHalf, m_boxHalf, m_boxHalf);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = m_boxMass / (8.0f * m_boxHalf * m_boxHalf * m_boxHalf);

        for (int i = 0; i < 2; ++i)
        {
            // Start with the platform's surface velocity so there is no initial slip
            b3Vec3 start = V3(i == 0 ? -m_radius : m_radius, m_platformHalfThickness + m_boxHalf, 0.0f);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(start.x, start.y, start.z);
            bodyDef.linearVelocity = b3Cross(omega, start);
            bodyDef.angularVelocity = omega;
            bodyDef.enableContactRecycling = i == 0;
            bodyDef.enableSleep = false;
            m_boxIds[i] = b3CreateBody(m_worldId, in bodyDef);

            shapeDef.baseMaterial.customColor = (uint)(i == 0 ? b3_colorOrange : b3_colorDodgerBlue);
            b3CreateHullShape(m_boxIds[i], in shapeDef, in box._base);

            m_start[i] = b3Vec3_zero;
            m_slide[i] = 0.0f;
        }

        m_time = 0.0f;
        m_started = false;
    }

    public override bool DrawControls()
    {
        UI.SliderFloat("Spin (rad/s)", ref m_spinRate, 0.0f, 0.5f, "%.2f");
        if (UI.IsItemDeactivatedAfterEdit())
        {
            CreateScene();
        }

        UI.SliderFloat("Radius (m)", ref m_radius, 0.0f, 3.5f, "%.2f");
        if (UI.IsItemDeactivatedAfterEdit())
        {
            CreateScene();
        }

        if (UI.Checkbox("Platform Recycling", ref m_platformRecycling))
        {
            CreateScene();
        }

        if (UI.Button("Reset"))
        {
            CreateScene();
        }

        return true;
    }

    public override void Step()
    {
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        if (m_context.pause && m_context.singleStep == 0)
        {
            timeStep = 0.0f;
        }

        base.Step();

        m_time += timeStep;

        if (m_started == false && m_time >= m_settleTime)
        {
            for (int i = 0; i < 2; ++i)
            {
                m_start[i] = b3Body_GetLocalPoint(m_platformId, b3Body_GetPosition(m_boxIds[i]));
            }
            m_started = true;
        }

        float* radius = stackalloc float[2];
        b3Vec3* corners = stackalloc b3Vec3[4];
        for (int i = 0; i < 2; ++i)
        {
            Vec4 color = i == 0 ? MakeColor(b3_colorOrange) : MakeColor(b3_colorDodgerBlue);
            b3Pos center = b3Body_GetPosition(m_boxIds[i]);
            b3Vec3 local = b3Body_GetLocalPoint(m_platformId, center);
            radius[i] = MathF.Sqrt(local.x * local.x + local.z * local.z);

            DrawString3D(b3OffsetPos(center, V3(0.0f, 0.75f, 0.0f)), color, i == 0 ? "recycling on" : "recycling off");

            if (m_started == false)
            {
                continue;
            }

            b3Vec3 offset = b3Sub(local, m_start[i]);
            offset.y = 0.0f;
            m_slide[i] = b3Length(offset);

            // Where the box settled, outlined on the platform's top, and the path back to it
            float top = m_platformHalfThickness + 0.01f;
            b3Vec3 mark = V3(m_start[i].x, top, m_start[i].z);
            corners[0] = V3(mark.x - m_boxHalf, top, mark.z - m_boxHalf);
            corners[1] = V3(mark.x + m_boxHalf, top, mark.z - m_boxHalf);
            corners[2] = V3(mark.x + m_boxHalf, top, mark.z + m_boxHalf);
            corners[3] = V3(mark.x - m_boxHalf, top, mark.z + m_boxHalf);
            for (int j = 0; j < 4; ++j)
            {
                DrawLine(b3Body_GetWorldPoint(m_platformId, corners[j]), b3Body_GetWorldPoint(m_platformId, corners[(j + 1) % 4]),
                         color);
            }

            b3Vec3 tip = V3(local.x, top, local.z);
            DrawArrow(b3Body_GetWorldPoint(m_platformId, mark), b3Body_GetWorldPoint(m_platformId, tip), color);
        }

        float elapsed = b3MaxFloat(m_time - m_settleTime, 0.0f);
        float expected = m_spinRate * m_radius * MathF.Sin(5.0f * B3_PI / 180.0f);

        DrawTextLine("platform spins %.2f rad/s, boxes %.2f m from the axis, %.0f s since settling", m_spinRate, m_radius,
                     elapsed);
        DrawTextLine("platform recycling %s, contacts recycled this step: %d", m_platformRecycling ? "on" : "off",
                     b3World_GetCounters(m_worldId).recycledContactCount);
        DrawTextLine("orange, recycling on : radius %.3f m, slid %6.1f cm", radius[0], 100.0f * m_slide[0]);
        DrawTextLine("blue,   recycling off: radius %.3f m, slid %6.1f cm", radius[1], 100.0f * m_slide[1]);
        DrawTextLine("predicted outward slip from a 5 deg mean anchor lag: omega * r * sin(5 deg) = %.1f mm/s",
                     1000.0f * expected);
    }

    public b3BodyId m_platformId;
    public b3BodyId[] m_boxIds = new b3BodyId[2];
    public b3Vec3[] m_start = new b3Vec3[2];
    public float[] m_slide = new float[2];
    public float m_spinRate;
    public float m_radius;
    public float m_time;
    public bool m_started;
    public bool m_platformRecycling;
}

// A car made of one dynamic box (the chassis) and four ray cast 'wheels'.
// There are no wheel bodies and no joints.

// W/S to drive, A/D to steer and Space to brake. T toggles a camera that follows the car.

// Each step every wheel casts a ray down the chassis' own down axis. Where a ray hits the ground
// the wheel applies two forces to the chassis at the contact point:
// - a spring and damper force along the contact normal, which holds the chassis up
// - a tyre force in the contact plane, which drives, brakes and stops the wheel sliding sideways
// The tyre force is limited by friction times the spring force, so a wheel that is lightly loaded
// grips less. Weight transfer, body roll and rollover come from where these forces are applied.
public unsafe class RaycastVehicle : Sample
{
    public const int m_wheelCount = 4;
    public const ulong m_vehicleBit = 0x2;

    public struct Wheel
    {
        public b3Vec3 localMount;
        public bool steered;

        // Distance from the mount down to the wheel's center
        public float suspensionLength;
        public bool grounded;

        // Rotation about the axle, for drawing only
        public float spinAngle;
        public float spinSpeed;

        public Wheel(b3Vec3 localMount, bool steered, float suspensionLength)
        {
            this.localMount = localMount;
            this.steered = steered;
            this.suspensionLength = suspensionLength;
            grounded = false;
            spinAngle = 0.0f;
            spinSpeed = 0.0f;
        }
    }

    public RaycastVehicle(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(25.0f, 20.0f, 12.0f, V3(0.0f, 1.0f, 0.0f));
        }

        m_suspensionHertz = 1.5f;
        m_suspensionDampingRatio = 0.45f;
        m_friction = 1.0f;
        m_wheelRadius = 0.35f;
        m_suspensionTravel = 0.3f;
        m_engineAcceleration = 5.0f;
        m_brakeDeceleration = 8.0f;
        m_maxSteeringAngle = 0.15f * B3_PI;
        m_steeringAngle = 0.0f;

        AddGroundBox(100.0f);

        // A ramp to show the suspension working
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.position = V3(15.0f, -0.5f, 0.0f);
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, 0.1f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3BoxHull box = b3MakeBoxHull(6.0f, 0.5f, 4.0f);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }

        // The chassis is the only body. Its shape has its own category so the wheel rays can skip
        // it.
        float halfLength = 2.2f;
        float halfHeight = 0.7f;
        float halfWidth = 0.9f;
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(0.0f, 1.2f, 0.0f);
            m_chassisId = b3CreateBody(m_worldId, in bodyDef);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = 130.0f;
            shapeDef.filter.categoryBits = m_vehicleBit;
            b3BoxHull box = b3MakeBoxHull(halfLength, halfHeight, halfWidth);
            b3CreateHullShape(m_chassisId, in shapeDef, in box._base);

            // A car tips over when its lateral acceleration exceeds half the track width divided by
            // the height of its center of mass. At the middle of this box the center of mass would
            // be about as high as the half track, and the car would roll before its tyres slide.
            // Lower it to near the floor, where the heavy parts of a car are.
            b3MassData massData = b3Body_GetMassData(m_chassisId);
            massData.center = V3(0.0f, -0.45f, 0.0f);
            b3Body_SetMassData(m_chassisId, massData);
        }

        // The mounts are the top of each wheel's travel, inside the chassis at the sides. +x is
        // forward.
        float axle = 0.75f * halfLength;
        float mountHeight = -0.3f;
        m_wheels[0] = new Wheel(V3(axle, mountHeight, halfWidth), true, m_suspensionTravel);
        m_wheels[1] = new Wheel(V3(axle, mountHeight, -halfWidth), true, m_suspensionTravel);
        m_wheels[2] = new Wheel(V3(-axle, mountHeight, halfWidth), false, m_suspensionTravel);
        m_wheels[3] = new Wheel(V3(-axle, mountHeight, -halfWidth), false, m_suspensionTravel);

        // A cylinder along its y axis, centered, for drawing the wheels
        float wheelWidth = 0.25f;
        m_wheelHull = b3CreateCylinder(wheelWidth, m_wheelRadius, -0.5f * wheelWidth, 12);
    }

    public override void Dispose()
    {
        b3DestroyHull(m_wheelHull);

        if (m_camera.m_thirdPerson)
        {
            ToggleThirdPerson();
        }
        base.Dispose();
    }

    public override void Keyboard(int key, int action, int modifiers)
    {
        if (key == KEY_T && action == ACTION_PRESS)
        {
            ToggleThirdPerson();
        }
    }

    public override bool DrawControls()
    {
        UI.SliderFloat("Suspension Hertz", ref m_suspensionHertz, 0.5f, 5.0f, "%.1f");
        UI.SliderFloat("Suspension Damping", ref m_suspensionDampingRatio, 0.0f, 2.0f, "%.2f");
        UI.SliderFloat("Tyre Friction", ref m_friction, 0.0f, 2.0f, "%.2f");

        bool thirdPerson = m_camera.m_thirdPerson;
        if (UI.Checkbox("Third Person (T)", ref thirdPerson))
        {
            ToggleThirdPerson();
        }

        return true;
    }

    // Apply the forces of every wheel to the chassis for the coming step
    public void UpdateWheels(float timeStep, float throttle, float brake, float steer)
    {
        b3WorldTransform transform = b3Body_GetTransform(m_chassisId);
        b3Vec3 forward = b3RotateVector(transform.q, b3Vec3_axisX);

        // The acceleration the driver asks for along the chassis' nose. The brake opposes the
        // chassis' motion and is capped at what stops it this step, so it never drives it
        // backwards.
        float speed = b3Dot(b3Body_GetLinearVelocity(m_chassisId), forward);
        float acceleration = m_engineAcceleration * throttle;
        float stopping = b3MinFloat(m_brakeDeceleration * brake, b3AbsFloat(speed) / timeStep);
        acceleration -= speed > 0.0f ? stopping : -stopping;

        for (int i = 0; i < m_wheelCount; ++i)
        {
            UpdateWheel(ref m_wheels[i], transform, timeStep, acceleration, steer);
        }
    }

    // Cast one wheel's ray and apply its suspension and tyre forces to the chassis
    public void UpdateWheel(ref Wheel wheel, b3WorldTransform transform, float timeStep, float acceleration, float steer)
    {
        b3Vec3 up = b3RotateVector(transform.q, b3Vec3_axisY);
        b3Vec3 forward = b3RotateVector(transform.q, b3Vec3_axisX);

        // The ray reaches from the mount down through the spring's travel and the wheel's radius
        float reach = m_suspensionTravel + m_wheelRadius;
        b3Vec3 translation = b3MulSV(-reach, up);

        b3QueryFilter filter = b3DefaultQueryFilter();
        filter.categoryBits = m_vehicleBit;
        filter.maskBits = ~m_vehicleBit;

        b3Pos mount = b3TransformWorldPoint(transform, wheel.localMount);
        b3RayResult hit = b3World_CastRayClosest(m_worldId, mount, translation, filter);
        wheel.grounded = hit.hit;
        float fraction = hit.hit ? hit.fraction : 1.0f;
        wheel.suspensionLength = fraction * reach - m_wheelRadius;

        // A wheel turns at the speed of the ground under it, and keeps that speed in the air
        wheel.spinAngle = b3UnwindAngle(wheel.spinAngle + wheel.spinSpeed * timeStep);

        if (hit.hit == false)
        {
            return;
        }

        // Each wheel carries an equal share of the mass. The spring rate gives that share the
        // requested natural frequency.
        float share = b3Body_GetMass(m_chassisId) / m_wheelCount;
        float omega = 2.0f * B3_PI * m_suspensionHertz;
        float stiffness = share * omega * omega;
        float damping = 2.0f * m_suspensionDampingRatio * share * omega;

        // Suspension. A spring only pushes: a negative load would pull the chassis onto the
        // ground and hold it there through a jump.
        float compression = (1.0f - hit.fraction) * reach;
        float compressionSpeed = -b3Dot(b3Body_GetWorldPointVelocity(m_chassisId, mount), up);
        float load = b3MaxFloat(stiffness * compression + damping * compressionSpeed, 0.0f);
        b3Body_ApplyForce(m_chassisId, b3MulSV(load, hit.normal), hit.point, true);

        // The wheel's rolling direction in the contact plane, and the direction across it
        b3Vec3 heading = forward;
        if (wheel.steered)
        {
            heading = b3RotateVector(b3MakeQuatFromAxisAngle(up, steer), forward);
        }
        b3Vec3 rolling = b3Normalize(b3MulAdd(heading, -b3Dot(heading, hit.normal), hit.normal));
        b3Vec3 lateral = b3Cross(hit.normal, rolling);

        // The lateral force cancels the contact point's sideways sliding in one step. The rolling
        // force gives this wheel's share of the mass the requested acceleration, resolved onto the
        // wheel, so a steered wheel puts less of it into the nose direction.
        b3Vec3 contactVelocity = b3Body_GetWorldPointVelocity(m_chassisId, hit.point);
        float lateralForce = -share * b3Dot(contactVelocity, lateral) / timeStep;
        float rollingForce = share * acceleration * b3Dot(forward, rolling);

        // Rolling forward along +x turns the wheel backwards about its axle, the chassis' +z
        wheel.spinSpeed = -b3Dot(contactVelocity, rolling) / m_wheelRadius;

        // Friction circle: the tyre cannot give more than friction times the load on it
        float maxForce = m_friction * load;
        float magnitude = MathF.Sqrt(lateralForce * lateralForce + rollingForce * rollingForce);
        if (magnitude > maxForce)
        {
            lateralForce *= maxForce / magnitude;
            rollingForce *= maxForce / magnitude;
        }

        b3Vec3 tyreForce = b3Add(b3MulSV(rollingForce, rolling), b3MulSV(lateralForce, lateral));
        b3Body_ApplyForce(m_chassisId, tyreForce, hit.point, true);
    }

    public override void Step()
    {
        float throttle = 0.0f;
        throttle += IsKeyDown(KEY_W) ? 1.0f : 0.0f;
        throttle -= IsKeyDown(KEY_S) ? 1.0f : 0.0f;
        float brake = IsKeyDown(KEY_SPACE) ? 1.0f : 0.0f;

        m_steeringAngle = 0.0f;
        m_steeringAngle += IsKeyDown(KEY_A) ? m_maxSteeringAngle : 0.0f;
        m_steeringAngle -= IsKeyDown(KEY_D) ? m_maxSteeringAngle : 0.0f;

        // Forces accumulate until the world steps, so apply them only on a step that runs
        bool stepping = m_context.pause == false || m_context.singleStep > 0;
        if (stepping && m_context.hertz > 0.0f)
        {
            UpdateWheels(1.0f / m_context.hertz, throttle, brake, m_steeringAngle);
        }

        if (m_camera.m_thirdPerson)
        {
            m_camera.m_pivot = b3Body_GetPosition(m_chassisId);
            m_camera.UpdateTransform();
        }

        base.Step();
    }

    public override void Render()
    {
        base.Render();

        b3WorldTransform transform = b3Body_GetTransform(m_chassisId);
        b3Vec3 down = b3RotateVector(transform.q, b3Neg(b3Vec3_axisY));

        // The wheel cylinder is along y. This turns it onto the axle, the chassis' z.
        b3Quat cylinderToAxle = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.5f * B3_PI);

        for (int i = 0; i < m_wheelCount; ++i)
        {
            ref readonly Wheel wheel = ref m_wheels[i];
            b3Pos mount = b3TransformWorldPoint(transform, wheel.localMount);
            b3Pos center = b3OffsetPos(mount, b3MulSV(wheel.suspensionLength, down));

            float steer = wheel.steered ? m_steeringAngle : 0.0f;
            b3Quat q = b3MulQuat(transform.q, b3MakeQuatFromAxisAngle(b3Vec3_axisY, steer));
            q = b3MulQuat(q, b3MakeQuatFromAxisAngle(b3Vec3_axisZ, wheel.spinAngle));
            q = b3MulQuat(q, cylinderToAxle);

            b3HexColor color = wheel.grounded ? b3_colorGreen : b3_colorRed;
            DrawLine(mount, center, MakeColor(color));
            DrawHull(T(center, q), in *m_wheelHull, MakeColor(b3_colorGray));
        }

        b3Vec3 forward = b3RotateVector(b3Body_GetRotation(m_chassisId), b3Vec3_axisX);
        float speed = b3Dot(b3Body_GetLinearVelocity(m_chassisId), forward);
        DrawTextLine("speed = %.1f m/s", speed);
    }

    public b3BodyId m_chassisId;
    public Wheel[] m_wheels = new Wheel[m_wheelCount];
    public b3HullData* m_wheelHull;

    public float m_suspensionHertz;
    public float m_suspensionDampingRatio;
    public float m_friction;
    public float m_wheelRadius;
    public float m_suspensionTravel;
    public float m_engineAcceleration;
    public float m_brakeDeceleration;
    public float m_maxSteeringAngle;
    public float m_steeringAngle;
}

// A user wants the load on a static body C when a box A lands on it, sometimes through a thin sleeping
// plate B. Hit events report approach speed, and a resting plate has none against C, so C gets no hit
// event when B is in the middle. Summing the contact impulses on C each step gives the load either way.
public unsafe class StaticLoad : Sample
{
    public const float m_boxHalf = 1.0f;
    public const float m_tableTop = 3.0f;
    public const float m_dropX = 1.5f;
    public const int m_settleSteps = 10;
    public const int m_historyCapacity = 240;
    public const int m_maxHits = 12;

    public StaticLoad(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 15.0f, 22.0f, V3(0.0f, 5.0f, 0.0f));
        }

        // The weld to the wall lives in game code, so Box3D only sees two static bodies
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "wall";
            bodyDef.position = V3(-4.25f, 4.0f, 0.0f);
            b3BodyId wallId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(0.25f, 4.0f, 3.0f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            b3CreateHullShape(wallId, in shapeDef, in box._base);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "C";
            bodyDef.position = V3(0.0f, m_tableTop - 1.0f, 0.0f);
            m_bodyC = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(4.0f, 1.0f, 2.0f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.enableHitEvents = true;
            m_shapeC = b3CreateHullShape(m_bodyC, in shapeDef, in box._base);
        }

        Reset();
    }

    public void Reset()
    {
        if (B3_IS_NON_NULL(m_bodyA))
        {
            b3DestroyBody(m_bodyA);
        }

        if (B3_IS_NON_NULL(m_bodyB))
        {
            b3DestroyBody(m_bodyB);
        }

        m_bodyA = b3_nullBodyId;
        m_bodyB = b3_nullBodyId;
        m_shapeA = b3_nullShapeId;
        m_shapeB = b3_nullShapeId;

        m_resetStep = m_stepCount;
        m_lastStep = m_stepCount;
        m_dropped = false;
        m_massA = 0.0f;
        m_massB = 0.0f;
        m_impactStep = -1;
        m_impactSpeed = 0.0f;
        m_excessImpulse = 0.0f;
        m_stepImpulseC = 0.0f;
        m_stepImpulseAB = 0.0f;
        m_stepImpulseAC = 0.0f;
        m_stepImpulseBC = 0.0f;
        m_peakForceC = 0.0f;
        m_peakForceAB = 0.0f;
        m_peakForceAC = 0.0f;
        m_peakForceBC = 0.0f;
        m_peakStep = -1;
        m_hitCountC = 0;
        m_hitCountB = 0;
        m_hitCount = 0;
        m_historyCount = 0;
        m_historyIndex = 0;

        if (m_includeB)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.name = "B";
            bodyDef.position = V3(m_dropX, m_tableTop + m_plateHalfHeight, 0.0f);
            m_bodyB = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(1.5f, m_plateHalfHeight, 1.0f);
            b3ShapeDef shapeDef = b3DefaultShapeDef();
            shapeDef.density = m_densityB;
            shapeDef.enableHitEvents = true;
            m_shapeB = b3CreateHullShape(m_bodyB, in shapeDef, in box._base);
        }
        else
        {
            DropA();
        }
    }

    // B rests on C long enough to build its contact, then sleeps the way a settled game object would
    public void DropA()
    {
        float baseY = m_tableTop;
        if (m_includeB)
        {
            if (m_sleepB)
            {
                b3Body_SetAwake(m_bodyB, false);
            }

            baseY += 2.0f * m_plateHalfHeight;
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.name = "A";
        bodyDef.position = V3(m_dropX, baseY + m_dropHeight + m_boxHalf, 0.0f);
        m_bodyA = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull box = b3MakeBoxHull(m_boxHalf, m_boxHalf, m_boxHalf);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = m_densityA;
        shapeDef.enableHitEvents = true;
        m_shapeA = b3CreateHullShape(m_bodyA, in shapeDef, in box._base);

        m_massA = b3Body_GetMass(m_bodyA);
        m_massB = m_includeB ? b3Body_GetMass(m_bodyB) : 0.0f;
        m_dropped = true;
    }

    public string Label(b3ShapeId shapeId)
    {
        if (B3_ID_EQUALS(shapeId, m_shapeA))
        {
            return "A";
        }

        if (B3_ID_EQUALS(shapeId, m_shapeB))
        {
            return "B";
        }

        if (B3_ID_EQUALS(shapeId, m_shapeC))
        {
            return "C";
        }

        return "?";
    }

    // Total normal impulse a contact applied over the step, sub-steps and restitution included.
    // A speculative point that never pushed contributes zero.
    static float ContactImpulse(in b3ContactData data)
    {
        float impulse = 0.0f;
        for (int i = 0; i < data.manifoldCount; ++i)
        {
            b3Manifold* manifold = data.manifolds + i;
            for (int j = 0; j < manifold->pointCount; ++j)
            {
                impulse += manifold->points[j].totalNormalImpulse;
            }
        }

        return impulse;
    }

    // Sum the impulse on a shape from every touching contact, or only the one against a given shape
    public float ShapeImpulse(b3ShapeId shapeId, b3ShapeId otherId, bool drawArrows)
    {
        if (B3_IS_NULL(shapeId))
        {
            return 0.0f;
        }

        int capacity = b3Shape_GetContactCapacity(shapeId);
        if (m_contactData.Length < capacity)
        {
            m_contactData = new b3ContactData[capacity];
        }

        int count;
        fixed (b3ContactData* contactData = m_contactData)
        {
            count = b3Shape_GetContactData(shapeId, contactData, capacity);
        }

        float hertz = m_context.hertz;
        float arrowScale = m_restingWeight > 0.0f ? 1.0f / m_restingWeight : 0.0f;

        float impulse = 0.0f;
        for (int i = 0; i < count; ++i)
        {
            ref readonly b3ContactData data = ref m_contactData[i];
            bool isShapeA = B3_ID_EQUALS(data.shapeIdA, shapeId);
            b3ShapeId other = isShapeA ? data.shapeIdB : data.shapeIdA;
            if (B3_IS_NON_NULL(otherId) && B3_ID_EQUALS(other, otherId) == false)
            {
                continue;
            }

            impulse += ContactImpulse(in data);

            if (drawArrows == false)
            {
                continue;
            }

            // The normal points from shape A to shape B, so it pushes on B and pulls on A
            b3Pos center = b3Body_GetWorldCenter(b3Shape_GetBody(data.shapeIdA));
            for (int j = 0; j < data.manifoldCount; ++j)
            {
                b3Manifold* manifold = data.manifolds + j;
                b3Vec3 direction = isShapeA ? -manifold->normal : manifold->normal;
                for (int k = 0; k < manifold->pointCount; ++k)
                {
                    ref b3ManifoldPoint mp = ref manifold->points[k];
                    if (mp.totalNormalImpulse <= 0.0f)
                    {
                        continue;
                    }

                    // One meter per resting weight, clamped so an impact spike stays on screen
                    float length = b3MinFloat(mp.totalNormalImpulse * hertz * arrowScale, 4.0f);
                    b3Pos p = b3OffsetPos(center, mp.anchorA);
                    DrawArrow(b3OffsetPos(p, -length * direction), p, MakeColor(b3_colorRed));
                }
            }
        }

        return impulse;
    }

    public override void Step()
    {
        b3Vec3 velocityA = B3_IS_NON_NULL(m_bodyA) ? b3Body_GetLinearVelocity(m_bodyA) : b3Vec3_zero;

        base.Step();

        float gravity = -b3World_GetGravity(m_worldId).y;
        m_restingWeight = (m_massA + m_massB) * gravity;

        // A thin B leaves A within speculative reach of C, so part of the load can skip B entirely
        m_stepImpulseC = ShapeImpulse(m_shapeC, b3_nullShapeId, true);
        m_stepImpulseAC = ShapeImpulse(m_shapeC, m_shapeA, false);
        m_stepImpulseBC = ShapeImpulse(m_shapeC, m_shapeB, false);
        m_stepImpulseAB = ShapeImpulse(m_shapeA, m_shapeB, false);
        float impulseA = ShapeImpulse(m_shapeA, b3_nullShapeId, false);

        // Pausing keeps the last step's events, so only consume a step once
        if (m_stepCount != m_lastStep)
        {
            m_lastStep = m_stepCount;
            ProcessStep(impulseA, velocityA);
        }

        DrawHits();
        DrawStats();
    }

    public void ProcessStep(float impulseA, b3Vec3 velocityA)
    {
        if (m_dropped == false)
        {
            if (m_stepCount - m_resetStep >= m_settleSteps)
            {
                DropA();
            }
            return;
        }

        float hertz = m_context.hertz;
        float timeStep = hertz > 0.0f ? 1.0f / hertz : 0.0f;

        if (m_impactStep < 0 && impulseA > 0.0f)
        {
            m_impactStep = m_stepCount;
            m_impactSpeed = -velocityA.y;

            if (m_pauseOnImpact)
            {
                m_context.pause = true;
            }
        }

        // From impact on, the impulse on C beyond the resting weight removes the momentum A brought in
        if (m_impactStep >= 0)
        {
            m_excessImpulse += m_stepImpulseC - m_restingWeight * timeStep;
        }

        float forceC = m_stepImpulseC * hertz;
        float forceAB = m_stepImpulseAB * hertz;
        if (forceC > m_peakForceC)
        {
            m_peakForceC = forceC;
            m_peakStep = m_stepCount;
        }

        m_peakForceAB = b3MaxFloat(m_peakForceAB, forceAB);
        m_peakForceAC = b3MaxFloat(m_peakForceAC, m_stepImpulseAC * hertz);
        m_peakForceBC = b3MaxFloat(m_peakForceBC, m_stepImpulseBC * hertz);

        m_historyC[m_historyIndex] = forceC;
        m_historyAB[m_historyIndex] = forceAB;
        m_historyIndex = (m_historyIndex + 1) % m_historyCapacity;
        m_historyCount = b3MinInt(m_historyCount + 1, m_historyCapacity);

        b3ContactEvents events = b3World_GetContactEvents(m_worldId);
        for (int i = 0; i < events.hitCount; ++i)
        {
            b3ContactHitEvent hitEvent = events.hitEvents[i];
            bool touchesC = B3_ID_EQUALS(hitEvent.shapeIdA, m_shapeC) || B3_ID_EQUALS(hitEvent.shapeIdB, m_shapeC);
            bool touchesB = B3_ID_EQUALS(hitEvent.shapeIdA, m_shapeB) || B3_ID_EQUALS(hitEvent.shapeIdB, m_shapeB);
            m_hitCountC += touchesC ? 1 : 0;
            m_hitCountB += touchesB ? 1 : 0;

            HitRecord record = default;
            record.@event = hitEvent;
            record.step = m_stepCount;
            if (b3Contact_IsValid(hitEvent.contactId))
            {
                record.impulse = ContactImpulse(b3Contact_GetData(hitEvent.contactId));
            }

            // Newest first, dropping the oldest when full
            int count = b3MinInt(m_hitCount, m_maxHits - 1);
            for (int j = count; j > 0; --j)
            {
                m_hits[j] = m_hits[j - 1];
            }

            m_hits[0] = record;
            m_hitCount = count + 1;
        }
    }

    public void DrawHits()
    {
        for (int i = 0; i < m_hitCount; ++i)
        {
            ref readonly b3ContactHitEvent hitEvent = ref m_hits[i].@event;
            b3Pos p1 = hitEvent.point;
            b3Pos p2 = b3OffsetPos(p1, -hitEvent.approachSpeed * hitEvent.normal);
            DrawPoint(p1, 10.0f, MakeColor(b3_colorYellow));
            DrawLine(p1, p2, MakeColor(b3_colorYellow));
            DrawString3D(p1, MakeColor(b3_colorWhite), CFormat.Format("%s-%s %.1f m/s", Label(hitEvent.shapeIdA),
                                                                      Label(hitEvent.shapeIdB), hitEvent.approachSpeed));
        }
    }

    public void DrawStats()
    {
        float hertz = m_context.hertz;

        if (m_dropped == false)
        {
            DrawTextLine("B settling on C");
            return;
        }

        DrawTextLine("mass A = %.2f kg, mass B = %.2f kg, resting weight on C = %.1f N", m_massA, m_massB, m_restingWeight);

        if (m_includeB)
        {
            DrawTextLine("B is %s", b3Body_IsAwake(m_bodyB) ? "awake" : "asleep");
        }

        if (m_impactStep < 0)
        {
            DrawTextLine("A falling");
            return;
        }

        float momentum = m_massA * m_impactSpeed;
        DrawTextLine("impact at step %d, speed %.2f m/s, momentum %.1f N*s", m_impactStep - m_resetStep, m_impactSpeed,
                     momentum);

        // No continuous collision between dynamic bodies, so A can sink a full step of travel into B before
        // they get a contact. If that reaches within speculative distance of C, A loads C directly.
        if (m_includeB)
        {
            DrawTextLine("A travels %.2f m per step, B is %.2f m thick", m_impactSpeed / hertz, 2.0f * m_plateHalfHeight);
        }
        DrawTextLine("step load on C = %.1f N (impulse %.3f N*s)", m_stepImpulseC * hertz, m_stepImpulseC);
        DrawTextLine("peak load on C = %.1f N at step %d, %.1fx resting weight", m_peakForceC, m_peakStep - m_resetStep,
                     m_restingWeight > 0.0f ? m_peakForceC / m_restingWeight : 0.0f);

        if (m_includeB)
        {
            DrawTextLine("  from B = %.1f N, peak %.1f N", m_stepImpulseBC * hertz, m_peakForceBC);
            DrawTextLine("  from A directly = %.1f N, peak %.1f N", m_stepImpulseAC * hertz, m_peakForceAC);
            DrawTextLine("load A on B = %.1f N, peak %.1f N", m_stepImpulseAB * hertz, m_peakForceAB);
        }

        DrawTextLine("impulse on C beyond resting weight = %.1f N*s (A brought %.1f N*s)", m_excessImpulse, momentum);
        DrawTextLine("hit events touching C = %d, touching B = %d", m_hitCountC, m_hitCountB);

        for (int i = 0; i < m_hitCount; ++i)
        {
            ref readonly HitRecord record = ref m_hits[i];
            DrawTextLine("  step %d: %s-%s approach %.2f m/s, contact impulse %.3f N*s", record.step - m_resetStep,
                         Label(record.@event.shapeIdA), Label(record.@event.shapeIdB), record.@event.approachSpeed,
                         record.impulse);
        }
    }

    public override bool DrawControls()
    {
        bool reset = false;
        reset |= UI.Checkbox("Include B", ref m_includeB);
        reset |= UI.Checkbox("B Asleep", ref m_sleepB);
        reset |= UI.SliderFloat("B Half Thickness", ref m_plateHalfHeight, 0.02f, 0.5f, "%.2f m");
        // C: ImGuiSliderFlags_Logarithmic (flag dropped by the facade)
        reset |= UI.SliderFloat("B Density", ref m_densityB, 100.0f, 10000.0f, "%.0f kg/m^3");
        reset |= UI.SliderFloat("A Density", ref m_densityA, 100.0f, 10000.0f, "%.0f kg/m^3");
        reset |= UI.SliderFloat("Drop Height", ref m_dropHeight, 0.0f, 10.0f, "%.1f m");

        float threshold = b3World_GetHitEventThreshold(m_worldId);
        if (UI.SliderFloat("Hit Threshold", ref threshold, 0.0f, 5.0f, "%.2f m/s"))
        {
            b3World_SetHitEventThreshold(m_worldId, threshold);
        }

        UI.Checkbox("Pause On Impact", ref m_pauseOnImpact);

        if (UI.Button("Drop Again"))
        {
            reset = true;
        }

        if (reset)
        {
            Reset();
        }

        int offset = m_historyCount < m_historyCapacity ? 0 : m_historyIndex;
        UI.PlotLines("##loadC", m_historyC, m_historyCount, offset, "load on C (N)", 0.0f, FLT_MAX, 80.0f);
        UI.PlotLines("##loadAB", m_historyAB, m_historyCount, offset, "load A on B (N)", 0.0f, FLT_MAX, 80.0f);

        return true;
    }

    public struct HitRecord
    {
        public b3ContactHitEvent @event;
        public float impulse;
        public int step;
    }

    public b3ContactData[] m_contactData = Array.Empty<b3ContactData>();

    public b3BodyId m_bodyA = default;
    public b3BodyId m_bodyB = default;
    public b3BodyId m_bodyC = default;
    public b3ShapeId m_shapeA = default;
    public b3ShapeId m_shapeB = default;
    public b3ShapeId m_shapeC = default;

    public HitRecord[] m_hits = new HitRecord[m_maxHits];
    public float[] m_historyC = new float[m_historyCapacity];
    public float[] m_historyAB = new float[m_historyCapacity];

    public float m_dropHeight = 3.0f;
    public float m_plateHalfHeight = 0.15f;
    public float m_densityA = 1000.0f;
    public float m_densityB = 1000.0f;
    public float m_massA = 0.0f;
    public float m_massB = 0.0f;
    public float m_restingWeight = 0.0f;
    public float m_impactSpeed = 0.0f;
    public float m_excessImpulse = 0.0f;
    public float m_stepImpulseC = 0.0f;
    public float m_stepImpulseAB = 0.0f;
    public float m_stepImpulseAC = 0.0f;
    public float m_stepImpulseBC = 0.0f;
    public float m_peakForceC = 0.0f;
    public float m_peakForceAB = 0.0f;
    public float m_peakForceAC = 0.0f;
    public float m_peakForceBC = 0.0f;

    public int m_resetStep = 0;
    public int m_lastStep = 0;
    public int m_impactStep = -1;
    public int m_peakStep = -1;
    public int m_hitCountC = 0;
    public int m_hitCountB = 0;
    public int m_hitCount = 0;
    public int m_historyCount = 0;
    public int m_historyIndex = 0;

    public bool m_includeB = true;
    public bool m_sleepB = true;
    public bool m_pauseOnImpact = false;
    public bool m_dropped = false;
}

public unsafe class TranslationLockedPlatform : Sample
{
    public TranslationLockedPlatform(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(0.0f, 10.0f, 10.0f, V3(0.0f, 0.5f, 0.0f));
        }

        context.hertz = 50.0f;
        context.subStepCount = 4;
        b3World_SetGravity(m_worldId, V3(0.0f, -20.0f, 0.0f));

        AddGroundBox(20.0f);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 2.5f;
        b3BoxHull box = b3MakeBoxHull(2.0f, m_platformHalfHeight, 0.5f);
        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_radius };

        for (int i = 0; i < 2; ++i)
        {
            float x = i == 0 ? -3.0f : 3.0f;
            b3BodyDef platformDef = b3DefaultBodyDef();
            platformDef.type = i == 0 ? b3_staticBody : b3_dynamicBody;
            platformDef.position = V3(x, m_platformY, 0.0f);
            platformDef.gravityScale = 0.0f;
            platformDef.enableSleep = false;
            b3BodyId platformId = b3CreateBody(m_worldId, in platformDef);
            b3CreateHullShape(platformId, in shapeDef, in box._base);

            if (platformDef.type == b3_dynamicBody)
            {
                LockMotion(platformId, new MotionLockFlags
                {
                    linearX = true,
                    linearY = true,
                    linearZ = true,
                    rotation = MotionRotation.e_spinZ,
                });
            }

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.position = V3(x, m_platformY + m_platformHalfHeight + m_radius + 0.1f, 0.0f);
            bodyDef.enableSleep = false;
            m_spheres[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateSphereShape(m_spheres[i], in shapeDef, in sphere);

            b3MassData massData = b3Body_GetMassData(m_spheres[i]);
            massData.inertia = b3MulSM(10.0f / massData.mass, massData.inertia);
            massData.mass = 10.0f;
            b3Body_SetMassData(m_spheres[i], massData);
        }
    }

    public override void Render()
    {
        DrawTextLine("10 kg spheres dropped onto 0.1 m thick platforms.");
        DrawTextLine("Right platform: 1 kg, translation locked, rotation about Z free.");
        DrawTextLine("Expected: both gaps settle near zero. Negative means penetration.");
        DrawTextLine("Left  (static): gap = %.3f m", GetGap(0));
        DrawTextLine("Right (locked): gap = %.3f m", GetGap(1));
    }

    public float GetGap(int index)
    {
        float restY = m_platformY + m_platformHalfHeight + m_radius;
        return (float)b3Body_GetPosition(m_spheres[index]).y - restY;
    }

    public const float m_platformY = 2.0f;
    public const float m_platformHalfHeight = 0.05f;
    public const float m_radius = 0.5f;

    public b3BodyId[] m_spheres = new b3BodyId[2];
}

// Issue #219: a small bullet sphere fired into a thin static plate at high speed must stay on the
// approach side. A soft contact only removes about 95 percent of the approach speed in the first
// substep, enough to carry a 1 cm sphere through a 2.5 cm plate. So time of impact stops rounded
// shapes touching, and on the next step shallow overlap on the impacting body reads as a tiny
// positive separation, which the solver handles as a rigid speculative contact. The near plate is a
// hull, the far plate a mesh. A sphere marked red has crossed its plate.
public unsafe class BulletThinPlate : Sample
{
    public const float m_plateY = 1.0f;
    public const float m_plateHalfThickness = 0.0125f;
    public const float m_plateHalfLength = 5.0f;
    public const float m_plateHalfWidth = 0.5f;
    public const float m_dropHeight = 2.0f;
    public const int m_fireInterval = 60;

    public BulletThinPlate(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(30.0f, 20.0f, 6.0f, V3(0.0f, m_plateY, 0.0f));
        }

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "hull plate";
        bodyDef.position = V3(0.0f, m_plateY, -1.0f);
        b3BodyId hullPlateId = b3CreateBody(m_worldId, in bodyDef);

        // Top face at the body origin
        b3Transform offset = b3Transform_identity;
        offset.p.y = -m_plateHalfThickness;
        b3BoxHull hull = b3MakeTransformedBoxHull(m_plateHalfLength, m_plateHalfThickness, m_plateHalfWidth, offset);
        b3CreateHullShape(hullPlateId, in shapeDef, in hull._base);

        bodyDef.name = "mesh plate";
        bodyDef.position = V3(0.0f, m_plateY, 1.0f);
        b3BodyId meshPlateId = b3CreateBody(m_worldId, in bodyDef);

        m_mesh = b3CreateBoxMesh(V3(0.0f, -m_plateHalfThickness, 0.0f), V3(m_plateHalfLength, m_plateHalfThickness, m_plateHalfWidth),
                                 true);
        b3CreateMeshShape(meshPlateId, in shapeDef, in *m_mesh, b3Vec3_one);

        for (int i = 0; i < 2; ++i)
        {
            m_bulletIds[i] = b3_nullBodyId;
            m_shotCount[i] = 0;
            m_crossCount[i] = 0;
            m_crossed[i] = false;
        }

        Fire();
    }

    public override void Dispose()
    {
        b3DestroyMesh(m_mesh);
        base.Dispose();
    }

    public void Fire()
    {
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.isBullet = true;
        bodyDef.enableSleep = false;
        bodyDef.linearVelocity = V3(m_lateralSpeed, -m_speed, 0.0f);

        b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = m_radius };

        for (int i = 0; i < 2; ++i)
        {
            if (B3_IS_NON_NULL(m_bulletIds[i]))
            {
                b3DestroyBody(m_bulletIds[i]);
            }

            bodyDef.position = V3(-m_plateHalfLength + 1.0f, m_plateY + m_dropHeight, i == 0 ? -1.0f : 1.0f);
            m_bulletIds[i] = b3CreateBody(m_worldId, in bodyDef);
            b3CreateSphereShape(m_bulletIds[i], in shapeDef, in sphere);

            m_shotCount[i] += 1;
            m_crossed[i] = false;
        }

        m_firedRadius = m_radius;
        m_stepsSinceFire = 0;
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(6.0f * UI.GetFontSize());

        UI.SliderFloat("Radius", ref m_radius, 0.005f, 0.1f, "%.3f m");
        UI.SliderFloat("Speed", ref m_speed, 10.0f, 1000.0f, "%.0f m/s");
        UI.SliderFloat("Lateral", ref m_lateralSpeed, 0.0f, 100.0f, "%.0f m/s");
        UI.Checkbox("Auto Fire", ref m_autoFire);

        if (UI.Button("Fire"))
        {
            Fire();
        }

        UI.SameLine();
        if (UI.Button("Clear Counts"))
        {
            for (int i = 0; i < 2; ++i)
            {
                m_shotCount[i] = 0;
                m_crossCount[i] = 0;
            }
        }

        UI.PopItemWidth();
        return true;
    }

    public override void Step()
    {
        base.Step();

        if (m_didStep == false)
        {
            return;
        }

        float plateBottom = m_plateY - 2.0f * m_plateHalfThickness;
        for (int i = 0; i < 2; ++i)
        {
            float y = (float)b3Body_GetPosition(m_bulletIds[i]).y;

            // A sphere that slid off the far end falls past the plate legitimately
            float x = (float)b3Body_GetPosition(m_bulletIds[i]).x;
            if (m_crossed[i] == false && x < m_plateHalfLength && y + m_firedRadius < plateBottom)
            {
                m_crossed[i] = true;
                m_crossCount[i] += 1;
            }
        }

        m_stepsSinceFire += 1;
        if (m_autoFire && m_stepsSinceFire >= m_fireInterval)
        {
            Fire();
        }
    }

    static readonly string[] s_plateNames = { "hull", "mesh" };

    public override void Render()
    {
        string[] names = s_plateNames;
        for (int i = 0; i < 2; ++i)
        {
            b3Pos p = b3Body_GetPosition(m_bulletIds[i]);
            DrawPoint(p, 10.0f, MakeColor(m_crossed[i] ? b3_colorRed : b3_colorLime));

            DrawTextLine("%s plate: %s, crossed %d of %d shots", names[i], m_crossed[i] ? "CROSSED" : "ok", m_crossCount[i],
                         m_shotCount[i]);
        }

        float substepTime = 1.0f / (m_context.hertz * m_context.subStepCount);
        DrawTextLine("plate thickness %.3f m, travel per substep %.3f m", 2.0f * m_plateHalfThickness, m_speed * substepTime);
    }

    public b3MeshData* m_mesh;
    public b3BodyId[] m_bulletIds = new b3BodyId[2];
    public int[] m_shotCount = new int[2];
    public int[] m_crossCount = new int[2];
    public bool[] m_crossed = new bool[2];
    public int m_stepsSinceFire = 0;
    public float m_firedRadius = 0.01f;
    public float m_radius = 0.01f;
    public float m_speed = 300.0f;
    public float m_lateralSpeed = 30.0f;
    public bool m_autoFire = true;
}

// This isse
public unsafe class BollardTwistSpring : Sample
{
    public const int e_maxBollards = 40;

    public struct Bollard
    {
        public b3BodyId bodyId;
        public b3JointId jointId;
        public b3Pos pivot;
        public float twistDegrees;
    }

    public BollardTwistSpring(SampleContext context) : base(context)
    {
        m_count = b3ClampInt(s_count, 2, e_maxBollards);
        m_firstX = -0.5f * m_spacing * (m_count - 1);
        m_lastX = m_firstX + m_spacing * (m_count - 1);

        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 20.0f, 0.9f * m_spacing * m_count + 10.0f, V3(0.0f, 0.5f, 0.0f));
        }

        // AddGroundBox( 0.5f * m_spacing * m_count + 12.0f );

        b3BodyDef anchorDef = b3DefaultBodyDef();
        b3BodyId anchorId = b3CreateBody(m_worldId, in anchorDef);

        // The joint frame z-axis is the bollard's longitudinal axis. Rotate frame A so that z is world up.
        // The spring target rotation is identity, which means the bollard stands upright.
        m_frameQ = b3MakeQuatFromAxisAngle(b3Vec3_axisX, -0.5f * B3_PI);

        // Capsule along the body z-axis, starting at the pivot.
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, 0.0f), center2 = V3(0.0f, 0.0f, 0.9f), radius = 0.15f };
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.5f;

        for (int i = 0; i < 1; ++i)
        {
            ref Bollard bollard = ref m_bollards[i];
            bollard.pivot = V3(m_firstX + i * m_spacing, 0.15f, 0.0f);

            // 180 degrees at the first bollard down to 0 at the last. The spherical joint twist limit tops out at
            // 0.99 pi, so the pinned twist is capped just below 180.
            float twist = 180.0f * (1.0f - (float)10 / (float)(m_count - 1));
            bollard.twistDegrees = b3MinFloat(twist, 176.0f);

            // twist about the bollard's own axis, applied in the body frame
            b3Quat twistQ = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, B3_DEG_TO_RAD * bollard.twistDegrees);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.name = "bollard";
            bodyDef.position = bollard.pivot;
            bodyDef.rotation = b3MulQuat(m_frameQ, twistQ);
            bollard.bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateCapsuleShape(bollard.bodyId, in shapeDef, in capsule);

            b3Vec3 p = V3((float)bollard.pivot.x, (float)bollard.pivot.y, (float)bollard.pivot.z);

#if false
            b3WeldJointDef jointDef = b3DefaultWeldJointDef();
            jointDef._base.bodyIdA = anchorId;
            jointDef._base.bodyIdB = bollard.bodyId;
            jointDef._base.localFrameA.p = p;
            jointDef._base.localFrameA.q = m_frameQ;
            jointDef._base.drawScale = 0.3f;
            jointDef.angularHertz = s_hertz;
            jointDef.angularDampingRatio = s_dampingRatio;
            bollard.jointId = b3CreateWeldJoint(m_worldId, in jointDef);
#else
            b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
            jointDef._base.bodyIdA = anchorId;
            jointDef._base.bodyIdB = bollard.bodyId;
            jointDef._base.localFrameA.p = p;
            jointDef._base.localFrameA.q = m_frameQ;
            jointDef._base.drawScale = 0.3f;
            jointDef.enableSpring = true;
            jointDef.hertz = s_hertz;
            jointDef.dampingRatio = s_dampingRatio;
            jointDef.targetRotation = b3Quat_identity;
            jointDef.enableTwistLimit = true;
            jointDef.lowerTwistAngle = B3_DEG_TO_RAD * (bollard.twistDegrees - 1.0f);
            jointDef.upperTwistAngle = B3_DEG_TO_RAD * (bollard.twistDegrees + 1.0f);
            jointDef.lowerTwistAngle = -B3_DEG_TO_RAD * (bollard.twistDegrees);
            jointDef.upperTwistAngle = B3_DEG_TO_RAD * (bollard.twistDegrees);
            //jointDef.lowerTwistAngle = -0.5f * B3_PI;
            //jointDef.upperTwistAngle = 0.5f * B3_PI;
            bollard.jointId = b3CreateSphericalJoint(m_worldId, in jointDef);

            // A narrow limit window around the initial twist pins the twist
            //b3SphericalJoint_SetTwistLimits( bollard.jointId, B3_DEG_TO_RAD * ( bollard.twistDegrees - 1.0f ),
            //								 B3_DEG_TO_RAD * ( bollard.twistDegrees + 1.0f ) );
#endif
        }

        //CreateCar( m_firstX - 5.0f );
    }

    // A box on four driven wheels. The chassis rides high enough that a bollard pushed flat fits under it.
    public void CreateCar(float x0)
    {
        const float wheelRadius = 0.55f;
        const float wheelWidth = 0.2f;
        const float chassisHeight = 0.35f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.8f;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.name = "chassis";
        bodyDef.position = V3(x0, wheelRadius + chassisHeight, 0.0f);
        m_carId = b3CreateBody(m_worldId, in bodyDef);

        b3BoxHull box = b3MakeBoxHull(0.8f, 0.25f, 0.5f);
        b3CreateHullShape(m_carId, in shapeDef, in box._base);

        // b3CreateCylinder builds along the y-axis, so each wheel is rotated to put that axis along world z.
        // The revolute joint spins about the z-axis of its frames.
        b3HullData* wheelHull = b3CreateCylinder(wheelWidth, wheelRadius, -0.5f * wheelWidth, 16);
        b3Quat wheelQ = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisY, b3Vec3_axisZ);
        b3Quat jointQ = b3ComputeQuatBetweenUnitVectors(b3Vec3_axisZ, b3Vec3_axisY);

        for (int i = 0; i < 4; ++i)
        {
            float dx = i < 2 ? 0.6f : -0.6f;
            float dz = (i % 2 == 0) ? 0.62f : -0.62f;

            b3BodyDef wheelDef = b3DefaultBodyDef();
            wheelDef.type = b3_dynamicBody;
            wheelDef.name = "wheel";
            wheelDef.position = V3(x0 + dx, wheelRadius, dz);
            wheelDef.rotation = wheelQ;
            b3BodyId wheelId = b3CreateBody(m_worldId, in wheelDef);
            b3CreateHullShape(wheelId, in shapeDef, in *wheelHull);

            b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
            jointDef._base.bodyIdA = m_carId;
            jointDef._base.bodyIdB = wheelId;
            jointDef._base.localFrameA.p = V3(dx, -chassisHeight, dz);
            jointDef._base.localFrameB.q = jointQ;
            jointDef._base.drawScale = 0.4f;
            jointDef.enableMotor = true;
            jointDef.maxMotorTorque = 600.0f;
            jointDef.motorSpeed = -s_driveSpeed / wheelRadius;
            m_wheelJointIds[i] = b3CreateRevoluteJoint(m_worldId, in jointDef);
        }

        b3DestroyHull(wheelHull);
    }

#if false
    // Stop the car after it has passed the last bollard so it does not drive off the ground.
    public override void Step()
    {
        base.Step();

        if (b3Body_GetPosition(m_carId).x > m_lastX + 3.0f)
        {
            for (int i = 0; i < 4; ++i)
            {
                b3RevoluteJoint_SetMotorSpeed(m_wheelJointIds[i], 0.0f);
            }
        }
    }

    public override bool DrawControls()
    {
        UI.SliderInt("Bollards", ref s_count, 2, e_maxBollards);
        UI.SliderFloat("Car speed", ref s_driveSpeed, 1.0f, 8.0f, "%.1f m/s");
        UI.SliderFloat("Hertz", ref s_hertz, 0.5f, 10.0f, "%.1f");
        UI.SliderFloat("Damping", ref s_dampingRatio, 0.0f, 2.0f, "%.1f");
        DrawTextLine("Press R to restart with these settings.");
        return true;
    }
#endif

#if false
    public override void Render()
    {
        DrawTextLine("A car drives over bollards on sprung spherical joints. Spring target: upright.");
        DrawTextLine("Bollard twist is pinned from 180 degrees (first) down to 0 (last).");
        DrawTextLine("Expected: every bollard springs back up. Actual: the more twist, the less it recovers.");

        for (int i = 0; i < m_count; ++i)
        {
            ref readonly Bollard bollard = ref m_bollards[i];

            b3Quat q = b3Body_GetRotation(bollard.bodyId);

            // tilt is the angle between the bollard axis and world up
            b3Vec3 axis = b3RotateVector(q, b3Vec3_axisZ);
            float tilt = B3_RAD_TO_DEG * MathF.Acos(b3ClampFloat(axis.y, -1.0f, 1.0f));
            b3HexColor color = tilt < 5.0f ? b3_colorLimeGreen : b3_colorOrangeRed;

            b3Pos top = V3(bollard.pivot.x, bollard.pivot.y + 1.2f, bollard.pivot.z);
            DrawArrow(bollard.pivot, top, MakeColor(b3_colorLightGreen));

            b3Pos labelPoint = V3(bollard.pivot.x, bollard.pivot.y + 1.6f, bollard.pivot.z);
            DrawString3D(labelPoint, MakeColor(color), CFormat.Format("twist %.0f", bollard.twistDegrees));
            labelPoint.y -= 0.25f;
            DrawString3D(labelPoint, MakeColor(color), CFormat.Format("tilt %.0f", tilt));
        }
    }
#endif

    public Bollard[] m_bollards = new Bollard[e_maxBollards];
    public b3BodyId m_carId;
    public b3JointId[] m_wheelJointIds = new b3JointId[4];
    public b3Quat m_frameQ;
    public int m_count;
    public float m_firstX;
    public float m_lastX;
    public float m_spacing = 1.8f;

    // kept across restarts so the sliders take effect when the sample is restarted
    public static int s_count = 19;
    public static float s_driveSpeed = 3.0f;
    public static float s_hertz = 1.5f;
    public static float s_dampingRatio = 0.3f;
}

// meshoptimizer v1.3 (MIT, Arseny Kapoulkine), the functions SBoxGhostCollisions.Remesh calls, ported to C#.
// Sokol.SMeshopt only binds the codec half of meshoptimizer (the native libraries build vertexcodec, indexcodec and
// vertexfilter only), so meshopt_generateVertexRemap, meshopt_remapIndexBuffer, meshopt_remapVertexBuffer,
// meshopt_simplify and meshopt_optimizeVertexFetch are ported here from indexgenerator.cpp, simplifier.cpp and
// vfetchoptimizer.cpp, for 12 byte float3 vertices. meshopt_simplify keeps the code paths reachable without
// attributes, vertex locks or the sparse, prune, permissive, fold, clamped and internal solve options (the sample
// passes meshopt_SimplifyErrorAbsolute only); the lock border and regularize options are kept.
static class Meshopt
{
    public const uint meshopt_SimplifyLockBorder = 1u << 0;
    public const uint meshopt_SimplifyErrorAbsolute = 1u << 2;
    public const uint meshopt_SimplifyRegularize = 1u << 4;
    public const uint meshopt_SimplifyRegularizeLight = 1u << 6;

    const uint kSupportedOptions = meshopt_SimplifyLockBorder | meshopt_SimplifyErrorAbsolute | meshopt_SimplifyRegularize |
                                   meshopt_SimplifyRegularizeLight;

    static uint FloatBits(float f) => BitConverter.SingleToUInt32Bits(f);

    // ── indexgenerator.cpp ──────────────────────────────────────────────────

    static int HashBuckets(int count)
    {
        int buckets = 1;
        while (buckets < count + count / 4)
        {
            buckets *= 2;
        }

        return buckets;
    }

    // MurmurHash2 over the 12 bytes of the vertex
    static uint VertexHash(in b3Vec3 v)
    {
        unchecked
        {
            const uint m = 0x5bd1e995;
            const int r = 24;

            uint h = 0;
            uint k = FloatBits(v.x);
            k *= m;
            k ^= k >> r;
            k *= m;
            h *= m;
            h ^= k;

            k = FloatBits(v.y);
            k *= m;
            k ^= k >> r;
            k *= m;
            h *= m;
            h ^= k;

            k = FloatBits(v.z);
            k *= m;
            k ^= k >> r;
            k *= m;
            h *= m;
            h ^= k;

            return h;
        }
    }

    // memcmp of the 12 bytes
    static bool VertexEqual(in b3Vec3 a, in b3Vec3 b) =>
        FloatBits(a.x) == FloatBits(b.x) && FloatBits(a.y) == FloatBits(b.y) && FloatBits(a.z) == FloatBits(b.z);

    static int VertexHashLookup(uint[] table, int buckets, b3Vec3[] vertices, uint key)
    {
        B3_ASSERT(buckets > 0);
        B3_ASSERT((buckets & (buckets - 1)) == 0);

        uint hashmod = (uint)buckets - 1;
        uint bucket = VertexHash(in vertices[key]) & hashmod;

        for (uint probe = 0; probe <= hashmod; ++probe)
        {
            uint item = table[bucket];

            if (item == ~0u)
            {
                return (int)bucket;
            }

            if (VertexEqual(in vertices[item], in vertices[key]))
            {
                return (int)bucket;
            }

            // hash collision, quadratic probing
            bucket = (bucket + probe + 1) & hashmod;
        }

        B3_ASSERT(false); // Hash table is full, unreachable
        return -1;
    }

    public static int meshopt_generateVertexRemap(uint[] destination, uint[] indices, int index_count, b3Vec3[] vertices,
                                                  int vertex_count)
    {
        Array.Fill(destination, ~0u, 0, vertex_count);

        int table_size = HashBuckets(vertex_count);
        uint[] table = new uint[table_size];
        Array.Fill(table, ~0u);

        uint next_vertex = 0;

        for (int i = 0; i < index_count; ++i)
        {
            uint index = indices[i];
            B3_ASSERT(index < vertex_count);

            if (destination[index] != ~0u)
            {
                continue;
            }

            int entry = VertexHashLookup(table, table_size, vertices, index);

            if (table[entry] == ~0u)
            {
                table[entry] = index;
                destination[index] = next_vertex++;
            }
            else
            {
                B3_ASSERT(destination[table[entry]] != ~0u);
                destination[index] = destination[table[entry]];
            }
        }

        B3_ASSERT(next_vertex <= vertex_count);
        return (int)next_vertex;
    }

    public static void meshopt_remapVertexBuffer(b3Vec3[] destination, b3Vec3[] vertices, int vertex_count, uint[] remap)
    {
        // support in-place remap
        if (destination == vertices)
        {
            vertices = (b3Vec3[])vertices.Clone();
        }

        for (int i = 0; i < vertex_count; ++i)
        {
            if (remap[i] != ~0u)
            {
                B3_ASSERT(remap[i] < vertex_count);
                destination[remap[i]] = vertices[i];
            }
        }
    }

    public static void meshopt_remapIndexBuffer(uint[] destination, uint[] indices, int index_count, uint[] remap)
    {
        for (int i = 0; i < index_count; ++i)
        {
            uint index = indices[i];
            B3_ASSERT(remap[index] != ~0u);

            destination[i] = remap[index];
        }
    }

    // ── vfetchoptimizer.cpp ─────────────────────────────────────────────────

    public static int meshopt_optimizeVertexFetch(b3Vec3[] destination, uint[] indices, int index_count, b3Vec3[] vertices,
                                                  int vertex_count)
    {
        // support in-place optimization
        if (destination == vertices)
        {
            vertices = (b3Vec3[])vertices.Clone();
        }

        // build vertex remap table
        uint[] vertex_remap = new uint[vertex_count];
        Array.Fill(vertex_remap, ~0u);

        uint next_vertex = 0;

        for (int i = 0; i < index_count; ++i)
        {
            uint index = indices[i];
            B3_ASSERT(index < vertex_count);

            ref uint remap = ref vertex_remap[index];

            if (remap == ~0u) // vertex was not added to destination VB
            {
                // add vertex
                destination[next_vertex] = vertices[index];

                remap = next_vertex++;
            }

            // modify indices in place
            indices[i] = remap;
        }

        B3_ASSERT(next_vertex <= vertex_count);

        return (int)next_vertex;
    }

    // ── simplifier.cpp ──────────────────────────────────────────────────────

    struct Edge
    {
        public uint next;
        public uint prev;
    }

    sealed class EdgeAdjacency
    {
        public uint[] offsets;
        public Edge[] data;

        public EdgeAdjacency(int index_count, int vertex_count)
        {
            offsets = new uint[vertex_count + 1];
            data = new Edge[index_count];
        }
    }

    static void UpdateEdgeAdjacency(EdgeAdjacency adjacency, uint[] indices, int index_count, int vertex_count, uint[]? remap)
    {
        int face_count = index_count / 3;
        uint[] offsets = adjacency.offsets; // offsets[1 + v] while filling, as the C uses adjacency.offsets + 1
        Edge[] data = adjacency.data;

        // fill edge counts
        Array.Clear(offsets, 1, vertex_count);

        for (int i = 0; i < index_count; ++i)
        {
            uint v = remap != null ? remap[indices[i]] : indices[i];
            B3_ASSERT(v < vertex_count);

            offsets[1 + v]++;
        }

        // fill offset table
        uint offset = 0;

        for (int i = 0; i < vertex_count; ++i)
        {
            uint count = offsets[1 + i];
            offsets[1 + i] = offset;
            offset += count;
        }

        B3_ASSERT(offset == index_count);

        // fill edge data
        for (int i = 0; i < face_count; ++i)
        {
            uint a = indices[i * 3 + 0], b = indices[i * 3 + 1], c = indices[i * 3 + 2];

            if (remap != null)
            {
                a = remap[a];
                b = remap[b];
                c = remap[c];
            }

            data[offsets[1 + a]].next = b;
            data[offsets[1 + a]].prev = c;
            offsets[1 + a]++;

            data[offsets[1 + b]].next = c;
            data[offsets[1 + b]].prev = a;
            offsets[1 + b]++;

            data[offsets[1 + c]].next = a;
            data[offsets[1 + c]].prev = b;
            offsets[1 + c]++;
        }

        // finalize offsets
        adjacency.offsets[0] = 0;
        B3_ASSERT(adjacency.offsets[vertex_count] == index_count);
    }

    static uint PositionHash(in b3Vec3 v)
    {
        unchecked
        {
            uint x = FloatBits(v.x), y = FloatBits(v.y), z = FloatBits(v.z);

            // replace negative zero with zero
            x = (x == 0x80000000) ? 0 : x;
            y = (y == 0x80000000) ? 0 : y;
            z = (z == 0x80000000) ? 0 : z;

            // scramble bits to make sure that integer coordinates have entropy in lower bits
            x ^= x >> 17;
            y ^= y >> 17;
            z ^= z >> 17;

            // Optimized Spatial Hashing for Collision Detection of Deformable Objects
            return (x * 73856093) ^ (y * 19349663) ^ (z * 83492791);
        }
    }

    static bool PositionEqual(in b3Vec3 lv, in b3Vec3 rv) => lv.x == rv.x && lv.y == rv.y && lv.z == rv.z;

    static void BuildPositionRemap(uint[] remap, uint[] wedge, b3Vec3[] vertex_positions_data, int vertex_count)
    {
        int table_size = HashBuckets(vertex_count);
        uint[] table = new uint[table_size];
        Array.Fill(table, ~0u);

        // build forward remap: for each vertex, which other (canonical) vertex does it map to?
        // we use position equivalence for this, and remap vertices to other existing vertices
        uint hashmod = (uint)table_size - 1;
        for (int i = 0; i < vertex_count; ++i)
        {
            uint index = (uint)i;

            uint bucket = PositionHash(in vertex_positions_data[index]) & hashmod;
            for (uint probe = 0; probe <= hashmod; ++probe)
            {
                uint item = table[bucket];
                if (item == ~0u || PositionEqual(in vertex_positions_data[item], in vertex_positions_data[index]))
                {
                    break;
                }

                // hash collision, quadratic probing
                bucket = (bucket + probe + 1) & hashmod;
            }

            if (table[bucket] == ~0u)
            {
                table[bucket] = index;
            }

            remap[index] = table[bucket];
        }

        // build wedge table: for each vertex, which other vertex is the next wedge that also maps to the same vertex?
        // entries in table form a (cyclic) wedge loop per vertex; for manifold vertices, wedge[i] == remap[i] == i
        for (int i = 0; i < vertex_count; ++i)
        {
            wedge[i] = (uint)i;
        }

        for (int i = 0; i < vertex_count; ++i)
        {
            if (remap[i] != i)
            {
                uint r = remap[i];

                wedge[i] = wedge[r];
                wedge[r] = (uint)i;
            }
        }
    }

    const byte Kind_Manifold = 0; // not on an attribute seam, not on any boundary
    const byte Kind_Border = 1;   // not on an attribute seam, has exactly two open edges
    const byte Kind_Seam = 2;     // on an attribute seam with exactly two attribute seam edges
    const byte Kind_Complex = 3;  // none of the above; these vertices can move as long as all wedges move to the target vertex
    const byte Kind_Fringe = 4;   // complex vertex on a geometric border; can only move to another fringe vertex
    const byte Kind_Locked = 5;   // none of the above; these vertices can't move
    const int Kind_Count = 6;

    // manifold vertices can collapse onto anything
    // border/seam vertices can collapse onto border/seam respectively, or locked
    // complex vertices can collapse onto complex/locked
    // fringe vertices can only collapse onto fringe vertices; border, manifold and complex vertices can collapse onto them
    // a rule of thumb is that collapsing kind A into kind B preserves the kind B in the target vertex
    // for example, while we could collapse Complex into Manifold, this would mean the target vertex isn't Manifold anymore
    static readonly byte[] kCanCollapse =
    {
        1, 1, 1, 1, 1, 1,
        0, 1, 0, 0, 1, 1,
        0, 0, 1, 0, 0, 1,
        0, 0, 0, 1, 1, 1,
        0, 0, 0, 0, 1, 0,
        0, 0, 0, 0, 0, 0,
    };

    // if a vertex is manifold or seam, adjoining edges are guaranteed to have an opposite edge
    // note that for seam edges, the opposite edge isn't present in the attribute-based topology
    // but is present if you consider a position-only mesh variant
    // while many complex collapses have the opposite edge, since complex vertices collapse to the
    // same wedge, keeping opposite edges separate improves the quality by considering both targets
    static readonly byte[] kHasOpposite =
    {
        1, 1, 1, 1, 1, 1,
        1, 0, 1, 0, 0, 0,
        1, 1, 1, 0, 0, 1,
        1, 0, 0, 0, 0, 0,
        1, 0, 0, 0, 0, 0,
        1, 0, 1, 0, 0, 0,
    };

    static bool HasEdge(EdgeAdjacency adjacency, uint a, uint b)
    {
        uint count = adjacency.offsets[a + 1] - adjacency.offsets[a];
        uint edges = adjacency.offsets[a];

        for (uint i = 0; i < count; ++i)
        {
            if (adjacency.data[edges + i].next == b)
            {
                return true;
            }
        }

        return false;
    }

    static void ClassifyVertices(byte[] result, uint[] loop, uint[] loopback, int vertex_count, EdgeAdjacency adjacency,
                                 uint[] remap, uint[] wedge, uint options)
    {
        Array.Fill(loop, ~0u, 0, vertex_count);
        Array.Fill(loopback, ~0u, 0, vertex_count);

        // incoming & outgoing open edges: ~0u if no open edges, i if there are more than 1
        // note that this is the same data as required in loop[] arrays; loop[] data is only used for border/seam by default
        // in permissive mode we also use it to guide complex-complex collapses, so we fill it for all vertices
        uint[] openinc = loopback;
        uint[] openout = loop;

        for (int i = 0; i < vertex_count; ++i)
        {
            uint vertex = (uint)i;

            uint count = adjacency.offsets[vertex + 1] - adjacency.offsets[vertex];
            uint edges = adjacency.offsets[vertex];

            for (uint j = 0; j < count; ++j)
            {
                uint target = adjacency.data[edges + j].next;

                if (target == vertex)
                {
                    // degenerate triangles have two distinct edges instead of three, and the self edge
                    // is bi-directional by definition; this can break border/seam classification by "closing"
                    // the open edge from another triangle and falsely marking the vertex as manifold
                    // instead we mark the vertex as having >1 open edges which turns it into locked/complex
                    openinc[vertex] = openout[vertex] = vertex;
                }
                else if (!HasEdge(adjacency, target, vertex))
                {
                    openinc[target] = (openinc[target] == ~0u) ? vertex : target;
                    openout[vertex] = (openout[vertex] == ~0u) ? target : vertex;
                }
            }
        }

        for (int i = 0; i < vertex_count; ++i)
        {
            if (remap[i] == i)
            {
                if (wedge[i] == i)
                {
                    // no attribute seam, need to check if it's manifold
                    uint openi = openinc[i], openo = openout[i];

                    // note: we classify any vertices with no open edges as manifold
                    // this is technically incorrect - if 4 triangles share an edge, we'll classify vertices as manifold
                    // it's unclear if this is a problem in practice
                    if (openi == ~0u && openo == ~0u)
                    {
                        result[i] = Kind_Manifold;
                    }
                    else if (openi != ~0u && openo != ~0u && remap[openi] == remap[openo] && openi != i)
                    {
                        // classify half-seams as seams (the branch below would mis-classify them as borders)
                        // half-seam is a single vertex that connects to both vertices of a potential seam
                        // treating these as seams allows collapsing the "full" seam vertex onto them
                        result[i] = Kind_Seam;
                    }
                    else if (openi != i && openo != i)
                    {
                        result[i] = Kind_Border;
                    }
                    else
                    {
                        result[i] = Kind_Locked;
                    }
                }
                else if (wedge[wedge[i]] == i)
                {
                    // attribute seam; need to distinguish between Seam and Locked
                    uint w = wedge[i];
                    uint openiv = openinc[i], openov = openout[i];
                    uint openiw = openinc[w], openow = openout[w];

                    // seam should have one open half-edge for each vertex, and the edges need to "connect" - point to the same vertex post-remap
                    if (openiv != ~0u && openiv != i && openov != ~0u && openov != i &&
                        openiw != ~0u && openiw != w && openow != ~0u && openow != w &&
                        remap[openiv] == remap[openow] && remap[openov] == remap[openiw] && remap[openiv] != remap[openov])
                    {
                        result[i] = Kind_Seam;
                    }
                    else
                    {
                        // mismatched seam endpoints or disconnected seam; we don't have classification available
                        result[i] = Kind_Locked;
                    }
                }
                else
                {
                    // more than one vertex maps to this one; we don't have classification available
                    result[i] = Kind_Locked;
                }
            }
            else
            {
                B3_ASSERT(remap[i] < i);

                result[i] = result[remap[i]];
            }
        }

        if ((options & meshopt_SimplifyLockBorder) != 0)
        {
            for (int i = 0; i < vertex_count; ++i)
            {
                if (result[i] == Kind_Border || result[i] == Kind_Fringe)
                {
                    result[i] = Kind_Locked;
                }
            }
        }
    }

    static float RescalePositions(b3Vec3[] result, b3Vec3[] vertex_positions_data, int vertex_count)
    {
        float minx = FLT_MAX, miny = FLT_MAX, minz = FLT_MAX;
        float maxx = -FLT_MAX, maxy = -FLT_MAX, maxz = -FLT_MAX;

        for (int i = 0; i < vertex_count; ++i)
        {
            b3Vec3 v = vertex_positions_data[i];

            result[i] = v;

            minx = minx > v.x ? v.x : minx;
            maxx = maxx < v.x ? v.x : maxx;
            miny = miny > v.y ? v.y : miny;
            maxy = maxy < v.y ? v.y : maxy;
            minz = minz > v.z ? v.z : minz;
            maxz = maxz < v.z ? v.z : maxz;
        }

        float extent = 0.0f;

        extent = (maxx - minx) < extent ? extent : (maxx - minx);
        extent = (maxy - miny) < extent ? extent : (maxy - miny);
        extent = (maxz - minz) < extent ? extent : (maxz - minz);

        float scale = extent == 0 ? 0.0f : 1.0f / extent;

        for (int i = 0; i < vertex_count; ++i)
        {
            result[i].x = (result[i].x - minx) * scale;
            result[i].y = (result[i].y - miny) * scale;
            result[i].z = (result[i].z - minz) * scale;
        }

        return extent;
    }

    struct Quadric
    {
        // a00*x^2 + a11*y^2 + a22*z^2 + 2*a10*xy + 2*a20*xz + 2*a21*yz + 2*b0*x + 2*b1*y + 2*b2*z + c
        public float a00, a11, a22;
        public float a10, a20, a21;
        public float b0, b1, b2, c;
        public float w;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct Collapse
    {
        [FieldOffset(0)] public uint v0;
        [FieldOffset(4)] public uint v1;

        // union { bidi, error, errorui }
        [FieldOffset(8)] public uint bidi;
        [FieldOffset(8)] public float error;
        [FieldOffset(8)] public uint errorui;
    }

    static float Normalize(ref b3Vec3 v)
    {
        float length = MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);

        if (length > 0)
        {
            v.x /= length;
            v.y /= length;
            v.z /= length;
        }

        return length;
    }

    static void QuadricAdd(ref Quadric Q, in Quadric R)
    {
        Q.a00 += R.a00;
        Q.a11 += R.a11;
        Q.a22 += R.a22;
        Q.a10 += R.a10;
        Q.a20 += R.a20;
        Q.a21 += R.a21;
        Q.b0 += R.b0;
        Q.b1 += R.b1;
        Q.b2 += R.b2;
        Q.c += R.c;
        Q.w += R.w;
    }

    static float QuadricEval(in Quadric Q, in b3Vec3 v)
    {
        float rx = (Q.b0 + Q.a10 * v.y) * 2.0f;
        float ry = (Q.b1 + Q.a21 * v.z) * 2.0f;
        float rz = (Q.b2 + Q.a20 * v.x) * 2.0f;

        rx += Q.a00 * v.x;
        ry += Q.a11 * v.y;
        rz += Q.a22 * v.z;

        return Q.c + rx * v.x + ry * v.y + rz * v.z;
    }

    static float QuadricError(in Quadric Q, in b3Vec3 v)
    {
        float r = QuadricEval(in Q, in v);
        float s = Q.w == 0.0f ? 0.0f : 1.0f / Q.w;

        return MathF.Abs(r) * s;
    }

    static void QuadricFromPlane(out Quadric Q, float a, float b, float c, float d, float w)
    {
        float aw = a * w;
        float bw = b * w;
        float cw = c * w;
        float dw = d * w;

        Q.a00 = a * aw;
        Q.a11 = b * bw;
        Q.a22 = c * cw;
        Q.a10 = a * bw;
        Q.a20 = a * cw;
        Q.a21 = b * cw;
        Q.b0 = a * dw;
        Q.b1 = b * dw;
        Q.b2 = c * dw;
        Q.c = d * dw;
        Q.w = w;
    }

    static void QuadricFromPoint(out Quadric Q, float x, float y, float z, float w)
    {
        Q.a00 = Q.a11 = Q.a22 = w;
        Q.a10 = Q.a20 = Q.a21 = 0;
        Q.b0 = -x * w;
        Q.b1 = -y * w;
        Q.b2 = -z * w;
        Q.c = (x * x + y * y + z * z) * w;
        Q.w = w;
    }

    static void QuadricFromTriangle(out Quadric Q, in b3Vec3 p0, in b3Vec3 p1, in b3Vec3 p2, float weight)
    {
        b3Vec3 p10 = V3(p1.x - p0.x, p1.y - p0.y, p1.z - p0.z);
        b3Vec3 p20 = V3(p2.x - p0.x, p2.y - p0.y, p2.z - p0.z);

        // normal = cross(p1 - p0, p2 - p0)
        b3Vec3 normal = V3(p10.y * p20.z - p10.z * p20.y, p10.z * p20.x - p10.x * p20.z, p10.x * p20.y - p10.y * p20.x);
        float area = Normalize(ref normal);

        float distance = normal.x * p0.x + normal.y * p0.y + normal.z * p0.z;

        // we use sqrtf(area) so that the error is scaled linearly; this tends to improve silhouettes
        QuadricFromPlane(out Q, normal.x, normal.y, normal.z, -distance, MathF.Sqrt(area) * weight);
    }

    static void QuadricFromTriangleEdge(out Quadric Q, in b3Vec3 p0, in b3Vec3 p1, in b3Vec3 p2, float weight)
    {
        b3Vec3 p10 = V3(p1.x - p0.x, p1.y - p0.y, p1.z - p0.z);

        // edge length; keep squared length around for projection correction
        float lengthsq = p10.x * p10.x + p10.y * p10.y + p10.z * p10.z;
        float length = MathF.Sqrt(lengthsq);

        // p20p = length of projection of p2-p0 onto p1-p0; note that p10 is unnormalized so we need to correct it later
        b3Vec3 p20 = V3(p2.x - p0.x, p2.y - p0.y, p2.z - p0.z);
        float p20p = p20.x * p10.x + p20.y * p10.y + p20.z * p10.z;

        // perp = perpendicular vector from p2 to line segment p1-p0
        // note: since p10 is unnormalized we need to correct the projection; we scale p20 instead to take advantage of normalize below
        b3Vec3 perp = V3(p20.x * lengthsq - p10.x * p20p, p20.y * lengthsq - p10.y * p20p, p20.z * lengthsq - p10.z * p20p);
        Normalize(ref perp);

        float distance = perp.x * p0.x + perp.y * p0.y + perp.z * p0.z;

        // note: the weight is scaled linearly with edge length; this has to match the triangle weight
        QuadricFromPlane(out Q, perp.x, perp.y, perp.z, -distance, length * weight);
    }

    static void FillFaceQuadrics(Quadric[] vertex_quadrics, uint[] indices, int index_count, b3Vec3[] vertex_positions, uint[] remap)
    {
        for (int i = 0; i < index_count; i += 3)
        {
            uint i0 = indices[i + 0];
            uint i1 = indices[i + 1];
            uint i2 = indices[i + 2];

            QuadricFromTriangle(out Quadric Q, in vertex_positions[i0], in vertex_positions[i1], in vertex_positions[i2], 1.0f);

            QuadricAdd(ref vertex_quadrics[remap[i0]], in Q);
            QuadricAdd(ref vertex_quadrics[remap[i1]], in Q);
            QuadricAdd(ref vertex_quadrics[remap[i2]], in Q);
        }
    }

    static void FillVertexQuadrics(Quadric[] vertex_quadrics, b3Vec3[] vertex_positions, int vertex_count, uint[] remap, uint options)
    {
        // by default, we use a very small weight to improve triangulation and numerical stability without affecting the shape or error
        float factor = (options & meshopt_SimplifyRegularizeLight) != 0 ? 1e-2f
                     : ((options & meshopt_SimplifyRegularize) != 0 ? 1e-1f : 1e-7f);

        for (int i = 0; i < vertex_count; ++i)
        {
            if (remap[i] != i)
            {
                continue;
            }

            b3Vec3 p = vertex_positions[i];
            float w = vertex_quadrics[i].w * factor;

            QuadricFromPoint(out Quadric Q, p.x, p.y, p.z, w);

            QuadricAdd(ref vertex_quadrics[i], in Q);
        }
    }

    static readonly int[] s_edgeNext = { 1, 2, 0, 1 };

    static void FillEdgeQuadrics(Quadric[] vertex_quadrics, uint[] indices, int index_count, b3Vec3[] vertex_positions, uint[] remap,
                                 byte[] vertex_kind, uint[] loop, uint[] loopback)
    {
        int[] next = s_edgeNext;

        for (int i = 0; i < index_count; i += 3)
        {
            for (int e = 0; e < 3; ++e)
            {
                uint i0 = indices[i + e];
                uint i1 = indices[i + next[e]];

                byte k0 = vertex_kind[i0];
                byte k1 = vertex_kind[i1];

                // early out: manifold vertices never lie on a border
                if (k0 == Kind_Manifold || k1 == Kind_Manifold)
                {
                    continue;
                }

                // one of the vertices must be border/seam/fringe; additional checks help validate the border
                if (k0 != Kind_Border && k0 != Kind_Seam && k0 != Kind_Fringe && k1 != Kind_Border && k1 != Kind_Seam && k1 != Kind_Fringe)
                {
                    continue;
                }

                // if i0/i1 are border/seam we check if they are on the same edge loop
                // note that we need to add the error even for edges that connect e.g. border & locked
                // if we don't do that, the adjacent border->border edge won't have correct errors for corners
                if ((k0 == Kind_Border || k0 == Kind_Seam) && loop[i0] != i1)
                {
                    continue;
                }

                if ((k1 == Kind_Border || k1 == Kind_Seam) && loopback[i1] != i0)
                {
                    continue;
                }

                // fringe vertices don't have proper edge loops, so we need to add edge quadrics to fringe-fringe or fringe-locked edges
                // note that border-fringe edges are still processed, guarded by the loop check above
                if ((k0 == Kind_Fringe || k1 == Kind_Fringe) && (k0 == Kind_Complex || k1 == Kind_Complex))
                {
                    continue;
                }

                uint i2 = indices[i + next[e + 1]];

                // we try hard to maintain border edge geometry; seam edges can move more freely
                // due to topological restrictions on collapses, seam quadrics slightly improve collapse structure but aren't critical
                const float kEdgeWeightSeam = 0.5f; // applied twice due to opposite edges
                const float kEdgeWeightBorder = 10.0f;

                float edgeWeight = (k0 == Kind_Seam || k1 == Kind_Seam) ? kEdgeWeightSeam : kEdgeWeightBorder;

                QuadricFromTriangleEdge(out Quadric Q, in vertex_positions[i0], in vertex_positions[i1], in vertex_positions[i2], edgeWeight);

                QuadricFromTriangle(out Quadric QT, in vertex_positions[i0], in vertex_positions[i1], in vertex_positions[i2], edgeWeight);

                // mix edge quadric with triangle quadric to stabilize collapses in both directions; both quadrics inherit edge weight so that their error is added
                QT.w = 0;
                QuadricAdd(ref Q, in QT);

                QuadricAdd(ref vertex_quadrics[remap[i0]], in Q);
                QuadricAdd(ref vertex_quadrics[remap[i1]], in Q);
            }
        }
    }

    // does triangle ABC flip when C is replaced with D?
    static bool HasTriangleFlip(in b3Vec3 a, in b3Vec3 b, in b3Vec3 c, in b3Vec3 d)
    {
        b3Vec3 eb = V3(b.x - a.x, b.y - a.y, b.z - a.z);
        b3Vec3 ec = V3(c.x - a.x, c.y - a.y, c.z - a.z);
        b3Vec3 ed = V3(d.x - a.x, d.y - a.y, d.z - a.z);

        b3Vec3 nbc = V3(eb.y * ec.z - eb.z * ec.y, eb.z * ec.x - eb.x * ec.z, eb.x * ec.y - eb.y * ec.x);
        b3Vec3 nbd = V3(eb.y * ed.z - eb.z * ed.y, eb.z * ed.x - eb.x * ed.z, eb.x * ed.y - eb.y * ed.x);

        float ndp = nbc.x * nbd.x + nbc.y * nbd.y + nbc.z * nbd.z;
        float abc = nbc.x * nbc.x + nbc.y * nbc.y + nbc.z * nbc.z;
        float abd = nbd.x * nbd.x + nbd.y * nbd.y + nbd.z * nbd.z;

        // scale is cos(angle); somewhat arbitrarily set to ~75 degrees
        // note that the "pure" check is ndp <= 0 (90 degree cutoff) but that allows flipping through a series of close-to-90 collapses
        return ndp <= 0.25f * MathF.Sqrt(abc * abd);
    }

    static bool HasTriangleFlips(EdgeAdjacency adjacency, b3Vec3[] vertex_positions, uint[] collapse_remap, uint i0, uint i1)
    {
        B3_ASSERT(collapse_remap[i0] == i0);
        B3_ASSERT(collapse_remap[i1] == i1);

        ref readonly b3Vec3 v0 = ref vertex_positions[i0];
        ref readonly b3Vec3 v1 = ref vertex_positions[i1];

        uint edges = adjacency.offsets[i0];
        uint count = adjacency.offsets[i0 + 1] - adjacency.offsets[i0];

        for (uint i = 0; i < count; ++i)
        {
            uint a = collapse_remap[adjacency.data[edges + i].next];
            uint b = collapse_remap[adjacency.data[edges + i].prev];

            // skip triangles that will get collapsed by i0->i1 collapse or already got collapsed previously
            if (a == i1 || b == i1 || a == b)
            {
                continue;
            }

            // early-out when at least one triangle flips due to a collapse
            if (HasTriangleFlip(in vertex_positions[a], in vertex_positions[b], in v0, in v1))
            {
                return true;
            }
        }

        return false;
    }

    static int BoundEdgeCollapses(EdgeAdjacency adjacency, int vertex_count, int index_count, byte[] vertex_kind)
    {
        int dual_count = 0;

        for (int i = 0; i < vertex_count; ++i)
        {
            byte k = vertex_kind[i];
            uint e = adjacency.offsets[i + 1] - adjacency.offsets[i];

            dual_count += (k == Kind_Manifold || k == Kind_Seam) ? (int)e : 0;
        }

        B3_ASSERT(dual_count <= index_count);

        // pad capacity by 3 so that we can check for overflow once per triangle instead of once per edge
        return (index_count - dual_count / 2) + 3;
    }

    static readonly int[] s_collapseNext = { 1, 2, 0 };

    static int PickEdgeCollapses(Collapse[] collapses, int collapse_capacity, uint[] indices, int index_count, uint[] remap,
                                 byte[] vertex_kind, uint[] loop, uint[] loopback)
    {
        int[] next = s_collapseNext;
        int collapse_count = 0;

        for (int i = 0; i < index_count; i += 3)
        {
            // this should never happen as boundEdgeCollapses should give an upper bound for the collapse count, but in an unlikely event it does we can just drop extra collapses
            if (collapse_count + 3 > collapse_capacity)
            {
                break;
            }

            for (int e = 0; e < 3; ++e)
            {
                uint i0 = indices[i + e];
                uint i1 = indices[i + next[e]];

                // this can happen either when input has a zero-length edge, or when we perform collapses for complex
                // topology w/seams and collapse a manifold vertex that connects to both wedges onto one of them
                // we leave edges like this alone since they may be important for preserving mesh integrity
                if (remap[i0] == remap[i1])
                {
                    continue;
                }

                byte k0 = vertex_kind[i0];
                byte k1 = vertex_kind[i1];

                // the edge has to be collapsible in at least one direction
                if ((kCanCollapse[k0 * Kind_Count + k1] | kCanCollapse[k1 * Kind_Count + k0]) == 0)
                {
                    continue;
                }

                // manifold and seam edges should occur twice (i0->i1 and i1->i0) - skip redundant edges
                if (kHasOpposite[k0 * Kind_Count + k1] != 0 && remap[i1] > remap[i0])
                {
                    continue;
                }

                // two vertices are on a border or a seam, but there's no direct edge between them
                // this indicates that they belong to two different edge loops and we should not collapse this edge
                // loop[] and loopback[] track half edges so we only need to check one of them
                if ((k0 == Kind_Border || k0 == Kind_Seam) && k1 != Kind_Manifold && loop[i0] != i1)
                {
                    continue;
                }
                if ((k1 == Kind_Border || k1 == Kind_Seam) && k0 != Kind_Manifold && loopback[i1] != i0)
                {
                    continue;
                }

                // edge can be collapsed in either direction - we will pick the one with minimum error
                // note: we evaluate error later during collapse ranking, here we just tag the edge as bidirectional
                if ((kCanCollapse[k0 * Kind_Count + k1] & kCanCollapse[k1 * Kind_Count + k0]) != 0)
                {
                    Collapse c = default;
                    c.v0 = i0;
                    c.v1 = i1;
                    c.bidi = 1;
                    collapses[collapse_count++] = c;
                }
                else
                {
                    // edge can only be collapsed in one direction
                    uint e0 = kCanCollapse[k0 * Kind_Count + k1] != 0 ? i0 : i1;
                    uint e1 = kCanCollapse[k0 * Kind_Count + k1] != 0 ? i1 : i0;

                    Collapse c = default;
                    c.v0 = e0;
                    c.v1 = e1;
                    c.bidi = 0;
                    collapses[collapse_count++] = c;
                }
            }
        }

        return collapse_count;
    }

    static void RankEdgeCollapses(Collapse[] collapses, int collapse_count, b3Vec3[] vertex_positions, Quadric[] vertex_quadrics,
                                  uint[] remap)
    {
        for (int i = 0; i < collapse_count; ++i)
        {
            ref Collapse c = ref collapses[i];

            uint i0 = c.v0;
            uint i1 = c.v1;
            bool bidi = c.bidi != 0;

            float ei = QuadricError(in vertex_quadrics[remap[i0]], in vertex_positions[i1]);
            float ej = bidi ? QuadricError(in vertex_quadrics[remap[i1]], in vertex_positions[i0]) : FLT_MAX;

            // pick edge direction with minimal error (branchless)
            bool rev = bidi & (ej < ei);

            c.v0 = rev ? i1 : i0;
            c.v1 = rev ? i0 : i1;
            c.error = ej < ei ? ej : ei;
        }
    }

    static void SortEdgeCollapses(uint[] sort_order, Collapse[] collapses, int collapse_count)
    {
        // we use counting sort to order collapses by error; since the exact sort order is not as critical,
        // only top 12 bits of exponent+mantissa (8 bits of exponent and 4 bits of mantissa) are used.
        // to avoid excessive stack usage, we clamp the exponent range as collapses with errors much higher than 1 are not useful.
        const int sort_bits = 12;
        const uint sort_bins = 2048 + 512; // exponent range [-127, 32)

        // fill histogram for counting sort
        Span<uint> histogram = stackalloc uint[(int)sort_bins];
        histogram.Clear();

        for (int i = 0; i < collapse_count; ++i)
        {
            // skip sign bit since error is non-negative
            uint error = collapses[i].errorui;
            uint key = (error << 1) >> (32 - sort_bits);
            key = key < sort_bins ? key : sort_bins - 1;

            histogram[(int)key]++;
        }

        // compute offsets based on histogram data
        uint histogram_sum = 0;

        for (int i = 0; i < sort_bins; ++i)
        {
            uint count = histogram[i];
            histogram[i] = histogram_sum;
            histogram_sum += count;
        }

        B3_ASSERT(histogram_sum == collapse_count);

        // compute sort order based on offsets
        for (int i = 0; i < collapse_count; ++i)
        {
            // skip sign bit since error is non-negative
            uint error = collapses[i].errorui;
            uint key = (error << 1) >> (32 - sort_bits);
            key = key < sort_bins ? key : sort_bins - 1;

            sort_order[histogram[(int)key]++] = (uint)i;
        }
    }

    static int PerformEdgeCollapses(uint[] collapse_remap, byte[] collapse_locked, Collapse[] collapses, int collapse_count,
                                    uint[] collapse_order, uint[] remap, uint[] wedge, byte[] vertex_kind, uint[] loop,
                                    uint[] loopback, b3Vec3[] vertex_positions, EdgeAdjacency adjacency,
                                    int triangle_collapse_goal, float error_limit, ref float result_error)
    {
        int edge_collapses = 0;
        int triangle_collapses = 0;

        // most collapses remove 2 triangles; use this to establish a bound on the pass in terms of error limit
        // note that edge_collapse_goal is an estimate; triangle_collapse_goal will be used to actually limit collapses
        int edge_collapse_goal = triangle_collapse_goal / 2;

        for (int i = 0; i < collapse_count; ++i)
        {
            ref readonly Collapse c = ref collapses[collapse_order[i]];

            if (c.error > error_limit)
            {
                break;
            }

            if (triangle_collapses >= triangle_collapse_goal)
            {
                break;
            }

            // we limit the error in each pass based on the error of optimal last collapse; since many collapses will be locked
            // as they will share vertices with other successful collapses, we need to increase the acceptable error by some factor
            float error_goal = edge_collapse_goal < collapse_count ? 1.5f * collapses[collapse_order[edge_collapse_goal]].error : FLT_MAX;

            // on average, each collapse is expected to lock 6 other collapses; to avoid degenerate passes on meshes with odd
            // topology, we only abort if we got over 1/6 collapses accordingly.
            if (c.error > error_goal && c.error > result_error && triangle_collapses > triangle_collapse_goal / 6)
            {
                break;
            }

            uint i0 = c.v0;
            uint i1 = c.v1;

            uint r0 = remap[i0];
            uint r1 = remap[i1];

            byte kind = vertex_kind[i0];

            // we don't collapse vertices that had source or target vertex involved in a collapse
            // it's important to not move the vertices twice since it complicates the tracking/remapping logic
            // it's important to not move other vertices towards a moved vertex to preserve error since we don't re-rank collapses mid-pass
            if ((collapse_locked[r0] | collapse_locked[r1]) != 0)
            {
                continue;
            }

            if (HasTriangleFlips(adjacency, vertex_positions, collapse_remap, r0, r1))
            {
                // adjust collapse goal since this collapse is invalid and shouldn't factor into error goal
                edge_collapse_goal++;

                continue;
            }

            B3_ASSERT(collapse_remap[r0] == r0);
            B3_ASSERT(collapse_remap[r1] == r1);

            if (kind == Kind_Complex || kind == Kind_Fringe)
            {
                collapse_remap[i0] = i1;

                // remap all vertices in the complex to the target vertex, using the same ranking that we used to evaluate the collapses
                for (uint v = wedge[i0]; v != i0; v = wedge[v])
                {
                    collapse_remap[v] = GetComplexTarget(v, i1, remap, loop, loopback);
                }
            }
            else if (kind == Kind_Seam)
            {
                // for seam collapses we need to move the seam pair together; this is a bit tricky since we need to rely on edge loops as target vertex may be locked (and thus have more than two wedges)
                uint s0 = wedge[i0];
                uint s1 = loop[i0] == i1 ? loopback[s0] : loop[s0];
                B3_ASSERT(wedge[s0] == i0); // s0 may be equal to i0 for half-seams
                B3_ASSERT(s1 != ~0u && remap[s1] == r1);

                // note: this should never happen due to the assertion above, but when disabled if we ever hit this case we'll get a memory safety issue; for now play it safe
                s1 = (s1 != ~0u) ? s1 : wedge[i1];

                collapse_remap[i0] = i1;
                collapse_remap[s0] = s1;
            }
            else
            {
                B3_ASSERT(wedge[i0] == i0);

                collapse_remap[i0] = i1;
            }

            // note: we technically don't need to lock r1 if it's a locked vertex, as it can't move and its quadric won't be used
            // however, this results in slightly worse error on some meshes because the locked collapses get an unfair advantage wrt scheduling
            collapse_locked[r0] = 1;
            collapse_locked[r1] = 1;

            // border edges collapse 1 triangle, other edges collapse 2 or more
            // fringe edges often collapse 1 but may also collapse 2 because they don't respect loops, so we conservatively assume 2
            triangle_collapses += (kind == Kind_Border) ? 1 : 2;
            edge_collapses++;

            result_error = result_error < c.error ? c.error : result_error;
        }

        return edge_collapses;
    }

    static uint GetComplexTarget(uint v, uint target, uint[] remap, uint[] loop, uint[] loopback)
    {
        uint r = remap[target];

        // use loop metadata to guide complex collapses towards the correct wedge
        // this works for edges on attribute discontinuities because loop/loopback track the single half-edge without a pair, similar to seams
        if (loop[v] != ~0u && remap[loop[v]] == r)
        {
            return loop[v];
        }
        else if (loopback[v] != ~0u && remap[loopback[v]] == r)
        {
            return loopback[v];
        }
        else
        {
            return target;
        }
    }

    static void UpdateQuadrics(uint[] collapse_remap, int vertex_count, Quadric[] vertex_quadrics, uint[] remap)
    {
        for (int i = 0; i < vertex_count; ++i)
        {
            if (collapse_remap[i] == i)
            {
                continue;
            }

            uint i0 = (uint)i;
            uint i1 = collapse_remap[i];

            uint r0 = remap[i0];
            uint r1 = remap[i1];

            // ensure we only update vertex_quadrics once: primary vertex must be moved if any wedge is moved
            if (i0 == r0)
            {
                QuadricAdd(ref vertex_quadrics[r1], in vertex_quadrics[r0]);
            }
        }
    }

    static int RemapIndexBuffer(uint[] indices, int index_count, uint[] collapse_remap, uint[] remap)
    {
        int write = 0;

        for (int i = 0; i < index_count; i += 3)
        {
            uint v0 = collapse_remap[indices[i + 0]];
            uint v1 = collapse_remap[indices[i + 1]];
            uint v2 = collapse_remap[indices[i + 2]];

            // we never move the vertex twice during a single pass
            B3_ASSERT(collapse_remap[v0] == v0);
            B3_ASSERT(collapse_remap[v1] == v1);
            B3_ASSERT(collapse_remap[v2] == v2);

            // collapse zero area triangles even if they are not topologically degenerate
            // this is required to cleanup manifold->seam collapses when a vertex is collapsed onto a seam pair
            // as well as complex collapses and some other cases where cross wedge collapses are performed
            uint r0 = remap[v0];
            uint r1 = remap[v1];
            uint r2 = remap[v2];

            if (r0 != r1 && r0 != r2 && r1 != r2)
            {
                indices[write + 0] = v0;
                indices[write + 1] = v1;
                indices[write + 2] = v2;
                write += 3;
            }
        }

        return write;
    }

    static void RemapEdgeLoops(uint[] loop, int vertex_count, uint[] collapse_remap)
    {
        for (int i = 0; i < vertex_count; ++i)
        {
            // note: this is a no-op for vertices that were remapped
            // ideally we would clear the loop entries for those for consistency, even though they aren't going to be used
            // however, the remapping process needs loop information for remapped vertices, so this would require a separate pass
            if (loop[i] != ~0u)
            {
                uint l = loop[i];
                uint r = collapse_remap[l];

                // i == r is a special case when the seam edge is collapsed in a direction opposite to where loop goes
                if (i == r)
                {
                    loop[i] = (loop[l] != ~0u) ? collapse_remap[loop[l]] : ~0u;
                }
                else
                {
                    loop[i] = r;
                }
            }
        }
    }

    public static int meshopt_simplify(uint[] destination, uint[] indices, int index_count, b3Vec3[] vertex_positions_data,
                                       int vertex_count, int target_index_count, float target_error, uint options)
    {
        B3_ASSERT(index_count % 3 == 0);
        B3_ASSERT(target_index_count <= index_count);
        B3_ASSERT(target_error >= 0);
        B3_ASSERT((options & ~kSupportedOptions) == 0);

        uint[] result = destination;
        if (result != indices)
        {
            Array.Copy(indices, result, index_count);
        }

        // build adjacency information
        EdgeAdjacency adjacency = new EdgeAdjacency(index_count, vertex_count);
        UpdateEdgeAdjacency(adjacency, result, index_count, vertex_count, null);

        // build position remap that maps each vertex to the one with identical position
        // wedge table stores next vertex with identical position for each vertex
        uint[] remap = new uint[vertex_count];
        uint[] wedge = new uint[vertex_count];
        BuildPositionRemap(remap, wedge, vertex_positions_data, vertex_count);

        // classify vertices; vertex kind determines collapse rules, see kCanCollapse
        byte[] vertex_kind = new byte[vertex_count];
        uint[] loop = new uint[vertex_count];
        uint[] loopback = new uint[vertex_count];
        ClassifyVertices(vertex_kind, loop, loopback, vertex_count, adjacency, remap, wedge, options);

        b3Vec3[] vertex_positions = new b3Vec3[vertex_count];
        float vertex_scale = RescalePositions(vertex_positions, vertex_positions_data, vertex_count);

        Quadric[] vertex_quadrics = new Quadric[vertex_count];

        FillFaceQuadrics(vertex_quadrics, result, index_count, vertex_positions, remap);
        FillVertexQuadrics(vertex_quadrics, vertex_positions, vertex_count, remap, options);
        FillEdgeQuadrics(vertex_quadrics, result, index_count, vertex_positions, remap, vertex_kind, loop, loopback);

        int collapse_capacity = BoundEdgeCollapses(adjacency, vertex_count, index_count, vertex_kind);

        Collapse[] edge_collapses = new Collapse[collapse_capacity];
        uint[] collapse_order = new uint[collapse_capacity];
        uint[] collapse_remap = new uint[vertex_count];
        byte[] collapse_locked = new byte[vertex_count];

        int result_count = index_count;
        float result_error = 0;

        // target_error input is linear; we need to adjust it to match quadricError units
        float error_scale = (options & meshopt_SimplifyErrorAbsolute) != 0 ? vertex_scale : 1.0f;
        float error_limit = (target_error * target_error) / (error_scale * error_scale);

        while (result_count > target_index_count)
        {
            // note: throughout the simplification process adjacency structure reflects welded topology for result-in-progress
            UpdateEdgeAdjacency(adjacency, result, result_count, vertex_count, remap);

            int edge_collapse_count = PickEdgeCollapses(edge_collapses, collapse_capacity, result, result_count, remap, vertex_kind, loop,
                                                        loopback);
            B3_ASSERT(edge_collapse_count <= collapse_capacity);

            // no edges can be collapsed any more due to topology restrictions
            if (edge_collapse_count == 0)
            {
                break;
            }

            RankEdgeCollapses(edge_collapses, edge_collapse_count, vertex_positions, vertex_quadrics, remap);

            SortEdgeCollapses(collapse_order, edge_collapses, edge_collapse_count);

            int triangle_collapse_goal = (result_count - target_index_count) / 3;

            for (int i = 0; i < vertex_count; ++i)
            {
                collapse_remap[i] = (uint)i;
            }

            Array.Clear(collapse_locked);

            int collapses = PerformEdgeCollapses(collapse_remap, collapse_locked, edge_collapses, edge_collapse_count, collapse_order,
                                                 remap, wedge, vertex_kind, loop, loopback, vertex_positions, adjacency,
                                                 triangle_collapse_goal, error_limit, ref result_error);

            // no edges can be collapsed any more due to hitting the error limit or triangle collapse limit
            if (collapses == 0)
            {
                break;
            }

            UpdateQuadrics(collapse_remap, vertex_count, vertex_quadrics, remap);

            // note: we update loops following edge collapses, but after this we might still have stale loop data
            // this can happen when a triangle with a loop edge gets collapsed along a non-loop edge
            // that works since a loop that points to a vertex that is no longer connected is not affecting collapse logic
            RemapEdgeLoops(loop, vertex_count, collapse_remap);
            RemapEdgeLoops(loopback, vertex_count, collapse_remap);

            result_count = RemapIndexBuffer(result, result_count, collapse_remap, remap);
        }

        return result_count;
    }
}

static class SampleIssuesRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Issues", "Crash", c => new Crash(c));
        SampleRegistry.RegisterSample("Issues", "Multiple Prismatic", c => new MultiplePrismatic(c));
        SampleRegistry.RegisterSample("Issues", "Hull Crash", c => new HullCrash(c));
        SampleRegistry.RegisterSample("Issues", "Thin Slab Hull", c => new ThinSlabHull(c));
        SampleRegistry.RegisterSample("Issues", "Convex Jitter", c => new ConvexJitter(c));
        SampleRegistry.RegisterSample("Issues", "s&box mover", c => new SBoxMover(c));
        SampleRegistry.RegisterSample("Issues", "Capsule Mesh", c => new CapsuleMeshBug(c));
        SampleRegistry.RegisterSample("Issues", "s&box Ghost Collisions", c => new SBoxGhostCollisions(c));
        SampleRegistry.RegisterSample("Issues", "GMod Wheel Stack", c => new WheelStack(c));
        SampleRegistry.RegisterSample("Issues", "Restitution Overshoot", c => new RestitutionOvershoot(c));
        SampleRegistry.RegisterSample("Issues", "Slide Twist Off Center Shape", c => new SlideTwistOffCenterShape(c));
        SampleRegistry.RegisterSample("Issues", "Huge Box", c => new HugeBox(c));
        SampleRegistry.RegisterSample("Issues", "Heightfield", c => new HeightfieldIssue(c));
        SampleRegistry.RegisterSample("Issues", "Thin Wall Push Out", c => new ThinWallPushOut(c));
        SampleRegistry.RegisterSample("Issues", "Rolling Deck", c => new RollingDeck(c));
        SampleRegistry.RegisterSample("Issues", "Turning Platform", c => new TurningPlatform(c));
        SampleRegistry.RegisterSample("Vehicle", "Raycast Vehicle", c => new RaycastVehicle(c));
        SampleRegistry.RegisterSample("Issues", "Static Load", c => new StaticLoad(c));
        SampleRegistry.RegisterSample("Issues", "Translation Locked Platform", c => new TranslationLockedPlatform(c));
        SampleRegistry.RegisterSample("Issues", "Bullet Thin Plate", c => new BulletThinPlate(c));
        SampleRegistry.RegisterSample("Issues", "Bollard Twist Spring", c => new BollardTwistSpring(c));
    }
#pragma warning restore CA2255
}
