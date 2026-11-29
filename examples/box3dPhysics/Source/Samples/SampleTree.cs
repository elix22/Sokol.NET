// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_tree.cpp
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Tree;

public struct FileConfig
{
    public float scale;
    public bool zUp;
}

public struct Proxy
{
    public b3AABB aabb;
    public int proxyId;
    public int queryTimeStamp;
    public int rayTimeStamp;
}

public struct Ray
{
    public b3Vec3 origin, translation;
}

public unsafe class TreeBenchmark : Sample
{
    internal const int colorCount = 12;
    internal static readonly b3HexColor[] colors = {
        b3_colorRoyalBlue, b3_colorPink,  b3_colorLightGreen, b3_colorOrange,   b3_colorYellow,   b3_colorViolet,
        b3_colorAqua,      b3_colorCoral, b3_colorLightGray,  b3_colorMoccasin, b3_colorLavender, b3_colorMediumOrchid,
    };

    // ext/box3d/src/dynamic_tree.h (internal header, not bound): node flag layout and the inline getters
    const uint B3_MOVED_NODE = 1u << 30;
    const uint B3_LEAF_NODE = 1u << 31;
    const uint B3_NODE_INDEX_MASK = 0xFFFFFFFFu & ~(B3_MOVED_NODE | B3_LEAF_NODE);
    const uint B3_EMPTY_NODE = B3_NODE_INDEX_MASK | B3_LEAF_NODE;
    const int B3_ROOT_NODE = 0;

    static bool b3IsLeaf(b3TreeNode* node) => (node->flagIndex & B3_LEAF_NODE) == B3_LEAF_NODE;
    static bool b3IsEmptyNode(b3TreeNode* node) => node->flagIndex == B3_EMPTY_NODE;
    static int b3GetLeftChild(b3TreeNode* node) => (int)(node->flagIndex & B3_NODE_INDEX_MASK);
    static int b3GetProxyId(b3TreeNode* node) => (int)(node->flagIndex & B3_NODE_INDEX_MASK);

    public TreeBenchmark(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(45.0f, 45.0f, 250.0f, b3Pos_zero);
        }

        // The tree lives in native memory: the library holds its address across calls and the
        // callbacks run while it is in use
        m_tree = (b3DynamicTree*)NativeMemory.AllocZeroed((nuint)sizeof(b3DynamicTree));
        m_self = GCHandle.Alloc(this);

        m_fileNames[0] = "bounds01";
        m_fileNames[1] = "bounds02";
        m_fileNames[2] = "bounds03";
        m_config[0] = new FileConfig { scale = 1.0f, zUp = false };
        m_config[1] = new FileConfig { scale = 1.0f, zUp = false };
        m_config[2] = new FileConfig { scale = 0.01f, zUp = false };
        m_fileIndex = 0;

        m_closestPoint = b3Pos_zero;
        m_timeStamp = 1;
        m_drawLevel = -1;
        m_doOverlap = false;
        m_doClosest = false;
        m_doRay = false;
        m_testIndex = 0;
        m_rayTime = 0.0f;
        m_overlapTime = 0.0f;
        m_closestTime = 0.0f;
        m_haveClosest = false;
        m_buildTime = 0.0f;
        m_areaRatio = 0.0f;
        m_drawDistance = 1.0f;
        m_loadScale = 1.0f;
        m_height = 0;
        *m_tree = default;

        CreateTree();
    }

    public override void Dispose()
    {
        if (m_tree != null)
        {
            b3DynamicTree_Destroy(m_tree);
            NativeMemory.Free(m_tree);
            m_tree = null;
        }
        if (m_self.IsAllocated)
        {
            m_self.Free();
        }
        base.Dispose();
    }

    // std::vector::resize: keeps the existing values, new entries are zero
    void ResizeDepths(int count)
    {
        if (m_depths.Length != count)
        {
            Array.Resize(ref m_depths, count);
        }
    }

    // C++ unordered_map::operator[]: inserts a default entry for a missing key
    ref Proxy ProxyAt(ulong key) => ref CollectionsMarshal.GetValueRefOrAddDefault(m_proxies, key, out _);

    struct QueueItem
    {
        public int pair;
        public int depth;
    }

    // Breath-first search to compute node depth values start with 0 at the root.
    // The tree is walked a sibling pair at a time, so depth is tracked alongside
    // each queued pair rather than looked up through the parent index.
    int ComputeDepths()
    {
        ResizeDepths(m_tree->nodeCapacity);

        if (m_tree->nodes == null || m_tree->proxyCount == 0)
        {
            return 0;
        }

        b3TreeNode* nodes = m_tree->nodes;
        m_depths[B3_ROOT_NODE] = 0;

        if (b3IsLeaf(nodes + B3_ROOT_NODE))
        {
            return 0;
        }

        QueueItem* queue = (QueueItem*)NativeMemory.Alloc((nuint)(m_tree->nodeEnd * sizeof(QueueItem)));
        int front = 0;
        int back = 0;

        queue[back++] = new QueueItem { pair = b3GetLeftChild(nodes + B3_ROOT_NODE), depth = 1 };

        int depth = 0;

        while (back > front)
        {
            QueueItem item = queue[front++];
            depth = b3MaxInt(depth, item.depth);

            for (int i = 0; i < 2; ++i)
            {
                int index = item.pair + i;
                b3TreeNode* node = nodes + index;
                m_depths[index] = (ushort)item.depth;

                if (b3IsLeaf(node) == false)
                {
                    B3_ASSERT(back < m_tree->nodeEnd);
                    queue[back++] = new QueueItem { pair = b3GetLeftChild(node), depth = item.depth + 1 };
                }
            }
        }

        NativeMemory.Free(queue);

        return depth;
    }

    // sscanf( buffer, "%f %f %f %f %f %f", ... ): the number of leading floats converted (stops at the first failure)
    static int ScanFloats(string line, Span<float> values)
    {
        int parsed = 0;
        int i = 0;
        int n = line.Length;
        while (parsed < values.Length)
        {
            while (i < n && char.IsWhiteSpace(line[i]))
            {
                ++i;
            }

            int start = i;
            while (i < n && char.IsWhiteSpace(line[i]) == false)
            {
                ++i;
            }

            if (start == i ||
                float.TryParse(line.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out values[parsed]) == false)
            {
                break;
            }

            ++parsed;
        }

        return parsed;
    }

    void CreateTree()
    {
        if (m_tree->nodeCapacity > 0)
        {
            b3DynamicTree_Destroy(m_tree);
            *m_tree = default;
        }

        m_proxies.Clear();

        *m_tree = b3DynamicTree_Create(512);

        string filePath = CFormat.Format("data/trees/%s.txt", m_fileNames[m_fileIndex]);
        float scale = m_config[m_fileIndex].scale;
        bool zUp = m_config[m_fileIndex].zUp;

        string[] lines;
        try
        {
            lines = AssetFiles.ReadAllLines(filePath);
        }
        catch (Exception)
        {
            SLog.Error(CFormat.Format("Failed to open '%s'", filePath), "box3d");
            return;
        }

        int maxArea = 0;
        int maxAreaIndex = -1;
        ulong key = 0;

        Span<float> b = stackalloc float[6];
        foreach (string buffer in lines)
        {
            int trim = 0;
            while (trim < buffer.Length && (buffer[trim] == ' ' || buffer[trim] == '\t'))
            {
                ++trim;
            }

            if (trim == buffer.Length || buffer[trim] == '\n' || buffer[trim] == '#')
            {
                continue;
            }

            Proxy rec = default;
            int parsed = ScanFloats(buffer, b);

            if (parsed != 6)
            {
                SLog.Error(CFormat.Format("Skipping malformed line: %s", buffer), "box3d");
                continue;
            }

            float b1 = b[0], b2 = b[1], b3 = b[2], b4 = b[3], b5 = b[4], b6 = b[5];

            if (zUp)
            {
                rec.aabb.lowerBound.x = scale * b1;
                rec.aabb.lowerBound.y = scale * b3;
                rec.aabb.lowerBound.z = scale * b2;
                rec.aabb.upperBound.x = scale * b4;
                rec.aabb.upperBound.y = scale * b6;
                rec.aabb.upperBound.z = scale * b5;
            }
            else
            {
                rec.aabb.lowerBound.x = scale * b1;
                rec.aabb.lowerBound.y = scale * b2;
                rec.aabb.lowerBound.z = scale * b3;
                rec.aabb.upperBound.x = scale * b4;
                rec.aabb.upperBound.y = scale * b5;
                rec.aabb.upperBound.z = scale * b6;
            }

            // C: maxArea is an int (truncating assignment), kept as is
            float area = b3AABB_Area(rec.aabb);
            if (area > maxArea)
            {
                maxArea = (int)area;
                maxAreaIndex = m_proxies.Count;
            }

            m_proxies[key] = rec;
            key += 1;

            // if ( m_proxies.size() == 320 )
            //{
            //	break;
            // }
        }

        if (m_proxies.Count == 0)
        {
            return;
        }

        Log(CFormat.Format("max index = %d", maxAreaIndex));

        // constexpr int n = m_isDebug ? 1000 : INT_MAX;

        ulong ticks = b3GetTicks();
        int count = m_proxies.Count;
        for (int i = 0; i < count; ++i)
        {
            // Arbitrary category bits to ensure correctness
            ref Proxy proxy = ref ProxyAt((ulong)i);
            proxy.proxyId = b3DynamicTree_CreateProxy(m_tree, proxy.aabb, 1, (ulong)i);
            proxy.queryTimeStamp = 0;
            proxy.rayTimeStamp = 0;
        }

        m_buildTime = b3GetMilliseconds(ticks);
        b3DynamicTree_Validate(in *m_tree);
        m_areaRatio = b3DynamicTree_GetAreaRatio(in *m_tree);

        m_height = ComputeDepths();
        m_drawLevel = -1;

        Generate();
    }

    void LoadTree()
    {
        if (m_tree->nodeCapacity > 0)
        {
            b3DynamicTree_Destroy(m_tree);
            *m_tree = default;
        }

        m_proxies.Clear();

        {
            // bool zUp = true;
            *m_tree = b3DynamicTree_Load(SaveFilePath, m_loadScale);
        }

        // A missing or stale save file loads as an empty tree, which has no root to walk
        if (m_tree->nodes == null || m_tree->proxyCount == 0)
        {
            SLog.Error(CFormat.Format("Failed to load tree '%s'", SaveFilePath), "box3d");
            m_height = 0;
            m_drawLevel = -1;
            m_buildTime = 0.0f;
            m_areaRatio = 0.0f;
            return;
        }

        int maxArea = 0;
        int maxAreaIndex = -1;

        for (int i = 0; i < m_tree->nodeEnd; ++i)
        {
            b3TreeNode* node = m_tree->nodes + i;

            if (b3IsLeaf(node) == false || b3IsEmptyNode(node))
            {
                continue;
            }

            Proxy proxy = default;
            proxy.aabb = node->aabb;

            float area = b3AABB_Area(proxy.aabb);
            if (area > maxArea)
            {
                maxArea = (int)area;
                maxAreaIndex = m_proxies.Count;
            }

            int proxyId = b3GetProxyId(node);
            proxy.proxyId = proxyId;
            m_proxies[m_tree->proxies[proxyId].userData] = proxy;
        }

        Log(CFormat.Format("max index = %d", maxAreaIndex));

        // constexpr int n = m_isDebug ? 1000 : INT_MAX;

        m_buildTime = 0.0f;
        b3DynamicTree_Validate(in *m_tree);
        m_areaRatio = b3DynamicTree_GetAreaRatio(in *m_tree);

        m_height = ComputeDepths();
        m_drawLevel = -1;

        Generate();
    }

    static TreeBenchmark? FromContext(void* context)
    {
        return GCHandle.FromIntPtr((IntPtr)context).Target as TreeBenchmark;
    }

    [UnmanagedCallersOnly]
    static float RayCallback(b3RayCastInput* input, int proxyId, ulong userData, void* context)
    {
        TreeBenchmark? sample = FromContext(context);
        if (sample == null)
        {
            return 1.0f;
        }

        ref Proxy proxy = ref sample.ProxyAt(userData);
        proxy.rayTimeStamp = sample.m_timeStamp;
        return 1.0f;
    }

    // C bool return → byte (bool is not blittable for UnmanagedCallersOnly)
    [UnmanagedCallersOnly]
    static byte QueryCallback(int proxyId, ulong userData, void* context)
    {
        TreeBenchmark? sample = FromContext(context);
        if (sample == null)
        {
            return 1;
        }

        ref Proxy proxy = ref sample.ProxyAt(userData);
        proxy.queryTimeStamp = sample.m_timeStamp;
        return 1;
    }

    [UnmanagedCallersOnly]
    static float ClosetPointCallback(float minDistanceSquared, int proxyId, ulong userData, void* context)
    {
        TreeBenchmark? sample = FromContext(context);
        if (sample == null)
        {
            return minDistanceSquared;
        }

        int testIndex = sample.m_testIndex;
        ref Proxy proxy = ref sample.ProxyAt(userData);
        proxy.queryTimeStamp = sample.m_timeStamp;
        b3Vec3 queryPoint = sample.m_closestPointQueries[testIndex].center;
        b3Vec3 closestPoint = b3ClosestPointToAABB(queryPoint, proxy.aabb);
        float distanceSquared = b3DistanceSquared(queryPoint, closestPoint);
        if (distanceSquared < minDistanceSquared)
        {
            sample.m_closestPoint = b3ToPos(closestPoint);
            sample.m_haveClosest = true;
        }

        return distanceSquared;
    }

    static IntPtr RayCallbackPtr => (IntPtr)(delegate* unmanaged<b3RayCastInput*, int, ulong, void*, float>)&RayCallback;
    static IntPtr QueryCallbackPtr => (IntPtr)(delegate* unmanaged<int, ulong, void*, byte>)&QueryCallback;
    static IntPtr ClosestCallbackPtr => (IntPtr)(delegate* unmanaged<float, int, ulong, void*, float>)&ClosetPointCallback;

    void* Context => (void*)GCHandle.ToIntPtr(m_self);

    void Generate()
    {
        // C: srand( 42 ) - it seeds the C runtime rand(), which RandomFloatRange does not use (the shared
        // xorshift g_randomSeed drives it), so it has no effect on the queries and is not ported.

        b3AABB bounds = m_tree->nodes[B3_ROOT_NODE].aabb;
        b3Vec3 extents = b3AABB_Extents(bounds);
        float radius = (extents.x + extents.y + extents.z) / 3.0f;

        for (int i = 0; i < m_testCount; ++i)
        {
            m_rays[i].origin = RandomVec3(bounds.lowerBound, bounds.upperBound);

            b3Vec3 end = RandomVec3(bounds.lowerBound, bounds.upperBound);
            m_rays[i].translation = end - m_rays[i].origin;

            float s = RandomFloatRange(0.01f, 0.2f);
            b3Vec3 c = RandomVec3(bounds.lowerBound, bounds.upperBound);
            b3Vec3 p1 = c - s * extents;
            b3Vec3 p2 = c + s * extents;

            m_overlapQueries[i].lowerBound = b3Min(p1, p2);
            m_overlapQueries[i].upperBound = b3Max(p1, p2);

            m_closestPointQueries[i] = new b3Sphere
            {
                center = c,
                radius = s * radius,
            };
        }
    }

    void Profile()
    {
        ulong ticks = b3GetTicks();
        for (int i = 0; i < m_testCount; ++i)
        {
            Ray ray = m_rays[i];
            b3RayCastInput input = new b3RayCastInput { origin = ray.origin, translation = ray.translation, maxFraction = 1.0f };

            b3DynamicTree_RayCast(in *m_tree, in input, B3_DEFAULT_MASK_BITS, false, RayCallbackPtr, Context);
        }
        m_rayTime = b3GetMillisecondsAndReset(ref ticks);

        for (int i = 0; i < m_testCount; ++i)
        {
            b3DynamicTree_Query(in *m_tree, m_overlapQueries[i], B3_DEFAULT_MASK_BITS, false, QueryCallbackPtr, Context);
        }
        m_overlapTime = b3GetMilliseconds(ticks);

        for (int i = 0; i < m_testCount; ++i)
        {
            b3Vec3 point = m_closestPointQueries[i].center;
            float radius = m_closestPointQueries[i].radius;
            float distanceSquared = radius * radius;
            m_closestPoint = b3ToPos(point);
            m_haveClosest = false;
            b3DynamicTree_QueryClosest(in *m_tree, point, B3_DEFAULT_MASK_BITS, false, ClosestCallbackPtr, Context,
                                       ref distanceSquared);
        }

        m_closestTime = b3GetMilliseconds(ticks);
    }

    public override bool HasSolverControls()
    {
        return false;
    }

    public override bool DrawControls()
    {
        if (m_tree->proxyCount == 0)
        {
            return false;
        }

        DrawTextLine("leaves = %d, height = %d, area = %g", m_tree->proxyCount, m_height, m_areaRatio);
        DrawTextLine("build time = %g ms", m_buildTime);
        DrawTextLine("total: ray = %g ms, overlap = %g ms, closest = %g ms", m_rayTime, m_overlapTime, m_closestTime);

        float s = 1000.0f / m_testCount;
        DrawTextLine("ave: ray = %g us, overlap = %g us, closest = %g us", s * m_rayTime, s * m_overlapTime, s * m_closestTime);

        if (UI.Combo("File", ref m_fileIndex, m_fileNames, m_fileCount))
        {
            CreateTree();
        }

        if (UI.Button("Top Down"))
        {
            ulong ticks = b3GetTicks();
            b3DynamicTree_Rebuild(m_tree, true);
            m_buildTime = b3GetMilliseconds(ticks);
            m_areaRatio = b3DynamicTree_GetAreaRatio(in *m_tree);
            m_height = ComputeDepths();
        }

        UI.Separator();

        UI.Checkbox("Ray Cast", ref m_doRay);
        UI.Checkbox("Overlap", ref m_doOverlap);
        UI.Checkbox("Closet Point", ref m_doClosest);

        if (UI.Button("Profile"))
        {
            Profile();
        }

        UI.SliderInt("Test", ref m_testIndex, 0, m_testCount - 1);
        UI.SliderInt("Level", ref m_drawLevel, -1, m_height);
        UI.SliderFloat("Kilometers", ref m_drawDistance, 0.5f, 20.0f, "%.1f");

        if (UI.Button("Save"))
        {
            b3DynamicTree_Save(in *m_tree, SaveFilePath);
        }

        if (UI.Button("Load"))
        {
            LoadTree();
        }

        UI.SliderFloat("Load Scale", ref m_loadScale, 0.01f, 1.0f);

        return true;
    }

    static readonly b3HexColor[] s_levelColors = {
        b3_colorAliceBlue, b3_colorAntiqueWhite,   b3_colorAqua,           b3_colorAquamarine, b3_colorAzure,
        b3_colorBeige,     b3_colorBisque,         b3_colorBlanchedAlmond, b3_colorBlue,       b3_colorBlueViolet,
        b3_colorBrown,     b3_colorBurlywood,      b3_colorCadetBlue,      b3_colorChartreuse, b3_colorChocolate,
        b3_colorCoral,     b3_colorCornflowerBlue, b3_colorCornsilk,       b3_colorCrimson,    b3_colorCyan,
    };

    public override void Render()
    {
        base.Render();

        DrawAxes(b3WorldTransform_identity, 2.0f);

        if (m_tree->proxyCount == 0)
        {
            return;
        }

        b3Pos cp = m_camera.DrawOrigin();
        b3TreeNode* nodes = m_tree->nodes;
        float distSquared = m_drawDistance * m_drawDistance * 1000.0f * 1000.0f;

        if (m_drawLevel >= 0)
        {
            const int colorCount = 20;
            b3HexColor[] colors = s_levelColors;

            for (int i = 0; i < m_tree->nodeEnd; ++i)
            {
                b3TreeNode* node = nodes + i;
                if (m_depths[i] != m_drawLevel || b3IsEmptyNode(node))
                {
                    continue;
                }

                b3Vec3 c = b3AABB_Center(node->aabb);
                if (m_drawLevel < 10 || b3LengthSquared(b3SubPos(cp, b3ToPos(c))) < distSquared)
                {
                    DrawBounds(node->aabb, 0.0f, MakeColor(colors[m_drawLevel % colorCount]));
                }
            }
        }
        else
        {
            // Live leaves only. A mark on a leaf says its ancestors still need a refit, the
            // leaf box itself is already current, so moved leaves still draw.
            for (int i = 0; i < m_tree->nodeEnd; ++i)
            {
                b3TreeNode* node = nodes + i;

                if (b3IsEmptyNode(node) || b3IsLeaf(node) == false)
                {
                    continue;
                }

                b3Vec3 c = b3AABB_Center(node->aabb);
                if (b3LengthSquared(b3SubPos(cp, b3ToPos(c))) > distSquared)
                {
                    continue;
                }

                ref Proxy proxy = ref ProxyAt(m_tree->proxies[b3GetProxyId(node)].userData);
                if (proxy.queryTimeStamp == m_timeStamp || proxy.rayTimeStamp == m_timeStamp)
                {
                    DrawBounds(node->aabb, 0.0f, MakeColor(b3_colorLightGray));
                }
                else
                {
                    // float extension = 0.01f * node->height;
                    float extension = 0.0f;
                    DrawBounds(node->aabb, extension, MakeColor(b3_colorLightBlue));
                }
            }
        }

        if (m_doRay)
        {
            Ray ray = m_rays[m_testIndex];
            DrawLine(b3ToPos(ray.origin), b3ToPos(ray.origin + ray.translation), MakeColor(b3_colorRed));
        }

        if (m_doOverlap)
        {
            DrawBounds(m_overlapQueries[m_testIndex], 0.0f, MakeColor(b3_colorRed));
        }

        if (m_doClosest)
        {
            DrawSolidSphere(b3WorldTransform_identity, m_closestPointQueries[m_testIndex], MakeColor(b3_colorCyan));
            if (m_haveClosest)
            {
                DrawPoint(m_closestPoint, 15.0f, MakeColor(b3_colorOrange));
            }
        }
    }

    public override void Step()
    {
        base.Step();

        if (m_tree->proxyCount == 0)
        {
            return;
        }

        ++m_timeStamp;

        if (m_doRay)
        {
            Ray ray = m_rays[m_testIndex];
            b3RayCastInput input = new b3RayCastInput { origin = ray.origin, translation = ray.translation, maxFraction = 1.0f };

            b3DynamicTree_RayCast(in *m_tree, in input, B3_DEFAULT_MASK_BITS, false, RayCallbackPtr, Context);
        }

        if (m_doOverlap)
        {
            b3DynamicTree_Query(in *m_tree, m_overlapQueries[m_testIndex], B3_DEFAULT_MASK_BITS, false, QueryCallbackPtr, Context);
        }

        if (m_doClosest)
        {
            b3Vec3 point = m_closestPointQueries[m_testIndex].center;
            float radius = m_closestPointQueries[m_testIndex].radius;
            float distanceSquared = radius * radius;
            m_closestPoint = b3ToPos(point);
            m_haveClosest = false;
            b3DynamicTree_QueryClosest(in *m_tree, point, B3_DEFAULT_MASK_BITS, false, ClosestCallbackPtr, Context,
                                       ref distanceSquared);
        }

        // constexpr int n = m_isDebug ? 0 : 100;
        // for ( int i = 0; i < n; ++i )
        //{
        //	Profile();
        // }
    }

    const int m_fileCount = 3;
    const int m_testCount = 1024;
    const string m_saveFileName = "tree.dt";

    // C saves "tree.dt" in the working directory; the app folder is read-only on iOS/Android, so the
    // file goes to the writable data folder (like the recordings)
    static string SaveFilePath => System.IO.Path.Combine(SampleContext.DataFolder, m_saveFileName);

    readonly string[] m_fileNames = new string[m_fileCount];
    readonly FileConfig[] m_config = new FileConfig[m_fileCount];
    int m_fileIndex;

    readonly Dictionary<ulong, Proxy> m_proxies = new Dictionary<ulong, Proxy>();
    ushort[] m_depths = Array.Empty<ushort>();
    b3DynamicTree* m_tree;
    GCHandle m_self;

    // Zeroed because the queries are only generated once a tree loads
    readonly Ray[] m_rays = new Ray[m_testCount];
    readonly b3AABB[] m_overlapQueries = new b3AABB[m_testCount];
    readonly b3Sphere[] m_closestPointQueries = new b3Sphere[m_testCount];
    b3Pos m_closestPoint;
    float m_areaRatio;
    float m_rayTime;
    float m_overlapTime;
    float m_closestTime;
    float m_buildTime;
    float m_drawDistance;
    float m_loadScale;
    int m_testIndex;
    int m_timeStamp;
    int m_drawLevel;
    int m_height;
    bool m_haveClosest;
    bool m_doOverlap;
    bool m_doClosest;
    bool m_doRay;
}

static class SampleTreeRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Tree", "Benchmark", c => new TreeBenchmark(c));
    }
#pragma warning restore CA2255
}
