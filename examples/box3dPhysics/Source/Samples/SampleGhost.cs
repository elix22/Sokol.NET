// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_ghost.cpp

using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Ghost;

// Scenes for comparing ghost collision handling across physics engines. Each one isolates a mechanism
// where engines differ: crest angles around the active edge cutoffs, high valence vertex fans, saddle
// vertices, long runs through grid vertices, and large bodies on fine meshes. Energy, vertical velocity
// and drift only need body state, so the same scenes can be measured in any engine. The ghost count
// also needs contact normals and the triangle feature behind each point.

static unsafe class GhostUtil
{
    public const int e_probeBox = 0;
    public const int e_probeCylinder = 1;
    public const int e_probeSphere = 2;
    public const int e_probeCapsule = 3;
    public const int e_probeShapeCount = 4;

    public static readonly string[] s_probeShapeNames = { "Box", "Cylinder", "Sphere", "Capsule" };

    // Box and cylinder slide without friction. Sphere and capsule roll.
    public static bool IsRoller(int shape)
    {
        return shape == e_probeSphere || shape == e_probeCapsule;
    }

    public static float GetProbeRadius(int shape)
    {
        return shape == e_probeSphere ? 0.25f : 0.2f;
    }

    public const int e_diagonalForward = 0;
    public const int e_diagonalBackward = 1;
    public const int e_diagonalAlternate = 2;
    public const int e_diagonalModeCount = 3;

    public static readonly string[] s_diagonalNames = { "Along +x+z", "Along +x-z", "Alternate" };

    public static float[] MakeSamples(float lower, float upper, int count)
    {
        float[] samples = new float[count + 1];
        for (int i = 0; i <= count; ++i)
        {
            samples[i] = lower + (upper - lower) * (float)i / (float)count;
        }
        return samples;
    }

    // Rows run along x. Triangles wind counter clockwise seen from above.
    public static void AddGrid(List<b3Vec3> vertices, List<int> indices, float[] xs, float[] zs, Func<int, int, float> height,
                               int mode)
    {
        int @base = vertices.Count;
        int stride = zs.Length;
        for (int i = 0; i < xs.Length; ++i)
        {
            for (int j = 0; j < stride; ++j)
            {
                vertices.Add(V3(xs[i], height(i, j), zs[j]));
            }
        }

        int xCount = xs.Length - 1;
        int zCount = stride - 1;
        for (int i = 0; i < xCount; ++i)
        {
            for (int j = 0; j < zCount; ++j)
            {
                int a = @base + i * stride + j;
                int b = a + 1;
                int c = a + stride + 1;
                int d = a + stride;

                bool forward = mode == e_diagonalForward || (mode == e_diagonalAlternate && ((i + j) & 1) == 0);
                if (forward)
                {
                    indices.Add(a); indices.Add(b); indices.Add(c);
                    indices.Add(c); indices.Add(d); indices.Add(a);
                }
                else
                {
                    indices.Add(a); indices.Add(b); indices.Add(d);
                    indices.Add(b); indices.Add(c); indices.Add(d);
                }
            }
        }
    }

    public static void AddUpTriangle(List<b3Vec3> vertices, List<int> indices, int a, int b, int c)
    {
        b3Vec3 normal = b3Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
        if (normal.y < 0.0f)
        {
            (b, c) = (c, b);
        }

        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
    }

    // Linear and rotational kinetic energy per unit mass
    public static float GetSpecificKinetic(b3BodyId bodyId)
    {
        b3Vec3 v = b3Body_GetLinearVelocity(bodyId);
        b3Vec3 w = b3InvRotateVector(b3Body_GetRotation(bodyId), b3Body_GetAngularVelocity(bodyId));
        b3Matrix3 inertia = b3Body_GetLocalRotationalInertia(bodyId);
        return 0.5f * b3Dot(v, v) + 0.5f * b3Dot(w, b3MulMV(inertia, w)) / b3Body_GetMass(bodyId);
    }

    public static float GetSpecificEnergy(b3BodyId bodyId, b3Vec3 gravity)
    {
        b3Vec3 center = b3ToVec3(b3Body_GetWorldCenter(bodyId));
        return GetSpecificKinetic(bodyId) - b3Dot(gravity, center);
    }

    public static float NextUnit(ref uint state)
    {
        state = 1664525u * state + 1013904223u;
        return (float)(state >> 8) / 16777216.0f;
    }

    // Sorting by vertex pair puts the two sides of a shared edge next to each other. Shared by GhostSample and
    // ConveyorCircuit (the C++ repeats the same body in both classes).
    public static void BuildAdjacency(b3MeshData* mesh, ref b3Vec3[] triangleNormals, ref int[] edgeNeighbors,
                                      ref List<int>[] vertexRings, ref List<int>[] vertexTriangles)
    {
        int triangleCount = mesh->triangleCount;
        int vertexCount = mesh->vertexCount;
        b3MeshTriangle* triangles = b3GetMeshTriangles(mesh);
        b3Vec3* vertices = b3GetMeshVertices(mesh);

        triangleNormals = new b3Vec3[triangleCount];
        edgeNeighbors = new int[3 * triangleCount];
        Array.Fill(edgeNeighbors, B3_NULL_INDEX);
        vertexRings = new List<int>[vertexCount];
        vertexTriangles = new List<int>[vertexCount];
        for (int i = 0; i < vertexCount; ++i)
        {
            vertexRings[i] = new List<int>();
            vertexTriangles[i] = new List<int>();
        }

        // Sorting by vertex pair puts the two sides of a shared edge next to each other
        var edges = new (ulong key, int index)[3 * triangleCount];
        int edgeCount = 0;

        int* v = stackalloc int[3];
        for (int t = 0; t < triangleCount; ++t)
        {
            v[0] = triangles[t].index1;
            v[1] = triangles[t].index2;
            v[2] = triangles[t].index3;
            triangleNormals[t] = b3Normalize(b3Cross(vertices[v[1]] - vertices[v[0]], vertices[v[2]] - vertices[v[0]]));

            for (int e = 0; e < 3; ++e)
            {
                int a = v[e];
                int b = v[e < 2 ? e + 1 : 0];
                ulong key = ((ulong)b3MinInt(a, b) << 32) | (ulong)b3MaxInt(a, b);
                edges[edgeCount++] = (key, 3 * t + e);
                vertexRings[a].Add(b);
                vertexRings[b].Add(a);
                vertexTriangles[a].Add(t);
            }
        }

        // Lexicographic like std::pair, and every pair is distinct, so the order matches std::sort
        Array.Sort(edges);
        for (int i = 0; i + 1 < edges.Length; ++i)
        {
            // A non-manifold edge leaves every side without a neighbor
            ulong key = edges[i].key;
            bool pair = edges[i + 1].key == key;
            bool single = (i + 2 >= edges.Length || edges[i + 2].key != key) && (i == 0 || edges[i - 1].key != key);
            if (pair && single)
            {
                edgeNeighbors[edges[i].index] = edges[i + 1].index / 3;
                edgeNeighbors[edges[i + 1].index] = edges[i].index / 3;
            }
        }

        foreach (List<int> ring in vertexRings)
        {
            ring.Sort();

            // std::unique
            int write = 0;
            for (int r = 0; r < ring.Count; ++r)
            {
                if (write == 0 || ring[r] != ring[write - 1])
                {
                    ring[write++] = ring[r];
                }
            }
            ring.RemoveRange(write, ring.Count - write);
        }
    }

    // Direction in the face plane pointing away from the edge into the face
    public static b3Vec3 GetInwardDirection(b3Vec3 edgeStart, b3Vec3 axis, b3Vec3 opposite)
    {
        b3Vec3 d = opposite - edgeStart;
        return b3Normalize(d - b3Dot(d, axis) * axis);
    }

    public static int TriangleIndex(in b3MeshTriangle triangle, int k)
    {
        return k == 0 ? triangle.index1 : (k == 1 ? triangle.index2 : triangle.index3);
    }
}

// Owns the ground mesh and counts ghost manifolds on it. A pushing manifold is a ghost when its normal
// matches no nearby triangle and does not lie in the normal cone of the edge or vertex that produced it.
public unsafe class GhostSample : Sample
{
    public const int m_markerCapacity = 256;
    public const int m_historyCapacity = 600;

    public enum GhostClass
    {
        e_faceGhost,
        e_edgeGhost,
        e_vertexGhost,
        e_otherGhost,
        e_ghostClassCount
    }

    public GhostSample(SampleContext context) : base(context)
    {
        m_mesh = null;
        m_groundId = b3_nullBodyId;
        m_followId = b3_nullBodyId;
        m_cylinder = b3CreateCylinder(0.4f, 0.4f, -0.2f, 16);
        m_toleranceDegrees = 5.0f;
        m_cosTolerance = 1.0f;
        m_sinTolerance = 0.0f;
        m_drawGhosts = true;
        m_follow = true;
        m_showHistory = true;
        m_plotScale = 1.0f;
        m_lastHeight = 0.0f;
        ResetGhostCounts();
        ClearHistory();
    }

    public override void Dispose()
    {
        b3DestroyHull(m_cylinder);
        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
            m_mesh = null;
        }
        base.Dispose();
    }

    protected void CreateGround(List<b3Vec3> vertices, List<int> indices)
    {
        if (B3_IS_NON_NULL(m_groundId))
        {
            b3DestroyBody(m_groundId);
            m_groundId = b3_nullBodyId;
        }

        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
            m_mesh = null;
        }

        fixed (b3Vec3* vertexPtr = CollectionsMarshal.AsSpan(vertices))
        fixed (int* indexPtr = CollectionsMarshal.AsSpan(indices))
        {
            b3MeshDef def = default;
            def.vertices = vertexPtr;
            def.vertexCount = vertices.Count;
            def.indices = indexPtr;
            def.triangleCount = indices.Count / 3;
            def.useMedianSplit = true;
            def.identifyEdges = true;
            m_mesh = b3CreateMesh(in def, ref Unsafe.NullRef<int>(), 0);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "ground";
        m_groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(m_groundId, in shapeDef, in *m_mesh, b3Vec3_one);

        BuildAdjacency();
        ResetGhostCounts();
    }

    // The direction is horizontal. Rollers start with the spin that matches their speed. The yaw turns a
    // box or cylinder about the vertical axis relative to the direction of travel.
    protected b3BodyId CreateProbe(int shape, b3Pos position, b3Vec3 direction, float yawDegrees, float speed)
    {
        b3Quat heading = b3MakeQuatFromAxisAngle(b3Vec3_axisY, MathF.Atan2(-direction.z, direction.x));
        b3Quat yaw = b3MakeQuatFromAxisAngle(b3Vec3_axisY, yawDegrees * B3_DEG_TO_RAD);
        bool roller = GhostUtil.IsRoller(shape);

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = position;
        bodyDef.rotation = roller ? heading : b3MulQuat(heading, yaw);
        bodyDef.linearVelocity = speed * direction;
        if (roller)
        {
            bodyDef.angularVelocity = (speed / GhostUtil.GetProbeRadius(shape)) * b3Cross(b3Vec3_axisY, direction);
        }

        // Recycling reuses a manifold while the body barely moves, which hides the collision under test
        bodyDef.enableContactRecycling = false;
        bodyDef.enableSleep = false;
        bodyDef.name = "probe";
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = roller ? 0.6f : 0.0f;

        switch (shape)
        {
            case GhostUtil.e_probeBox:
            {
                b3BoxHull box = b3MakeBoxHull(0.4f, 0.2f, 0.4f);
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
            break;

            case GhostUtil.e_probeCylinder:
                b3CreateHullShape(bodyId, in shapeDef, in *m_cylinder);
                break;

            case GhostUtil.e_probeSphere:
            {
                b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = GhostUtil.GetProbeRadius(shape) };
                b3CreateSphereShape(bodyId, in shapeDef, in sphere);
            }
            break;

            default:
            {
                // Axis across the direction of travel so it rolls
                b3Capsule capsule = new b3Capsule
                {
                    center1 = V3(0.0f, 0.0f, -0.4f), center2 = V3(0.0f, 0.0f, 0.4f), radius = GhostUtil.GetProbeRadius(shape)
                };
                b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
            }
            break;
        }

        return bodyId;
    }

    protected void BuildAdjacency()
    {
        GhostUtil.BuildAdjacency(m_mesh, ref m_triangleNormals, ref m_edgeNeighbors, ref m_vertexRings, ref m_vertexTriangles);
    }

    protected bool MatchesFace(b3Vec3 normal, int triangleIndex)
    {
        return b3Dot(normal, m_triangleNormals[triangleIndex]) >= m_cosTolerance;
    }

    // The normal cone of a convex edge is the arc between its two face normals. Neither face may rise
    // above the edge along the normal, so a concave edge only admits its face normals.
    protected bool AdmitsEdge(b3Vec3 normal, int triangleIndex, int edgeIndex)
    {
        int neighbor = m_edgeNeighbors[3 * triangleIndex + edgeIndex];
        if (MatchesFace(normal, triangleIndex) || (neighbor != B3_NULL_INDEX && MatchesFace(normal, neighbor)))
        {
            return true;
        }

        b3MeshTriangle* triangles = b3GetMeshTriangles(m_mesh);
        b3Vec3* vertices = b3GetMeshVertices(m_mesh);
        ref b3MeshTriangle tri = ref triangles[triangleIndex];
        int ia = GhostUtil.TriangleIndex(tri, edgeIndex);
        int ib = GhostUtil.TriangleIndex(tri, edgeIndex < 2 ? edgeIndex + 1 : 0);
        int ic = GhostUtil.TriangleIndex(tri, edgeIndex > 0 ? edgeIndex - 1 : 2);

        b3Vec3 a = vertices[ia];
        b3Vec3 axis = b3Normalize(vertices[ib] - a);
        if (b3AbsFloat(b3Dot(normal, axis)) > m_sinTolerance)
        {
            return false;
        }

        if (b3Dot(normal, GhostUtil.GetInwardDirection(a, axis, vertices[ic])) > m_sinTolerance)
        {
            return false;
        }

        if (neighbor != B3_NULL_INDEX)
        {
            ref b3MeshTriangle other = ref triangles[neighbor];
            for (int k = 0; k < 3; ++k)
            {
                int w = GhostUtil.TriangleIndex(other, k);
                if (w != ia && w != ib && b3Dot(normal, GhostUtil.GetInwardDirection(a, axis, vertices[w])) > m_sinTolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // A vertex normal is valid when the vertex is a local support point in that direction
    protected bool AdmitsVertex(b3Vec3 normal, int vertexIndex)
    {
        foreach (int t in m_vertexTriangles[vertexIndex])
        {
            if (MatchesFace(normal, t))
            {
                return true;
            }
        }

        b3Vec3* vertices = b3GetMeshVertices(m_mesh);
        b3Vec3 vertex = vertices[vertexIndex];
        foreach (int other in m_vertexRings[vertexIndex])
        {
            if (b3Dot(normal, b3Normalize(vertices[other] - vertex)) > m_sinTolerance)
            {
                return false;
            }
        }

        return true;
    }

    protected bool AdmitsPoint(b3Vec3 normal, in b3ManifoldPoint point)
    {
        ref b3MeshTriangle triangle = ref b3GetMeshTriangles(m_mesh)[point.triangleIndex];

        switch ((b3TriangleFeature)point.triangleFeature)
        {
            case b3_featureTriangleFace:
                return MatchesFace(normal, point.triangleIndex);

            case b3_featureEdge1:
            case b3_featureEdge2:
            case b3_featureEdge3:
                return AdmitsEdge(normal, point.triangleIndex, point.triangleFeature - (int)b3_featureEdge1);

            case b3_featureVertex1:
            case b3_featureVertex2:
            case b3_featureVertex3:
                return AdmitsVertex(normal, GhostUtil.TriangleIndex(triangle, point.triangleFeature - (int)b3_featureVertex1));

            default:
                // No feature was resolved, so any feature of the triangle may own the normal
                if (MatchesFace(normal, point.triangleIndex))
                {
                    return true;
                }

                for (int k = 0; k < 3; ++k)
                {
                    if (AdmitsEdge(normal, point.triangleIndex, k) || AdmitsVertex(normal, GhostUtil.TriangleIndex(triangle, k)))
                    {
                        return true;
                    }
                }

                return false;
        }
    }

    protected static GhostClass Classify(in b3ManifoldPoint point)
    {
        switch ((b3TriangleFeature)point.triangleFeature)
        {
            case b3_featureTriangleFace:
                return GhostClass.e_faceGhost;

            case b3_featureEdge1:
            case b3_featureEdge2:
            case b3_featureEdge3:
                return GhostClass.e_edgeGhost;

            case b3_featureVertex1:
            case b3_featureVertex2:
            case b3_featureVertex3:
                return GhostClass.e_vertexGhost;

            default:
                return GhostClass.e_otherGhost;
        }
    }

    // The center is the body center at the start of the step, where the anchors were computed
    protected int CountGhosts(b3BodyId bodyId, b3Pos center)
    {
        // Clustering merges manifolds whose normals agree within its threshold and hands them one normal,
        // so a point may carry a normal that far from its own feature
        float angle = m_toleranceDegrees * B3_DEG_TO_RAD + MathF.Acos(0.996f);
        m_cosTolerance = MathF.Cos(angle);
        m_sinTolerance = MathF.Sin(angle);

        Array.Clear(m_stepClassCounts);
        int ghostCount = 0;

        // A pile box touches many neighbors besides the ground
        int capacity = b3MaxInt(1, b3Body_GetContactCapacity(bodyId));
        // C: m_contacts.resize( capacity ). Grow only, so a pile of bodies with different capacities
        // does not reallocate every step; the call still passes the C capacity.
        if (m_contacts.Length < capacity)
        {
            m_contacts = new b3ContactData[capacity];
        }

        fixed (b3ContactData* contacts = m_contacts)
        {
            int contactCount = b3Body_GetContactData(bodyId, contacts, capacity);
            for (int i = 0; i < contactCount; ++i)
            {
                bool bodyIsA = B3_ID_EQUALS(b3Shape_GetBody(contacts[i].shapeIdA), bodyId);
                b3ShapeId otherId = bodyIsA ? contacts[i].shapeIdB : contacts[i].shapeIdA;
                if (b3Shape_GetType(otherId) != b3_meshShape)
                {
                    continue;
                }

                for (int j = 0; j < contacts[i].manifoldCount; ++j)
                {
                    b3Manifold* manifold = contacts[i].manifolds + j;
                    b3Vec3 normal = bodyIsA ? -manifold->normal : manifold->normal;

                    // Speculative points that never pushed are harmless. Clustering hands every point the normal
                    // of one member, so the manifold is sound if any pushing point owns that normal.
                    int pushCount = 0;
                    int firstPush = 0;
                    bool admitted = false;
                    for (int k = 0; k < manifold->pointCount && admitted == false; ++k)
                    {
                        ref b3ManifoldPoint mp = ref manifold->points[k];
                        if (mp.totalNormalImpulse <= 0.0f)
                        {
                            continue;
                        }

                        firstPush = pushCount == 0 ? k : firstPush;
                        pushCount += 1;
                        admitted = AdmitsPoint(normal, mp);
                    }

                    if (pushCount == 0)
                    {
                        continue;
                    }

                    m_manifoldCount += 1;

                    if (admitted)
                    {
                        continue;
                    }

                    ref b3ManifoldPoint point = ref manifold->points[firstPush];
                    GhostClass ghostClass = Classify(point);
                    m_classCounts[(int)ghostClass] += 1;
                    m_stepClassCounts[(int)ghostClass] += 1;
                    m_ghostCount += 1;
                    ghostCount += 1;

                    b3Vec3 anchor = bodyIsA ? point.anchorA : point.anchorB;
                    m_markers[m_markerIndex] = new Marker { point = b3OffsetPos(center, anchor), normal = normal };
                    m_markerIndex = (m_markerIndex + 1) % m_markerCapacity;
                    m_markerCount = b3MinInt(m_markerCount + 1, m_markerCapacity);
                }
            }
        }

        return ghostCount;
    }

    protected void ResetGhostCounts()
    {
        Array.Clear(m_classCounts);
        Array.Clear(m_stepClassCounts);
        m_ghostCount = 0;
        m_manifoldCount = 0;
        m_markerCount = 0;
        m_markerIndex = 0;
    }

    protected virtual void ResetCounters()
    {
        ResetGhostCounts();
    }

    protected void ClearHistory()
    {
        m_historyCount = 0;
        m_historyIndex = 0;
    }

    // From the height change over the step, so push out counts and every engine is measured the same way.
    // A fast rolling body can report a steady downward velocity that never moves it.
    protected float GetVerticalSpeed(float height)
    {
        float speed = (height - m_lastHeight) * m_context.hertz;
        m_lastHeight = height;
        return speed;
    }

    protected void PushHistory(float value)
    {
        m_history[m_historyIndex] = value;
        m_historyIndex = (m_historyIndex + 1) % m_historyCapacity;
        m_historyCount = b3MinInt(m_historyCount + 1, m_historyCapacity);
    }

    protected void DrawGhosts()
    {
        if (m_drawGhosts)
        {
            for (int i = 0; i < m_markerCount; ++i)
            {
                b3Pos p = m_markers[i].point;
                DrawPoint(p, 8.0f, MakeColor(b3_colorRed));
                DrawLine(p, p + 0.5f * m_markers[i].normal, MakeColor(b3_colorRed));
            }
        }

        if (m_follow && B3_IS_NON_NULL(m_followId))
        {
            m_camera.SetPivot(b3Body_GetPosition(m_followId));
        }
    }

    protected void DrawGhostSummary()
    {
        DrawTextLine("ghost manifolds: %d of %d pushing, face %d, edge %d, vertex %d, unresolved %d", m_ghostCount,
                     m_manifoldCount, m_classCounts[(int)GhostClass.e_faceGhost], m_classCounts[(int)GhostClass.e_edgeGhost],
                     m_classCounts[(int)GhostClass.e_vertexGhost], m_classCounts[(int)GhostClass.e_otherGhost]);
        DrawTextLine("triangles: %d, mesh bytes: %d", m_mesh->triangleCount, m_mesh->byteCount);
    }

    protected void DrawGhostControls()
    {
        UI.Separator();
        UI.SliderFloat("Ghost Tolerance", ref m_toleranceDegrees, 1.0f, 20.0f, "%.0f deg");
        UI.Checkbox("Draw Ghosts", ref m_drawGhosts);
        UI.Checkbox("Follow", ref m_follow);
        if (UI.Button("Reset Counters"))
        {
            ResetCounters();
        }

        if (m_showHistory)
        {
            UI.SliderFloat("Plot Scale", ref m_plotScale, 0.1f, 5.0f, "%.1f m/s");
            int offset = m_historyCount < m_historyCapacity ? 0 : m_historyIndex;
            UI.PlotLines("##vy", m_history, m_historyCount, offset, "vertical velocity", -m_plotScale, m_plotScale, 80.0f);
        }
    }

    public struct Marker
    {
        public b3Pos point;
        public b3Vec3 normal;
    }

    protected b3MeshData* m_mesh;
    protected b3BodyId m_groundId;
    protected b3BodyId m_followId;
    protected b3HullData* m_cylinder;

    protected b3Vec3[] m_triangleNormals = Array.Empty<b3Vec3>();
    protected int[] m_edgeNeighbors = Array.Empty<int>();
    protected List<int>[] m_vertexRings = Array.Empty<List<int>>();
    protected List<int>[] m_vertexTriangles = Array.Empty<List<int>>();
    protected b3ContactData[] m_contacts = Array.Empty<b3ContactData>();

    protected float m_toleranceDegrees;
    protected float m_cosTolerance;
    protected float m_sinTolerance;
    protected int[] m_classCounts = new int[(int)GhostClass.e_ghostClassCount];
    protected int[] m_stepClassCounts = new int[(int)GhostClass.e_ghostClassCount];
    protected int m_ghostCount;
    protected int m_manifoldCount;

    protected Marker[] m_markers = new Marker[m_markerCapacity];
    protected int m_markerCount;
    protected int m_markerIndex;

    protected float[] m_history = new float[m_historyCapacity];
    protected int m_historyCount;
    protected int m_historyIndex;
    protected float m_plotScale;
    protected float m_lastHeight;

    protected bool m_drawGhosts;
    protected bool m_follow;
    protected bool m_showHistory;
}

// Roof ridges with crest angles from 1 to 20 degrees, separated by flat runs. The angles straddle the
// cutoffs of engines that keep one convex bit per edge, about 5 degrees in Jolt and PhysX, while Box3D
// stores the angle in 1.4 degree steps. Each crest reports, from its foot to the next foot, the energy
// lost and the peak vertical velocity. The slope alone lifts the body at its speed times the sine of
// half the crest angle.
public unsafe class CrestLadder : GhostSample
{
    public const int m_crestCount = 9;
    public const float m_slopeRun = 1.5f;
    public const float m_gap = 2.5f;
    public const float m_leadIn = 5.0f;
    public const float m_runOut = 5.0f;
    public const float m_halfWidth = 2.0f;

    public struct CrestStats
    {
        public float startEnergy;
        public float startKinetic;
        public float slopeVelocity;
        public float peakVelocity;
        public float loss;
        public int ghosts;
        public bool valid;
    }

    public CrestLadder(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(60.0f, 20.0f, 12.0f, V3(2.0f, 0.5f, 0.0f));
        }

        m_probe = GhostUtil.e_probeBox;
        m_speed = 4.0f;
        m_yaw = 0.0f;
        m_cellSize = 0.25f;
        m_diagonal = GhostUtil.e_diagonalAlternate;
        m_probeId = b3_nullBodyId;

        BuildGround();
        ResetCounters();
        Launch();
    }

    protected override void ResetCounters()
    {
        base.ResetCounters();
        Array.Clear(m_current);
        Array.Clear(m_last);
        Array.Clear(m_crestGhosts);
        m_runCount = 0;
    }

    void BuildGround()
    {
        List<b3Vec2> corners = new List<b3Vec2>();
        corners.Add(V2(0.0f, 0.0f));

        float x = m_leadIn;
        for (int i = 0; i < m_crestCount; ++i)
        {
            float rise = m_slopeRun * MathF.Tan(0.5f * m_angles[i] * B3_DEG_TO_RAD);
            m_windowStart[i] = x;
            m_crestPoints[i] = V2(x + m_slopeRun, rise);
            corners.Add(V2(x, 0.0f));
            corners.Add(V2(x + m_slopeRun, rise));
            corners.Add(V2(x + 2.0f * m_slopeRun, 0.0f));
            x += 2.0f * m_slopeRun + m_gap;
        }

        m_windowEnd = x;
        m_length = x + m_runOut;
        corners.Add(V2(m_length, 0.0f));

        // Every corner lands on a vertex row
        List<float> xs = new List<float>();
        List<float> ys = new List<float>();
        for (int k = 0; k + 1 < corners.Count; ++k)
        {
            b3Vec2 a = corners[k];
            b3Vec2 b = corners[k + 1];
            int count = b3MaxInt(1, (int)MathF.Ceiling((b.x - a.x) / m_cellSize - 0.001f));
            for (int s = 0; s < count; ++s)
            {
                float t = (float)s / (float)count;
                xs.Add(a.x + t * (b.x - a.x));
                ys.Add(a.y + t * (b.y - a.y));
            }
        }
        xs.Add(corners[corners.Count - 1].x);
        ys.Add(corners[corners.Count - 1].y);

        int zCount = b3MaxInt(1, (int)MathF.Ceiling(2.0f * m_halfWidth / m_cellSize - 0.001f));
        float[] zs = GhostUtil.MakeSamples(-m_halfWidth, m_halfWidth, zCount);

        List<b3Vec3> vertices = new List<b3Vec3>();
        List<int> indices = new List<int>();
        GhostUtil.AddGrid(vertices, indices, xs.ToArray(), zs, (i, _) => ys[i], m_diagonal);
        CreateGround(vertices, indices);
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_probeId))
        {
            b3DestroyBody(m_probeId);
        }

        b3Pos position = V3(2.0f, GhostUtil.GetProbeRadius(m_probe) + 0.01f, 0.0f);
        m_probeId = CreateProbe(m_probe, position, b3Vec3_axisX, m_yaw, m_speed);
        m_followId = m_probeId;
        m_lastHeight = (float)position.y;
        m_window = -1;
        m_runSteps = 0;
        Array.Clear(m_current);
        ClearHistory();
    }

    int FindWindow(float x)
    {
        for (int i = 0; i < m_crestCount; ++i)
        {
            float end = i + 1 < m_crestCount ? m_windowStart[i + 1] : m_windowEnd;
            if (m_windowStart[i] <= x && x < end)
            {
                return i;
            }
        }

        return -1;
    }

    void OpenWindow(int index)
    {
        b3Vec3 gravity = b3World_GetGravity(m_worldId);
        float speed = b3Length(b3Body_GetLinearVelocity(m_probeId));
        ref CrestStats stats = ref m_current[index];
        stats = default;
        stats.startEnergy = GhostUtil.GetSpecificEnergy(m_probeId, gravity);
        stats.startKinetic = GhostUtil.GetSpecificKinetic(m_probeId);
        stats.slopeVelocity = speed * MathF.Sin(0.5f * m_angles[index] * B3_DEG_TO_RAD);
        stats.peakVelocity = -FLT_MAX;
    }

    void CloseWindow(int index)
    {
        b3Vec3 gravity = b3World_GetGravity(m_worldId);
        ref CrestStats stats = ref m_current[index];
        float lost = stats.startEnergy - GhostUtil.GetSpecificEnergy(m_probeId, gravity);
        stats.loss = stats.startKinetic > 0.0f ? 100.0f * lost / stats.startKinetic : 0.0f;
        stats.valid = true;
    }

    public override void Step()
    {
        b3Pos center = b3Body_GetWorldCenter(m_probeId);

        base.Step();

        if (m_didStep)
        {
            int ghostCount = CountGhosts(m_probeId, center);

            b3Pos position = b3Body_GetWorldCenter(m_probeId);
            float verticalSpeed = GetVerticalSpeed((float)position.y);
            PushHistory(verticalSpeed);

            int window = FindWindow((float)position.x);
            if (window != m_window)
            {
                if (m_window >= 0)
                {
                    CloseWindow(m_window);
                }

                if (window >= 0)
                {
                    OpenWindow(window);
                }

                m_window = window;
            }

            if (m_window >= 0)
            {
                ref CrestStats stats = ref m_current[m_window];
                stats.ghosts += ghostCount;
                stats.peakVelocity = b3MaxFloat(stats.peakVelocity, verticalSpeed);
                m_crestGhosts[m_window] += ghostCount;
            }

            m_runSteps += 1;
            bool done = (float)position.x > m_length - 3.0f || (float)position.y < -2.0f || m_runSteps > 1800;
            if (done)
            {
                if (m_window >= 0)
                {
                    CloseWindow(m_window);
                }

                Array.Copy(m_current, m_last, m_crestCount);
                m_runCount += 1;
                Launch();
            }
        }

        DrawGhosts();

        for (int i = 0; i < m_crestCount; ++i)
        {
            b3Pos p = V3(m_crestPoints[i].x, m_crestPoints[i].y + 0.6f, m_halfWidth);
            DrawString3D(p, MakeColor(b3_colorWhite), CFormat.Format("%.0f deg", m_angles[i]));
        }

        DrawTextLine("completed runs: %d, crest values from the last run, ghosts over all runs", m_runCount);
        DrawGhostSummary();

        CrestStats[] statsArray = m_runCount > 0 ? m_last : m_current;
        for (int i = 0; i < m_crestCount; ++i)
        {
            if (statsArray[i].valid)
            {
                DrawTextLine("crest %2.0f deg: ghosts %d, energy loss %5.1f%%, peak vy %.2f m/s, slope vy %.2f m/s", m_angles[i],
                             m_crestGhosts[i], statsArray[i].loss, statsArray[i].peakVelocity, statsArray[i].slopeVelocity);
            }
            else
            {
                DrawTextLine("crest %2.0f deg: ghosts %d", m_angles[i], m_crestGhosts[i]);
            }
        }
    }

    public override bool DrawControls()
    {
        bool rebuild = false;
        bool relaunch = false;

        relaunch |= UI.Combo("Probe", ref m_probe, GhostUtil.s_probeShapeNames, GhostUtil.e_probeShapeCount);
        relaunch |= UI.SliderFloat("Speed", ref m_speed, 0.5f, 15.0f, "%.1f m/s");
        relaunch |= UI.SliderFloat("Yaw", ref m_yaw, 0.0f, 45.0f, "%.0f deg");
        rebuild |= UI.SliderFloat("Cell Size", ref m_cellSize, 0.1f, 1.0f, "%.2f m");
        rebuild |= UI.Combo("Diagonals", ref m_diagonal, GhostUtil.s_diagonalNames, GhostUtil.e_diagonalModeCount);
        relaunch |= UI.Button("Launch");

        DrawGhostControls();

        if (rebuild)
        {
            BuildGround();
            ResetCounters();
        }

        if (rebuild || relaunch)
        {
            Launch();
        }

        return true;
    }

    static readonly float[] m_angles = { 1.0f, 2.0f, 3.0f, 4.0f, 5.0f, 6.0f, 8.0f, 12.0f, 20.0f };

    b3BodyId m_probeId;
    int m_probe;
    float m_speed;
    float m_yaw;
    float m_cellSize;
    int m_diagonal;

    readonly float[] m_windowStart = new float[m_crestCount];
    readonly b3Vec2[] m_crestPoints = new b3Vec2[m_crestCount];
    float m_windowEnd;
    float m_length;

    readonly CrestStats[] m_current = new CrestStats[m_crestCount];
    readonly CrestStats[] m_last = new CrestStats[m_crestCount];
    readonly int[] m_crestGhosts = new int[m_crestCount];
    int m_window;
    int m_runSteps;
    int m_runCount;
}

// A cone apex shared by 6 to 48 triangles with uneven spacing, so some triangles near the apex are
// slivers. Every spoke is a crest whose dihedral angle shrinks as the fan grows, so each engine's edge
// cutoff falls somewhere in the range. Vertex handling is where engines differ most. The probe crosses
// the apex along eight headings in turn.
public unsafe class HubPeak : GhostSample
{
    public const int m_headingCount = 8;
    public const int m_ringCount = 10;
    public const float m_ringSpacing = 1.0f;
    public const float m_coneRadius = 3.0f;
    public const float m_launchDistance = 6.5f;

    public enum HubShape
    {
        e_hubPeak,
        e_hubPit,
        e_hubSaddle,
        e_hubShapeCount
    }

    public struct RunStats
    {
        public float startEnergy;
        public float startKinetic;
        public float peakVelocity;
        public float loss;
        public int ghosts;
        public int vertexGhosts;
        public bool valid;
    }

    public HubPeak(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 16.0f, V3(0.0f, 0.5f, 0.0f));
        }

        m_follow = false;
        m_hubShape = (int)HubShape.e_hubPeak;
        m_fanIndex = 1;
        m_slopeDegrees = 10.0f;
        m_jitter = 0.3f;
        m_probe = GhostUtil.e_probeBox;
        m_speed = 5.0f;
        m_yaw = 0.0f;
        m_offset = 0.0f;
        m_heading = 0;
        m_probeId = b3_nullBodyId;

        BuildGround();
        ResetCounters();
        Launch();
    }

    protected override void ResetCounters()
    {
        base.ResetCounters();
        Array.Clear(m_last);
        m_runCount = 0;
    }

    float GetHeight(float radius, float angle)
    {
        if (radius >= m_coneRadius)
        {
            return 0.0f;
        }

        float slope = MathF.Tan(m_slopeDegrees * B3_DEG_TO_RAD);
        switch ((HubShape)m_hubShape)
        {
            case HubShape.e_hubPeak:
                return slope * (m_coneRadius - radius);

            case HubShape.e_hubPit:
                return -slope * (m_coneRadius - radius);

            default:
                // Three ridges and three valleys meet at the center, the slope there is set by the angle
                return slope * radius * (1.0f - radius / m_coneRadius) * MathF.Cos(3.0f * angle);
        }
    }

    void BuildGround()
    {
        int fanCount = m_fanCounts[m_fanIndex];

        // Fixed seed so a fan count always gets the same slivers
        uint state = 12345;
        float[] angles = new float[fanCount];
        for (int i = 0; i < fanCount; ++i)
        {
            float u = GhostUtil.NextUnit(ref state) - 0.5f;
            angles[i] = 2.0f * B3_PI * ((float)i + m_jitter * u) / (float)fanCount;
        }

        List<b3Vec3> vertices = new List<b3Vec3>();
        List<int> indices = new List<int>();
        vertices.Add(V3(0.0f, GetHeight(0.0f, 0.0f), 0.0f));
        for (int k = 1; k <= m_ringCount; ++k)
        {
            float radius = m_ringSpacing * (float)k;
            for (int i = 0; i < fanCount; ++i)
            {
                float angle = angles[i];
                vertices.Add(V3(radius * MathF.Cos(angle), GetHeight(radius, angle), radius * MathF.Sin(angle)));
            }
        }

        for (int i = 0; i < fanCount; ++i)
        {
            GhostUtil.AddUpTriangle(vertices, indices, 0, 1 + i, 1 + (i + 1) % fanCount);
        }

        // Dihedral angles between neighboring apex triangles
        m_minDihedral = FLT_MAX;
        m_maxDihedral = 0.0f;
        for (int i = 0; i < fanCount; ++i)
        {
            int t1 = 3 * i;
            int t2 = 3 * ((i + 1) % fanCount);
            b3Vec3 n1 = b3Normalize(b3Cross(vertices[indices[t1 + 1]] - vertices[indices[t1]],
                                            vertices[indices[t1 + 2]] - vertices[indices[t1]]));
            b3Vec3 n2 = b3Normalize(b3Cross(vertices[indices[t2 + 1]] - vertices[indices[t2]],
                                            vertices[indices[t2 + 2]] - vertices[indices[t2]]));
            float dihedral = MathF.Acos(b3ClampFloat(b3Dot(n1, n2), -1.0f, 1.0f)) / B3_DEG_TO_RAD;
            m_minDihedral = b3MinFloat(m_minDihedral, dihedral);
            m_maxDihedral = b3MaxFloat(m_maxDihedral, dihedral);
        }

        for (int k = 1; k < m_ringCount; ++k)
        {
            int inner = 1 + (k - 1) * fanCount;
            int outer = inner + fanCount;
            for (int i = 0; i < fanCount; ++i)
            {
                int next = (i + 1) % fanCount;
                int a = inner + i;
                int b = inner + next;
                int c = outer + next;
                int d = outer + i;

                if (((i + k) & 1) != 0)
                {
                    GhostUtil.AddUpTriangle(vertices, indices, a, b, c);
                    GhostUtil.AddUpTriangle(vertices, indices, a, c, d);
                }
                else
                {
                    GhostUtil.AddUpTriangle(vertices, indices, a, b, d);
                    GhostUtil.AddUpTriangle(vertices, indices, b, c, d);
                }
            }
        }

        CreateGround(vertices, indices);
    }

    b3Vec3 GetDirection()
    {
        float angle = (float)m_heading * 2.0f * B3_PI / (float)m_headingCount;
        return V3(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_probeId))
        {
            b3DestroyBody(m_probeId);
        }

        b3Vec3 d = GetDirection();
        b3Vec3 perp = V3(-d.z, 0.0f, d.x);
        b3Vec3 start = -m_launchDistance * d + m_offset * perp;
        start.y = GhostUtil.GetProbeRadius(m_probe) + 0.01f;
        m_start = start;

        m_probeId = CreateProbe(m_probe, b3ToPos(start), d, m_yaw, m_speed);
        m_followId = m_probeId;
        m_lastHeight = start.y;
        m_runSteps = 0;

        m_current = default;
        m_current.startEnergy = GhostUtil.GetSpecificEnergy(m_probeId, b3World_GetGravity(m_worldId));
        m_current.startKinetic = GhostUtil.GetSpecificKinetic(m_probeId);
        m_current.peakVelocity = -FLT_MAX;
        ClearHistory();
    }

    public override void Step()
    {
        b3Pos center = b3Body_GetWorldCenter(m_probeId);

        base.Step();

        if (m_didStep)
        {
            int ghostCount = CountGhosts(m_probeId, center);
            m_current.ghosts += ghostCount;
            m_current.vertexGhosts += m_stepClassCounts[(int)GhostClass.e_vertexGhost];

            b3Vec3 position = b3ToVec3(b3Body_GetWorldCenter(m_probeId));
            float verticalSpeed = GetVerticalSpeed(position.y);
            m_current.peakVelocity = b3MaxFloat(m_current.peakVelocity, verticalSpeed);
            PushHistory(verticalSpeed);

            b3Vec3 dir = GetDirection();
            float along = b3Dot(position - m_start, dir);
            float radius = MathF.Sqrt(position.x * position.x + position.z * position.z);

            m_runSteps += 1;
            bool done = along > 2.0f * m_launchDistance || position.y < -4.0f || radius > 9.0f || m_runSteps > 900;
            if (done)
            {
                float lost = m_current.startEnergy - GhostUtil.GetSpecificEnergy(m_probeId, b3World_GetGravity(m_worldId));
                m_current.loss = m_current.startKinetic > 0.0f ? 100.0f * lost / m_current.startKinetic : 0.0f;
                m_current.valid = true;
                m_last[m_heading] = m_current;
                m_runCount += 1;
                m_heading = (m_heading + 1) % m_headingCount;
                Launch();
            }
        }

        DrawGhosts();

        b3Vec3 d = GetDirection();
        b3Vec3 tail = m_start + 0.5f * b3Vec3_axisY;
        DrawArrow(b3ToPos(tail), b3ToPos(tail + 1.5f * d), MakeColor(b3_colorYellow));

        DrawTextLine("fan %d, apex dihedral angles %.1f to %.1f deg, completed runs %d", m_fanCounts[m_fanIndex], m_minDihedral,
                     m_maxDihedral, m_runCount);
        DrawGhostSummary();

        for (int i = 0; i < m_headingCount; ++i)
        {
            int degrees = i * 360 / m_headingCount;
            ref RunStats stats = ref m_last[i];
            if (stats.valid)
            {
                DrawTextLine("heading %3d deg: ghosts %d (vertex %d), energy loss %5.1f%%, peak vy %.2f m/s", degrees, stats.ghosts,
                             stats.vertexGhosts, stats.loss, stats.peakVelocity);
            }
            else
            {
                DrawTextLine("heading %3d deg: pending", degrees);
            }
        }
    }

    static readonly string[] s_shapeNames = { "Peak", "Pit", "Saddle" };
    static readonly string[] s_fanNames = { "6", "12", "24", "48" };

    public override bool DrawControls()
    {
        bool rebuild = false;
        bool relaunch = false;

        rebuild |= UI.Combo("Hub", ref m_hubShape, s_shapeNames, (int)HubShape.e_hubShapeCount);
        rebuild |= UI.Combo("Fan", ref m_fanIndex, s_fanNames, s_fanNames.Length);
        rebuild |= UI.SliderFloat("Slope", ref m_slopeDegrees, 1.0f, 20.0f, "%.0f deg");
        rebuild |= UI.SliderFloat("Jitter", ref m_jitter, 0.0f, 0.45f, "%.2f");
        relaunch |= UI.Combo("Probe", ref m_probe, GhostUtil.s_probeShapeNames, GhostUtil.e_probeShapeCount);
        relaunch |= UI.SliderFloat("Speed", ref m_speed, 0.5f, 15.0f, "%.1f m/s");
        relaunch |= UI.SliderFloat("Yaw", ref m_yaw, 0.0f, 45.0f, "%.0f deg");
        relaunch |= UI.SliderFloat("Offset", ref m_offset, 0.0f, 0.5f, "%.2f m");
        relaunch |= UI.Button("Launch");

        DrawGhostControls();

        if (rebuild)
        {
            BuildGround();
        }

        if (rebuild || relaunch)
        {
            ResetCounters();
            m_heading = 0;
            Launch();
        }

        return true;
    }

    static readonly int[] m_fanCounts = { 6, 12, 24, 48 };

    b3BodyId m_probeId;
    int m_hubShape;
    int m_fanIndex;
    float m_slopeDegrees;
    float m_jitter;
    int m_probe;
    float m_speed;
    float m_yaw;
    float m_offset;
    float m_minDihedral;
    float m_maxDihedral;

    b3Vec3 m_start;
    int m_heading;
    int m_runSteps;
    int m_runCount;
    RunStats m_current;
    readonly RunStats[] m_last = new RunStats[m_headingCount];
}

// A single fan whose spokes alternate between ridges and gullies. Each gully is a concave edge, so the
// mesh flags the hub concave, yet every spoke runs downhill and the hub is the closest point for a body
// dropped on it. Every fan triangle has a gully edge, so the edge tests of whichever triangle reports
// the vertex reject a near vertical normal. The contact survives only because the normal is also tested
// against the whole fan. Gullies steeper than the slope lift the ridges above the hub and make a true
// saddle with no normal cone.
public unsafe class SaddleVertex : GhostSample
{
    public const float m_fanRadius = 1.5f;
    public const int m_maxSpokes = 12;
    public const int m_directionCount = 3000;
    public const int m_holdSteps = 240;

    // The neighbor tolerance of the mesh collider, about 1 degree
    public const float m_edgeTolerance = 0.0175f;

    // Matches the speculative distance of the contact solver
    public const float m_reach = 0.02f;

    public enum SpokeKind
    {
        e_convexSpoke,
        e_concaveSpoke,
        e_flatSpoke
    }

    public enum Outcome
    {
        e_held,
        e_fellThrough,
        e_rolledOff,
        e_outcomeCount
    }

    public struct RunStats
    {
        public int outcome;
        public int reachSteps;
        public int unsupportedSteps;
        public float deepest;
        public bool valid;
    }

    public SaddleVertex(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(45.0f, 30.0f, 6.0f, V3(0.0f, 0.6f, 0.0f));
        }

        m_spokeIndex = 1;
        m_slopeDegrees = 20.0f;
        m_gullyDegrees = 12.0f;
        m_jitter = 0.0f;
        m_probe = GhostUtil.e_probeSphere;
        m_upright = false;
        m_dropHeight = 1.0f;
        m_offset = 0.0f;
        m_yaw = 0.0f;
        m_showCone = true;
        m_probeId = b3_nullBodyId;

        BuildGround();
        ResetStats();
        Launch();
    }

    void ResetStats()
    {
        m_last = default;
        Array.Clear(m_outcomeCounts);
    }

    static b3Vec3 GetUpNormal(b3Vec3 a, b3Vec3 b, b3Vec3 c)
    {
        b3Vec3 normal = b3Normalize(b3Cross(b - a, c - a));
        return normal.y < 0.0f ? -normal : normal;
    }

    void BuildGround()
    {
        int spokeCount = m_spokeCounts[m_spokeIndex];

        // Fixed seed so a spoke count always gets the same slivers
        uint state = 12345;

        // Even spokes are ridges and odd spokes gullies. The lowest gully end sits at zero.
        float hubHeight = m_fanRadius * MathF.Tan((m_slopeDegrees + m_gullyDegrees) * B3_DEG_TO_RAD);
        List<b3Vec3> vertices = new List<b3Vec3>();
        List<int> indices = new List<int>();
        vertices.Add(V3(0.0f, hubHeight, 0.0f));
        for (int i = 0; i < spokeCount; ++i)
        {
            float u = GhostUtil.NextUnit(ref state) - 0.5f;
            float angle = 2.0f * B3_PI * ((float)i + m_jitter * u) / (float)spokeCount;
            float elevation = (i & 1) != 0 ? -(m_slopeDegrees + m_gullyDegrees) : m_gullyDegrees - m_slopeDegrees;
            float height = hubHeight + m_fanRadius * MathF.Tan(elevation * B3_DEG_TO_RAD);
            vertices.Add(V3(m_fanRadius * MathF.Cos(angle), height, m_fanRadius * MathF.Sin(angle)));
        }

        for (int i = 0; i < spokeCount; ++i)
        {
            GhostUtil.AddUpTriangle(vertices, indices, 0, 1 + i, 1 + (i + 1) % spokeCount);
        }

        CreateGround(vertices, indices);

        m_spokeCount = spokeCount;
        m_hub = vertices[0];
        for (int i = 0; i < spokeCount; ++i)
        {
            m_ring[i] = vertices[1 + i];
        }

        m_minHeight = FLT_MAX;
        foreach (b3Vec3 v in vertices)
        {
            m_minHeight = b3MinFloat(m_minHeight, v.y);
        }

        // A spoke is convex when the next fan triangle bends below the plane of the previous one. The mesh
        // stores edge angles in steps of about 1.4 degrees, so a smaller fold counts as flat.
        m_convexCount = 0;
        m_concaveCount = 0;
        m_flatCount = 0;
        for (int i = 0; i < spokeCount; ++i)
        {
            b3Vec3 previous = m_ring[(i + spokeCount - 1) % spokeCount];
            b3Vec3 next = m_ring[(i + 1) % spokeCount];
            b3Vec3 normal1 = GetUpNormal(m_hub, previous, m_ring[i]);
            b3Vec3 normal2 = GetUpNormal(m_hub, m_ring[i], next);
            float dihedral = MathF.Acos(b3ClampFloat(b3Dot(normal1, normal2), -1.0f, 1.0f)) / B3_DEG_TO_RAD;
            float lift = b3Dot(normal1, next - m_hub);

            if (dihedral < 0.7f)
            {
                m_spokeKinds[i] = (int)SpokeKind.e_flatSpoke;
                m_flatCount += 1;
            }
            else if (lift < 0.0f)
            {
                m_spokeKinds[i] = (int)SpokeKind.e_convexSpoke;
                m_convexCount += 1;
            }
            else
            {
                m_spokeKinds[i] = (int)SpokeKind.e_concaveSpoke;
                m_concaveCount += 1;
            }
        }

        // Spread directions over the sphere and keep the ones the whole fan admits
        m_coneDirections.Clear();
        float golden = B3_PI * (3.0f - MathF.Sqrt(5.0f));
        for (int i = 0; i < m_directionCount; ++i)
        {
            float y = 1.0f - 2.0f * ((float)i + 0.5f) / (float)m_directionCount;
            float r = MathF.Sqrt(b3MaxFloat(0.0f, 1.0f - y * y));
            float phi = golden * (float)i;
            b3Vec3 direction = V3(r * MathF.Cos(phi), y, r * MathF.Sin(phi));
            if (FanAdmits(direction))
            {
                m_coneDirections.Add(direction);
            }
        }
    }

    // The hub is the closest point for a normal that no spoke leans along
    bool FanAdmits(b3Vec3 normal)
    {
        for (int i = 0; i < m_spokeCount; ++i)
        {
            if (b3Dot(normal, b3Normalize(m_ring[i] - m_hub)) > m_edgeTolerance)
            {
                return false;
            }
        }

        return true;
    }

    // The two edge tests the collider applies first, against the neighbors across the fan triangle's
    // spokes. A normal that leans over either neighbor fails.
    bool EdgesAdmit(b3Vec3 normal, int triangle)
    {
        int n = m_spokeCount;
        int* spokes = stackalloc int[2] { triangle, (triangle + 1) % n };
        int* opposites = stackalloc int[2] { (triangle + n - 1) % n, (triangle + 2) % n };
        for (int j = 0; j < 2; ++j)
        {
            b3Vec3 axis = b3Normalize(m_ring[spokes[j]] - m_hub);
            b3Vec3 inward = GhostUtil.GetInwardDirection(m_hub, axis, m_ring[opposites[j]]);
            if (b3Dot(normal, inward) > m_edgeTolerance)
            {
                return false;
            }
        }

        return true;
    }

    // The core radius that the closest point query leaves out
    float GetCoreRadius()
    {
        return GhostUtil.IsRoller(m_probe) ? GhostUtil.GetProbeRadius(m_probe) : 0.0f;
    }

    bool HasGroundSupport()
    {
        int capacity = b3MaxInt(1, b3Body_GetContactCapacity(m_probeId));
        // C: m_contacts.resize( capacity ). Grow only, so a pile of bodies with different capacities
        // does not reallocate every step; the call still passes the C capacity.
        if (m_contacts.Length < capacity)
        {
            m_contacts = new b3ContactData[capacity];
        }

        fixed (b3ContactData* contacts = m_contacts)
        {
            int contactCount = b3Body_GetContactData(m_probeId, contacts, capacity);
            for (int i = 0; i < contactCount; ++i)
            {
                ref b3ContactData contact = ref contacts[i];
                for (int j = 0; j < contact.manifoldCount; ++j)
                {
                    for (int k = 0; k < contact.manifolds[j].pointCount; ++k)
                    {
                        if (contact.manifolds[j].points[k].totalNormalImpulse > 0.0f)
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_probeId))
        {
            b3DestroyBody(m_probeId);
        }

        b3Vec3 start = m_hub + V3(m_offset, 0.5f + m_dropHeight, 0.0f);
        m_probeId = CreateProbe(m_probe, b3ToPos(start), b3Vec3_axisX, m_yaw, 0.0f);

        // Stands a capsule on its end and a box or cylinder on its side
        if (m_upright)
        {
            b3Quat tilt = b3MakeQuatFromAxisAngle(b3Vec3_axisX, 0.5f * B3_PI);
            b3Body_SetTransform(m_probeId, b3ToPos(start), b3MulQuat(tilt, b3Body_GetRotation(m_probeId)));
        }

        m_runSteps = 0;
        m_current = default;
    }

    public override void Step()
    {
        base.Step();

        b3Vec3 closest;
        float distance;

        if (m_didStep)
        {
            b3Vec3 position = b3ToVec3(b3Body_GetWorldCenter(m_probeId));

            distance = b3Body_GetClosestPoint(m_probeId, &closest, m_hub);
            float gap = distance - GetCoreRadius();
            if (gap <= m_reach)
            {
                m_current.reachSteps += 1;
                if (HasGroundSupport() == false)
                {
                    m_current.unsupportedSteps += 1;
                }

                // Inside a hull the query reports zero and the depth is unknown
                if (distance > 0.0f)
                {
                    m_current.deepest = b3MaxFloat(m_current.deepest, -gap);
                }
            }

            m_runSteps += 1;
            float radius = MathF.Sqrt(position.x * position.x + position.z * position.z);
            bool done = true;
            if (radius < 0.4f * m_fanRadius && position.y < m_hub.y - 0.5f)
            {
                m_current.outcome = (int)Outcome.e_fellThrough;
            }
            else if (radius > m_fanRadius + 0.3f || position.y < m_minHeight - 1.0f)
            {
                m_current.outcome = (int)Outcome.e_rolledOff;
            }
            else if (m_runSteps >= m_holdSteps)
            {
                m_current.outcome = (int)Outcome.e_held;
            }
            else
            {
                done = false;
            }

            if (done)
            {
                m_current.valid = true;
                m_last = m_current;
                m_outcomeCounts[m_current.outcome] += 1;
                Launch();
            }
        }

        // Direction from the hub to the nearest point of the probe core, straight up once the hub is inside
        distance = b3Body_GetClosestPoint(m_probeId, &closest, m_hub);
        b3Vec3 direction = distance > 0.0f ? b3Normalize(closest - m_hub) : b3Vec3_axisY;
        bool fanAdmits = FanAdmits(direction);
        int edgeAdmitCount = 0;
        for (int k = 0; k < m_spokeCount; ++k)
        {
            edgeAdmitCount += EdgesAdmit(direction, k) ? 1 : 0;
        }

        if (m_showCone)
        {
            foreach (b3Vec3 d in m_coneDirections)
            {
                DrawPoint(b3ToPos(m_hub + 0.75f * d), 4.0f, MakeColor(b3_colorLimeGreen));
            }

            b3Vec3 lift = V3(0.0f, 0.01f, 0.0f);
            for (int i = 0; i < m_spokeCount; ++i)
            {
                b3HexColor color = m_spokeKinds[i] == (int)SpokeKind.e_convexSpoke
                                       ? b3_colorRed
                                       : (m_spokeKinds[i] == (int)SpokeKind.e_concaveSpoke ? b3_colorDodgerBlue : b3_colorGray);
                DrawLine(b3ToPos(m_hub + lift), b3ToPos(m_ring[i] + lift), MakeColor(color));
            }

            for (int k = 0; k < m_spokeCount; ++k)
            {
                b3Vec3 centroid = (1.0f / 3.0f) * (m_hub + m_ring[k] + m_ring[(k + 1) % m_spokeCount]) + 2.0f * lift;
                b3HexColor color = EdgesAdmit(direction, k) ? b3_colorLimeGreen : b3_colorRed;
                DrawPoint(b3ToPos(centroid), 10.0f, MakeColor(color));
            }

            DrawArrow(b3ToPos(m_hub), b3ToPos(m_hub + 0.75f * direction), MakeColor(b3_colorYellow));
        }

        DrawTextLine("hub: %d spokes, %d convex, %d concave, %d flat, the mesh flags it %s", m_spokeCount, m_convexCount,
                     m_concaveCount, m_flatCount,
                     m_concaveCount > 0 ? "concave" : (m_convexCount > 0 ? "convex" : "flat"));
        DrawTextLine("vertex normal cone: %.1f%% of directions, %s", 100.0f * (float)m_coneDirections.Count / (float)m_directionCount,
                     FanAdmits(b3Vec3_axisY) ? "contains up" : "does not contain up");
        DrawTextLine("probe direction from the hub: the fan %s it, the edge tests admit it on %d of %d fan triangles",
                     fanAdmits ? "admits" : "rejects", edgeAdmitCount, m_spokeCount);
        DrawTextLine("green dots: the fan's normal cone, triangle dots: green when the triangle's edge tests admit the arrow");
        DrawTextLine("spokes: red convex, blue concave, gray flat");
        DrawTextLine("drops: held %d, fell through %d, rolled off %d", m_outcomeCounts[(int)Outcome.e_held],
                     m_outcomeCounts[(int)Outcome.e_fellThrough], m_outcomeCounts[(int)Outcome.e_rolledOff]);

        if (m_last.valid)
        {
            DrawTextLine("last drop: %s, hub in reach %d steps, %d with no ground contact, deepest %.3f m",
                         s_outcomeNames[m_last.outcome], m_last.reachSteps, m_last.unsupportedSteps, m_last.deepest);
        }
        else
        {
            DrawTextLine("last drop: pending");
        }
    }

    static readonly string[] s_outcomeNames = { "held", "FELL THROUGH", "rolled off" };
    static readonly string[] s_spokeNames = { "4", "6", "8", "12" };

    public override bool DrawControls()
    {
        bool rebuild = false;
        bool relaunch = false;

        rebuild |= UI.Combo("Spokes", ref m_spokeIndex, s_spokeNames, s_spokeNames.Length);
        rebuild |= UI.SliderFloat("Slope", ref m_slopeDegrees, 5.0f, 30.0f, "%.0f deg");
        rebuild |= UI.SliderFloat("Gully", ref m_gullyDegrees, 0.0f, 40.0f, "%.0f deg");
        rebuild |= UI.SliderFloat("Jitter", ref m_jitter, 0.0f, 0.45f, "%.2f");
        relaunch |= UI.Combo("Probe", ref m_probe, GhostUtil.s_probeShapeNames, GhostUtil.e_probeShapeCount);
        relaunch |= UI.Checkbox("Upright", ref m_upright);
        relaunch |= UI.SliderFloat("Drop Height", ref m_dropHeight, 0.0f, 2.0f, "%.2f m");
        relaunch |= UI.SliderFloat("Offset", ref m_offset, 0.0f, 0.5f, "%.2f m");
        relaunch |= UI.SliderFloat("Yaw", ref m_yaw, 0.0f, 45.0f, "%.0f deg");
        UI.Checkbox("Show Cone", ref m_showCone);
        relaunch |= UI.Button("Launch");

        if (rebuild)
        {
            BuildGround();
        }

        if (rebuild || relaunch)
        {
            ResetStats();
            Launch();
        }

        return true;
    }

    static readonly int[] m_spokeCounts = { 4, 6, 8, 12 };

    b3BodyId m_probeId;
    int m_spokeIndex;
    float m_slopeDegrees;
    float m_gullyDegrees;
    float m_jitter;
    int m_probe;
    bool m_upright;
    float m_dropHeight;
    float m_offset;
    float m_yaw;
    bool m_showCone;

    int m_spokeCount;
    b3Vec3 m_hub;
    readonly b3Vec3[] m_ring = new b3Vec3[m_maxSpokes];
    readonly int[] m_spokeKinds = new int[m_maxSpokes];
    int m_convexCount;
    int m_concaveCount;
    int m_flatCount;
    float m_minHeight;
    readonly List<b3Vec3> m_coneDirections = new List<b3Vec3>();

    int m_runSteps;
    RunStats m_current;
    RunStats m_last;
    readonly int[] m_outcomeCounts = new int[(int)Outcome.e_outcomeCount];
}

// A long run through grid vertices. At the 45 degree heading the path meets a vertex in every cell, so
// rare vertex misses add up instead of hiding in one crossing. The wave crests and the default diagonals
// both cross that heading, so the path is a mirror line of the mesh and a clean run keeps its line and
// heading. Diagonals along the path fold the wave cells under it into ridges the body rolls off.
public unsafe class DiagonalRoll : GhostSample
{
    public const float m_halfExtent = 20.0f;
    public const float m_runLength = 50.0f;
    public const int m_settleSteps = 10;

    public struct RunStats
    {
        public float startEnergy;
        public float startKinetic;
        public float sumSquaredVelocity;
        public float distance;
        public float loss;
        public float lateral;
        public float drift;
        public int steps;
        public int ghosts;
        public bool valid;
    }

    public DiagonalRoll(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(20.0f, 25.0f, 8.0f, V3(-17.0f, 0.0f, -17.0f));
        }

        // Gentle enough that a sphere at 5 m/s keeps contact over the crests
        m_wave = true;
        m_amplitude = 0.1f;
        m_wavelength = 6.0f;
        m_cellSize = 0.25f;
        m_diagonal = GhostUtil.e_diagonalBackward;
        m_probe = GhostUtil.e_probeSphere;
        m_speed = 5.0f;
        m_headingDegrees = 45.0f;
        m_offset = 0.0f;
        m_probeId = b3_nullBodyId;

        BuildGround();
        ResetCounters();
        Launch();
    }

    protected override void ResetCounters()
    {
        base.ResetCounters();
        m_last = default;
        m_runCount = 0;
    }

    // Crests run along x + z = constant
    float GetHeight(float x, float z)
    {
        if (m_wave == false)
        {
            return 0.0f;
        }

        return m_amplitude * MathF.Sin(2.0f * B3_PI * (x + z) / (MathF.Sqrt(2.0f) * m_wavelength));
    }

    void BuildGround()
    {
        // An even count keeps a vertex at the origin, so the heading line through it meets the vertices
        int halfCount = b3MaxInt(1, (int)(m_halfExtent / m_cellSize + 0.5f));
        m_actualCellSize = m_halfExtent / (float)halfCount;
        float[] samples = GhostUtil.MakeSamples(-m_halfExtent, m_halfExtent, 2 * halfCount);

        List<b3Vec3> vertices = new List<b3Vec3>();
        List<int> indices = new List<int>();
        GhostUtil.AddGrid(vertices, indices, samples, samples, (i, j) => GetHeight(samples[i], samples[j]), m_diagonal);
        CreateGround(vertices, indices);
    }

    b3Vec3 GetDirection()
    {
        float angle = m_headingDegrees * B3_DEG_TO_RAD;
        return V3(MathF.Cos(angle), 0.0f, MathF.Sin(angle));
    }

    void Launch()
    {
        if (B3_IS_NON_NULL(m_probeId))
        {
            b3DestroyBody(m_probeId);
        }

        b3Vec3 d = GetDirection();
        b3Vec3 perp = V3(-d.z, 0.0f, d.x);
        b3Vec3 start = -0.5f * m_runLength * d + m_offset * perp;
        start.y = GetHeight(start.x, start.z) + GhostUtil.GetProbeRadius(m_probe) + 0.01f;
        m_start = start;

        m_probeId = CreateProbe(m_probe, b3ToPos(start), d, 0.0f, m_speed);
        m_followId = m_probeId;
        m_lastHeight = start.y;

        m_current = default;
        m_current.startEnergy = GhostUtil.GetSpecificEnergy(m_probeId, b3World_GetGravity(m_worldId));
        m_current.startKinetic = GhostUtil.GetSpecificKinetic(m_probeId);
        ClearHistory();
    }

    void Finish(ref RunStats stats)
    {
        b3Vec3 d = GetDirection();
        b3Vec3 perp = V3(-d.z, 0.0f, d.x);
        b3Vec3 position = b3ToVec3(b3Body_GetWorldCenter(m_probeId));
        b3Vec3 velocity = b3Body_GetLinearVelocity(m_probeId);

        float lost = stats.startEnergy - GhostUtil.GetSpecificEnergy(m_probeId, b3World_GetGravity(m_worldId));
        stats.loss = stats.startKinetic > 0.0f ? 100.0f * lost / stats.startKinetic : 0.0f;
        stats.lateral = b3Dot(position - m_start, perp);
        stats.drift = MathF.Atan2(b3Dot(velocity, perp), b3Dot(velocity, d)) / B3_DEG_TO_RAD;
    }

    public override void Step()
    {
        b3Pos center = b3Body_GetWorldCenter(m_probeId);

        base.Step();

        if (m_didStep)
        {
            m_current.ghosts += CountGhosts(m_probeId, center);

            b3Vec3 position = b3ToVec3(b3Body_GetWorldCenter(m_probeId));
            float verticalSpeed = GetVerticalSpeed(position.y);
            m_current.steps += 1;

            // Skip the drop onto the ground
            if (m_current.steps > m_settleSteps)
            {
                m_current.sumSquaredVelocity += verticalSpeed * verticalSpeed;
            }
            m_current.distance = b3Dot(position - m_start, GetDirection());
            PushHistory(verticalSpeed);

            float edge = m_halfExtent - 0.5f;
            bool done = m_current.distance > m_runLength || b3AbsFloat(position.x) > edge || b3AbsFloat(position.z) > edge ||
                        position.y < -3.0f || m_current.steps > 1800;
            if (done)
            {
                Finish(ref m_current);
                m_current.valid = true;
                m_last = m_current;
                m_runCount += 1;
                Launch();
            }
        }

        DrawGhosts();

        b3Vec3 d = GetDirection();
        b3Vec3 lift = V3(0.0f, m_wave ? m_amplitude + 0.02f : 0.02f, 0.0f);
        DrawLine(b3ToPos(m_start + lift), b3ToPos(m_start + m_runLength * d + lift), MakeColor(b3_colorYellow));

        DrawTextLine("cell %.3f m, completed runs %d", m_actualCellSize, m_runCount);
        DrawGhostSummary();

        RunStats current = m_current;
        Finish(ref current);
        DrawRun("current", in current);
        if (m_last.valid)
        {
            DrawRun("last", in m_last);
        }
    }

    void DrawRun(string label, in RunStats stats)
    {
        int sampleCount = stats.steps - m_settleSteps;
        float rms = sampleCount > 0 ? MathF.Sqrt(stats.sumSquaredVelocity / (float)sampleCount) : 0.0f;
        float perMeter = stats.distance > 0.0f ? (float)stats.ghosts / stats.distance : 0.0f;
        DrawTextLine("%s: %.1f m, ghosts %d (%.2f per m), energy loss %.1f%%, rms vy %.3f m/s, lateral %.3f m, drift %.2f deg",
                     label, stats.distance, stats.ghosts, perMeter, stats.loss, rms, stats.lateral, stats.drift);
    }

    public override bool DrawControls()
    {
        bool rebuild = false;
        bool relaunch = false;

        rebuild |= UI.Checkbox("Wave", ref m_wave);
        rebuild |= UI.SliderFloat("Amplitude", ref m_amplitude, 0.0f, 0.5f, "%.2f m");
        rebuild |= UI.SliderFloat("Wavelength", ref m_wavelength, 1.0f, 10.0f, "%.1f m");
        rebuild |= UI.SliderFloat("Cell Size", ref m_cellSize, 0.2f, 1.0f, "%.2f m");
        rebuild |= UI.Combo("Diagonals", ref m_diagonal, GhostUtil.s_diagonalNames, GhostUtil.e_diagonalModeCount);
        relaunch |= UI.Combo("Probe", ref m_probe, GhostUtil.s_probeShapeNames, GhostUtil.e_probeShapeCount);
        relaunch |= UI.SliderFloat("Speed", ref m_speed, 0.5f, 15.0f, "%.1f m/s");
        relaunch |= UI.SliderFloat("Heading", ref m_headingDegrees, 0.0f, 45.0f, "%.0f deg");
        relaunch |= UI.SliderFloat("Offset", ref m_offset, 0.0f, 0.5f, "%.2f m");
        relaunch |= UI.Button("Launch");

        DrawGhostControls();

        if (rebuild)
        {
            BuildGround();
        }

        if (rebuild || relaunch)
        {
            ResetCounters();
            Launch();
        }

        return true;
    }

    b3BodyId m_probeId;
    bool m_wave;
    float m_amplitude;
    float m_wavelength;
    float m_cellSize;
    float m_actualCellSize;
    int m_diagonal;
    int m_probe;
    float m_speed;
    float m_headingDegrees;
    float m_offset;

    b3Vec3 m_start;
    RunStats m_current;
    RunStats m_last;
    int m_runCount;
}

// Large bodies over thousands of triangles of a fine mesh, and a pile of small boxes for the everyday
// cost. Engines that cap the triangles or features they consider per pair can let ghosts back in where
// the cost is highest. Step time comes from the world profile, so the ghost count is not in it.
public unsafe class FineMeshLoad : GhostSample
{
    public const int m_timeCapacity = 60;
    public const int m_pileCount = 64;

    public enum LoadMode
    {
        e_largeBodies,
        e_pile,
        e_loadModeCount
    }

    public struct LargeStats
    {
        public int manifolds;
        public int points;
        public int ghosts;
        public float peakSpeed;
    }

    public FineMeshLoad(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(30.0f, 30.0f, 30.0f, V3(0.0f, 0.0f, 0.0f));
        }

        m_follow = false;
        m_showHistory = false;
        m_mode = (int)LoadMode.e_largeBodies;
        m_cellIndex = 0;
        m_speed = 3.0f;
        m_countGhosts = true;
        m_wallsId = b3_nullBodyId;

        Build();
    }

    protected override void ResetCounters()
    {
        base.ResetCounters();
        m_timeCount = 0;
        m_timeIndex = 0;
        m_maxStepTime = 0.0f;
        m_stepGhosts = 0;
        Array.Clear(m_largeStats);
    }

    void DestroyBodies()
    {
        foreach (b3BodyId bodyId in m_bodyIds)
        {
            b3DestroyBody(bodyId);
        }
        m_bodyIds.Clear();

        if (B3_IS_NON_NULL(m_wallsId))
        {
            b3DestroyBody(m_wallsId);
            m_wallsId = b3_nullBodyId;
        }
    }

    void Build()
    {
        DestroyBodies();

        List<b3Vec3> vertices = new List<b3Vec3>();
        List<int> indices = new List<int>();

        if (m_mode == (int)LoadMode.e_largeBodies)
        {
            float cellSize = m_cellSizes[m_cellIndex];
            int xCount = (int)(32.0f / cellSize + 0.5f);
            int zCount = (int)(20.0f / cellSize + 0.5f);
            float[] xs = GhostUtil.MakeSamples(-16.0f, 16.0f, xCount);
            float[] zs = GhostUtil.MakeSamples(-10.0f, 10.0f, zCount);
            GhostUtil.AddGrid(vertices, indices, xs, zs, (_, _) => 0.0f, GhostUtil.e_diagonalAlternate);
            CreateGround(vertices, indices);
            LaunchLarge();
        }
        else
        {
            float[] samples = GhostUtil.MakeSamples(-10.0f, 10.0f, 80);
            Func<int, int, float> height = (i, j) =>
            {
                float k = 2.0f * B3_PI / 4.0f;
                return 0.3f * MathF.Sin(k * samples[i]) * MathF.Sin(k * samples[j]);
            };
            GhostUtil.AddGrid(vertices, indices, samples, samples, height, GhostUtil.e_diagonalAlternate);
            CreateGround(vertices, indices);
            CreatePile();
        }

        ResetCounters();
    }

    void LaunchLarge()
    {
        DestroyBodies();

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.linearVelocity = V3(m_speed, 0.0f, 0.0f);
        bodyDef.enableSleep = false;

        // Recycling would skip the collision under test on some steps and make the step time bimodal
        bodyDef.enableContactRecycling = false;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.0f;

        // A 4 m box over about 3200 triangles at the finest cells
        bodyDef.position = V3(-13.0f, 0.5f, -5.0f);
        bodyDef.name = "big box";
        b3BodyId boxId = b3CreateBody(m_worldId, in bodyDef);
        b3BoxHull box = b3MakeBoxHull(2.0f, 0.5f, 2.0f);
        b3CreateHullShape(boxId, in shapeDef, in box._base);
        m_bodyIds.Add(boxId);

        // A 6 m capsule lying across the direction of travel
        bodyDef.position = V3(-13.0f, 0.5f, 5.0f);
        bodyDef.name = "long capsule";
        b3BodyId capsuleId = b3CreateBody(m_worldId, in bodyDef);
        b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, -2.5f), center2 = V3(0.0f, 0.0f, 2.5f), radius = 0.5f };
        b3CreateCapsuleShape(capsuleId, in shapeDef, in capsule);
        m_bodyIds.Add(capsuleId);

        // Ghosts accumulate over passes, the peak is per pass
        m_largeStats[0].peakSpeed = 0.0f;
        m_largeStats[1].peakSpeed = 0.0f;
        m_passSteps = 0;
    }

    void CreatePile()
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "walls";
        m_wallsId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        {
            // One hull at a time: the hull data has offsets relative to its own struct
            b3BoxHull wall = b3MakeOffsetBoxHull(10.5f, 1.5f, 0.5f, V3(0.0f, 1.0f, -10.5f));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);
            wall = b3MakeOffsetBoxHull(10.5f, 1.5f, 0.5f, V3(0.0f, 1.0f, 10.5f));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);
            wall = b3MakeOffsetBoxHull(0.5f, 1.5f, 10.5f, V3(-10.5f, 1.0f, 0.0f));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);
            wall = b3MakeOffsetBoxHull(0.5f, 1.5f, 10.5f, V3(10.5f, 1.0f, 0.0f));
            b3CreateHullShape(m_wallsId, in shapeDef, in wall._base);
        }

        b3BoxHull box = b3MakeBoxHull(0.1f, 0.1f, 0.1f);
        bodyDef.type = b3_dynamicBody;
        bodyDef.name = "pile box";
        float spacing = 0.3f;
        float start = -0.5f * spacing * (m_pileCount - 1);
        for (int i = 0; i < m_pileCount; ++i)
        {
            for (int j = 0; j < m_pileCount; ++j)
            {
                int index = m_pileCount * i + j;
                bodyDef.position = V3(start + spacing * i, 1.5f, start + spacing * j);
                bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Normalize(V3(1.0f, 2.0f, 3.0f)), 0.37f * (float)index);
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
                m_bodyIds.Add(bodyId);
            }
        }
    }

    public override void Step()
    {
        int bodyCount = m_bodyIds.Count;
        if (m_centers.Length != bodyCount)
        {
            m_centers = new b3Pos[bodyCount];
        }
        for (int i = 0; i < bodyCount; ++i)
        {
            m_centers[i] = b3Body_GetWorldCenter(m_bodyIds[i]);
        }

        base.Step();

        if (m_didStep)
        {
            b3Profile profile = b3World_GetProfile(m_worldId);
            m_stepTimes[m_timeIndex] = profile.step;
            m_collideTimes[m_timeIndex] = profile.collide;
            m_timeIndex = (m_timeIndex + 1) % m_timeCapacity;
            m_timeCount = b3MinInt(m_timeCount + 1, m_timeCapacity);
            m_maxStepTime = b3MaxFloat(m_maxStepTime, profile.step);

            m_stepGhosts = 0;
            if (m_countGhosts)
            {
                for (int i = 0; i < bodyCount; ++i)
                {
                    int ghostCount = CountGhosts(m_bodyIds[i], m_centers[i]);
                    m_stepGhosts += ghostCount;
                    if (m_mode == (int)LoadMode.e_largeBodies)
                    {
                        m_largeStats[i].ghosts += ghostCount;
                    }
                }
            }

            if (m_mode == (int)LoadMode.e_largeBodies)
            {
                UpdateLarge();
            }
        }

        DrawGhosts();

        float stepTime = 0.0f;
        float collideTime = 0.0f;
        for (int i = 0; i < m_timeCount; ++i)
        {
            stepTime += m_stepTimes[i];
            collideTime += m_collideTimes[i];
        }
        float scale = m_timeCount > 0 ? 1.0f / (float)m_timeCount : 0.0f;

        DrawTextLine("step %.2f ms, collide %.2f ms, averaged over %d steps, max step %.2f ms", scale * stepTime,
                     scale * collideTime, m_timeCount, m_maxStepTime);
        DrawGhostSummary();

        if (m_mode == (int)LoadMode.e_largeBodies)
        {
            float cellSize = m_cellSizes[m_cellIndex];
            int under = (int)(16.0f / (0.5f * cellSize * cellSize));
            DrawTextLine("triangles under the box: about %d", under);
            for (int i = 0; i < 2; ++i)
            {
                ref LargeStats stats = ref m_largeStats[i];
                DrawTextLine("%s: manifolds %d, points %d, ghosts %d, peak off plane speed %.3f m/s", s_largeNames[i], stats.manifolds,
                             stats.points, stats.ghosts, stats.peakSpeed);
            }
        }
        else
        {
            b3Counters counters = b3World_GetCounters(m_worldId);
            DrawTextLine("bodies %d, awake %d, contacts %d, ghosts this step %d", m_bodyIds.Count,
                         b3World_GetAwakeBodyCount(m_worldId), counters.contactCount, m_stepGhosts);
        }
    }

    // Off plane speed includes spin, since a ghost on flat ground tips or lifts the body. The first steps
    // settle the bodies onto the grid.
    void UpdateLarge()
    {
        m_passSteps += 1;
        bool settled = m_passSteps > 10;
        bool done = true;
        b3ContactData* contacts = stackalloc b3ContactData[4];
        for (int i = 0; i < 2; ++i)
        {
            b3BodyId bodyId = m_bodyIds[i];
            ref LargeStats stats = ref m_largeStats[i];

            int contactCount = b3Body_GetContactData(bodyId, contacts, 4);
            stats.manifolds = 0;
            stats.points = 0;
            for (int j = 0; j < contactCount; ++j)
            {
                stats.manifolds += contacts[j].manifoldCount;
                for (int k = 0; k < contacts[j].manifoldCount; ++k)
                {
                    stats.points += contacts[j].manifolds[k].pointCount;
                }
            }

            b3Vec3 v = b3Body_GetLinearVelocity(bodyId);
            b3Vec3 w = b3Body_GetAngularVelocity(bodyId);
            float offPlane = b3AbsFloat(v.y) + b3Length(w);
            stats.peakSpeed = settled ? b3MaxFloat(stats.peakSpeed, offPlane) : 0.0f;

            done = done && (float)b3Body_GetPosition(bodyId).x > 13.0f;
        }

        if (done)
        {
            LaunchLarge();
        }
    }

    static readonly string[] s_largeNames = { "box", "capsule" };
    static readonly string[] s_modeNames = { "Large Bodies", "Pile" };
    static readonly string[] s_cellNames = { "0.1 m", "0.25 m", "0.5 m" };

    public override bool DrawControls()
    {
        bool rebuild = false;

        rebuild |= UI.Combo("Mode", ref m_mode, s_modeNames, (int)LoadMode.e_loadModeCount);
        if (m_mode == (int)LoadMode.e_largeBodies)
        {
            rebuild |= UI.Combo("Cell Size", ref m_cellIndex, s_cellNames, s_cellNames.Length);
            if (UI.SliderFloat("Speed", ref m_speed, 0.0f, 10.0f, "%.1f m/s"))
            {
                LaunchLarge();
            }
        }

        rebuild |= UI.Button("Restart");
        UI.Checkbox("Count Ghosts", ref m_countGhosts);

        DrawGhostControls();

        if (rebuild)
        {
            Build();
        }

        return true;
    }

    static readonly float[] m_cellSizes = { 0.1f, 0.25f, 0.5f };

    int m_mode;
    int m_cellIndex;
    float m_speed;
    bool m_countGhosts;

    readonly List<b3BodyId> m_bodyIds = new List<b3BodyId>();
    b3Pos[] m_centers = Array.Empty<b3Pos>();
    b3BodyId m_wallsId;

    readonly LargeStats[] m_largeStats = new LargeStats[2];
    int m_passSteps;
    readonly float[] m_stepTimes = new float[m_timeCapacity];
    readonly float[] m_collideTimes = new float[m_timeCapacity];
    int m_timeCount;
    int m_timeIndex;
    float m_maxStepTime;
    int m_stepGhosts;
}

// Ghost collision scenes. The scenes, launch and ghost test live in shared/ghost_collisions.c so the
// headless ghost scan measures the same thing.
public unsafe class GhostCollisions : Sample
{
    public const int m_markerCapacity = 256;

    public GhostCollisions(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(90.0f, 20.0f, 30.0f, V3(0.0f, 1.0f, 0.0f));
        }

        m_data = CreateGhostCollisions(m_worldId, GetDefaultGhostSettings());
    }

    public override void Dispose()
    {
        DestroyGhostCollisions(ref m_data);
        base.Dispose();
    }

    public override void Step()
    {
        base.Step();

        if (m_didStep)
        {
            const int reportCapacity = 16;
            GhostReport* reports = stackalloc GhostReport[reportCapacity];
            int ghostCount = UpdateGhostCollisions(m_worldId, ref m_data, reports, reportCapacity);
            ghostCount = b3MinInt(ghostCount, reportCapacity);
            for (int i = 0; i < ghostCount; ++i)
            {
                m_markers[m_markerIndex] = new Marker { point = reports[i].point, normal = reports[i].normal };
                m_markerIndex = (m_markerIndex + 1) % m_markerCapacity;
                m_markerCount = b3MinInt(m_markerCount + 1, m_markerCapacity);
            }
        }

        for (int i = 0; i < m_markerCount; ++i)
        {
            b3Pos p = m_markers[i].point;
            DrawPoint(p, 8.0f, MakeColor(b3_colorRed));
            DrawLine(p, p + 0.5f * m_markers[i].normal, MakeColor(b3_colorRed));
        }

        b3Vec3 velocity = b3Body_GetLinearVelocity(m_data.bodyId);
        DrawTextLine("ghost manifolds: %d this run, %d total over %d runs", m_data.runGhostCount, m_data.ghostCount,
                     m_data.runCount + 1);
        DrawTextLine("speed: %.2f m/s, vertical velocity: %.2f m/s", b3Length(velocity), velocity.y);
    }

    public override bool DrawControls()
    {
        ref GhostSettings settings = ref m_data.settings;
        bool rebuild = false;
        bool relaunch = false;

        int scene = (int)settings.scene;
        if (UI.Combo("Scene", ref scene, g_ghostSceneNames, (int)GhostScene.e_ghostSceneCount))
        {
            settings.scene = (GhostScene)scene;
            rebuild = true;

            // The chamfer ghost needs the s&box character, a fixed rotation hull without speculative contact
            if (settings.scene == GhostScene.e_ghostChamfer)
            {
                settings.fixedRotation = true;
                settings.speculative = false;
                if (settings.body != e_ghostBox && settings.body != e_ghostCylinder)
                {
                    settings.body = e_ghostBox;
                }
                relaunch = true;
            }

            // The beams ghost needs the s&box character hovering on speculative contacts
            if (settings.scene == GhostScene.e_ghostBeams)
            {
                settings.fixedRotation = true;
                settings.speculative = true;
                settings.speed = GHOST_BEAM_SPEED;
                if (settings.body != e_ghostBox && settings.body != e_ghostCylinder)
                {
                    settings.body = e_ghostBox;
                }
                relaunch = true;
            }

            if (settings.scene == GhostScene.e_ghostInternal)
            {
                m_camera.SetView(60.0f, 20.0f, 160.0f, V3(0.0f, 30.0f, 0.0f));
            }
            else
            {
                m_camera.SetView(90.0f, 20.0f, 30.0f, V3(0.0f, 1.0f, 0.0f));
            }
        }

        if (settings.scene == GhostScene.e_ghostInternal)
        {
            rebuild |= UI.Combo("Preset", ref settings.peelPreset, g_ghostPeelPresetNames, GHOST_PEEL_PRESET_COUNT);
        }

        int body = (int)settings.body;
        if (UI.Combo("Body", ref body, g_ghostBodyNames, (int)e_ghostBodyCount))
        {
            settings.body = (GhostBody)body;
            relaunch = true;
        }

        rebuild |= UI.Checkbox("Mirror", ref settings.mirror);
        rebuild |= UI.Checkbox("Height Field", ref settings.heightField);
        rebuild |= UI.SliderFloat("Cell Size", ref settings.cellSize, 0.1f, 1.0f, "%.2f m");
        relaunch |= UI.SliderFloat("Speed", ref settings.speed, 0.0f, 15.0f, "%.1f m/s");
        relaunch |= UI.SliderFloat("Yaw", ref settings.yaw, 0.0f, 45.0f, "%.0f deg");
        relaunch |= UI.SliderFloat("Friction", ref settings.friction, 0.0f, 1.0f, "%.2f");
        relaunch |= UI.Checkbox("Fixed Rotation", ref settings.fixedRotation);
        relaunch |= UI.Checkbox("Speculative", ref settings.speculative);
        relaunch |= UI.Button("Launch");

        if (UI.Button("Reset Counters"))
        {
            m_data.ghostCount = 0;
            m_data.runGhostCount = 0;
            m_data.runCount = 0;
            m_markerCount = 0;
            m_markerIndex = 0;
        }

        if (rebuild)
        {
            CreateGhostGround(m_worldId, ref m_data);
            m_markerCount = 0;
            m_markerIndex = 0;
        }

        if (rebuild || relaunch)
        {
            LaunchGhostBody(m_worldId, ref m_data);
        }

        return true;
    }

    public struct Marker
    {
        public b3Pos point;
        public b3Vec3 normal;
    }

    GhostCollisionsData m_data;
    readonly Marker[] m_markers = new Marker[m_markerCapacity];
    int m_markerCount = 0;
    int m_markerIndex = 0;
}

// A closed conveyor circuit swept from a cross section and finely tessellated, so every body slides over
// thousands of internal edges. Belts carry bodies over a washboard, up a spiral lift and a bumpy escalator,
// then off a sharp drop where gravity takes them down a banked trough spiral back to the start.
// A pushing manifold is counted as a ghost when its normal matches no nearby triangle and does not lie
// on the arc between two triangles that meet at a convex crease.
public unsafe class ConveyorCircuit : Sample
{
    public enum BodyType
    {
        e_mixedBody,
        e_boxBody,
        e_capsuleBody,
        e_sphereBody,
        e_cylinderBody,
        e_bodyTypeCount
    }

    public const int m_maxBodies = 300;
    public const int m_markerCapacity = 256;

    // Material 0 is the rails and skirts, then the slide, then the belt directions
    public const int m_slideMaterial = 1;
    public const int m_firstBeltMaterial = 2;
    public const int m_yawBinCount = 128;
    public const int m_materialCount = m_firstBeltMaterial + m_yawBinCount;

    public const int m_segmentCount = 4;
    public const int m_slideSegment = 3;

    // Skirt, lip, inner wall, floor, inner wall, lip, skirt
    public const int m_profileSegmentCount = 7;
    public const int m_floorSegment = 3;

    // Half turns, so each spiral reverses the heading and the loop closes
    public const float m_liftTurns = 2.5f;
    public const float m_slideTurns = 1.5f;

    public const float m_radius = 4.5f;
    public const float m_straightLength = 16.0f;
    public const float m_halfWidth = 1.0f;
    public const float m_railHeight = 0.35f;
    public const float m_railThickness = 0.08f;
    public const float m_skirtDepth = 0.4f;
    public const float m_baseHeight = 1.0f;
    public const float m_liftHeight = 5.0f;
    public const float m_bumpStart = 5.0f;
    public const float m_bumpEnd = 11.0f;
    public const float m_bumpLength = 1.0f;
    public const float m_bumpHeight = 0.06f;
    public const float m_escalatorRise = 1.5f;
    public const float m_stepLength = 1.5f;
    public const float m_stepHeight = 0.15f;
    public const float m_dropLength = 2.5f;
    public const float m_troughBlendLength = 2.0f;
    public const float m_floorArcAngle = 55.0f * B3_DEG_TO_RAD;
    public const float m_bankAngle = 20.0f * B3_DEG_TO_RAD;
    public const float m_bankRampFraction = 0.2f;
    public const float m_spawnDistance = 3.0f;
    public const float m_heatBinLength = 1.0f;
    public const int m_trackWindow = 6;

    public struct Segment
    {
        public float length;
        public float curvature;
        public string name;
    }

    public enum GhostClass
    {
        e_faceGhost,
        e_edgeGhost,
        e_vertexGhost,
        e_otherGhost,
        e_ghostClassCount
    }

    public struct Marker
    {
        public b3Pos point;
        public b3Vec3 normal;
    }

    public ConveyorCircuit(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(-135.0f, 35.0f, 27.5f, V3(0.0f, -1.0f, 2.0f));
        }

        AddGroundBox(30.0f);

        m_segments[0] = new Segment { length = m_straightLength, curvature = 0.0f, name = "bottom straight" };
        m_segments[1] = new Segment { length = 2.0f * B3_PI * m_radius * m_liftTurns, curvature = 1.0f / m_radius, name = "spiral lift" };
        m_segments[2] = new Segment { length = m_straightLength, curvature = 0.0f, name = "escalator" };
        m_segments[m_slideSegment] = new Segment { length = 2.0f * B3_PI * m_radius * m_slideTurns, curvature = 1.0f / m_radius, name = "slide" };

        m_totalLength = 0.0f;
        for (int i = 0; i < m_segmentCount; ++i)
        {
            m_segmentStart[i] = m_totalLength;
            m_totalLength += m_segments[i].length;
        }

        m_cylinderHull = b3CreateCylinder(0.4f, 0.25f, -0.2f, 16);

        m_cellSize = 0.4f;
        m_beltSpeed = 5.0f;
        m_slideFriction = 0.01f;
        m_targetCount = 120;
        m_spawnInterval = 15;
        m_bodyType = BodyType.e_mixedBody;
        m_toleranceDegrees = 10.0f;
        m_contactRecycling = true;
        m_drawFlow = true;
        m_drawGhosts = false;
        m_drawHeat = false;

        m_groundId = b3_nullBodyId;
        m_bodyCount = 0;
        m_spawnIndex = 0;
        m_spawnTimer = 0;

        ResetCounters();
        CreateCircuit();
    }

    public override void Dispose()
    {
        DestroyCircuit();
        b3DestroyHull(m_cylinderHull);
        base.Dispose();
    }

    static float SmoothStep(float x)
    {
        x = b3ClampFloat(x, 0.0f, 1.0f);
        return x * x * (3.0f - 2.0f * x);
    }

    float GetSlideStart()
    {
        return m_segmentStart[m_slideSegment];
    }

    float EvaluateHeight(float s)
    {
        float lift0 = m_segmentStart[1];
        float lift1 = m_segmentStart[2];
        float slide0 = GetSlideStart();

        if (s < lift0)
        {
            if (m_bumpStart <= s && s <= m_bumpEnd)
            {
                float phase = 2.0f * B3_PI * (s - m_bumpStart) / m_bumpLength;
                return 0.5f * m_bumpHeight * (1.0f - MathF.Cos(phase));
            }

            return 0.0f;
        }

        if (s < lift1)
        {
            return m_liftHeight * SmoothStep((s - lift0) / (lift1 - lift0));
        }

        // Constant grade between parabolic blends, so every step sits on the same slope. The top blend
        // levels out at the lip so belt speed bodies fly off the edge instead of following the drop, and
        // it shares its length with the trough blend so the steps stay on the flat channel floor.
        if (s < slide0)
        {
            float t = s - lift1;
            float length = slide0 - lift1;
            float blend = m_troughBlendLength;
            float grade = m_escalatorRise / (length - blend);

            float h = m_liftHeight;
            if (t < blend)
            {
                h += 0.5f * grade * t * t / blend;
            }
            else if (t < length - blend)
            {
                h += grade * (t - 0.5f * blend);
            }
            else
            {
                float r = length - t;
                h += m_escalatorRise - 0.5f * grade * r * r / blend;
            }

            int stepCount = (int)((length - 2.0f * blend) / m_stepLength);
            float stepStart = 0.5f * (length - stepCount * m_stepLength);
            if (stepStart <= t && t <= stepStart + stepCount * m_stepLength)
            {
                float phase = 2.0f * B3_PI * (t - stepStart) / m_stepLength;
                h += 0.5f * m_stepHeight * (1.0f - MathF.Cos(phase));
            }

            return h;
        }

        // Steepest at the top so slow bodies leaving the belt keep moving, level at the bottom. The drop
        // sheds the escalator rise and flattens out where the base curve takes over.
        float u = (s - slide0) / m_segments[m_slideSegment].length;
        float height = m_liftHeight * (1.0f - 1.5f * u + 0.5f * u * u * u);

        float x = (s - slide0) / m_dropLength;
        if (x < 1.0f)
        {
            height += m_escalatorRise * (1.0f - MathF.Sin(0.5f * B3_PI * x));
        }

        return height;
    }

    // Zero for the belt channel and one for the slide trough, blended on the straights at either end
    float EvaluateTrough(float s)
    {
        float slide0 = GetSlideStart();
        if (s >= slide0)
        {
            return 1.0f;
        }

        float entry = (s - (slide0 - m_troughBlendLength)) / m_troughBlendLength;
        float exit = 1.0f - s / m_troughBlendLength;
        return SmoothStep(b3MaxFloat(entry, exit));
    }

    // The slide only turns left, so a positive bank always lowers the inside of the turn
    float EvaluateBank(float s)
    {
        float slide0 = GetSlideStart();
        if (s < slide0)
        {
            return 0.0f;
        }

        float u = (s - slide0) / m_segments[m_slideSegment].length;
        return m_bankAngle * SmoothStep(b3MinFloat(u, 1.0f - u) / m_bankRampFraction);
    }

    // Cross section in lateral and up coordinates, traversed with air on the left. The trough bends the
    // inner walls and floor onto one circular arc, so channel and trough share a grid and blend smoothly.
    b3Vec2 EvaluateProfile(int segment, float alpha, float trough)
    {
        float inner = m_halfWidth;
        float outer = m_halfWidth + m_railThickness;

        b3Vec2* channel = stackalloc b3Vec2[m_profileSegmentCount + 1]
        {
            V2(-outer, -m_skirtDepth), V2(-outer, m_railHeight), V2(-inner, m_railHeight), V2(-inner, 0.0f),
            V2(inner, 0.0f), V2(inner, m_railHeight), V2(outer, m_railHeight), V2(outer, -m_skirtDepth),
        };

        // The lips sit at the top of the arc
        b3Vec2* troughCorners = stackalloc b3Vec2[m_profileSegmentCount + 1]
        {
            V2(-outer, -m_skirtDepth), V2(-outer, inner), V2(-inner, inner), default, default, V2(inner, inner), V2(outer, inner),
            V2(outer, -m_skirtDepth),
        };

        b3Vec2 a = channel[segment];
        b3Vec2 b = channel[segment + 1];
        b3Vec2 p = V2(a.x + alpha * (b.x - a.x), a.y + alpha * (b.y - a.y));

        b3Vec2 q;
        if (m_floorSegment - 1 <= segment && segment <= m_floorSegment + 1)
        {
            float* angles = stackalloc float[4] { -0.5f * B3_PI, -m_floorArcAngle, m_floorArcAngle, 0.5f * B3_PI };
            int i = segment - (m_floorSegment - 1);
            float angle = angles[i] + alpha * (angles[i + 1] - angles[i]);
            q = V2(inner * MathF.Sin(angle), inner * (1.0f - MathF.Cos(angle)));
        }
        else
        {
            b3Vec2 ta = troughCorners[segment];
            b3Vec2 tb = troughCorners[segment + 1];
            q = V2(ta.x + alpha * (tb.x - ta.x), ta.y + alpha * (tb.y - ta.y));
        }

        return V2(p.x + trough * (q.x - p.x), p.y + trough * (q.y - p.y));
    }

    float GetProfileLength(int segment, float trough)
    {
        int sampleCount = 8;
        float length = 0.0f;
        b3Vec2 a = EvaluateProfile(segment, 0.0f, trough);
        for (int i = 1; i <= sampleCount; ++i)
        {
            b3Vec2 b = EvaluateProfile(segment, (float)i / (float)sampleCount, trough);
            length += MathF.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
            a = b;
        }

        return length;
    }

    b3Vec3 EvaluateCenter(float s)
    {
        float x = -0.5f * m_straightLength;
        float z = -m_radius;
        float yaw = 0.0f;
        float remaining = s;

        for (int i = 0; i < m_segmentCount && remaining > 0.0f; ++i)
        {
            float ds = b3MinFloat(remaining, m_segments[i].length);
            float k = m_segments[i].curvature;
            if (k == 0.0f)
            {
                x += ds * MathF.Cos(yaw);
                z += ds * MathF.Sin(yaw);
            }
            else
            {
                float yaw1 = yaw + k * ds;
                x += (MathF.Sin(yaw1) - MathF.Sin(yaw)) / k;
                z -= (MathF.Cos(yaw1) - MathF.Cos(yaw)) / k;
                yaw = yaw1;
            }

            remaining -= ds;
        }

        return V3(x, m_baseHeight + EvaluateHeight(s), z);
    }

    void BuildStations()
    {
        int count = b3MaxInt(32, (int)MathF.Ceiling(m_totalLength / m_cellSize));
        m_stations = new b3Vec3[count];
        m_stationDistances = new float[count];
        m_tangents = new b3Vec3[count];
        m_laterals = new b3Vec3[count];
        m_ups = new b3Vec3[count];
        m_troughs = new float[count];

        for (int k = 0; k < count; ++k)
        {
            float s = m_totalLength * (float)k / (float)count;
            m_stationDistances[k] = s;
            m_stations[k] = EvaluateCenter(s);
            m_troughs[k] = EvaluateTrough(s);
        }

        // The chord across each station bisects a crease, so the rails stay square to the belt
        for (int k = 0; k < count; ++k)
        {
            b3Vec3 next = m_stations[(k + 1) % count];
            b3Vec3 prev = m_stations[(k + count - 1) % count];
            b3Vec3 t = b3Normalize(next - prev);
            b3Vec3 l = b3Normalize(b3Cross(t, b3Vec3_axisY));
            b3Vec3 u = b3Cross(l, t);

            float bank = EvaluateBank(m_stationDistances[k]);
            float c = MathF.Cos(bank);
            float s = MathF.Sin(bank);
            m_tangents[k] = t;
            m_laterals[k] = c * l - s * u;
            m_ups[k] = c * u + s * l;
        }
    }

    b3SurfaceMaterial MakeMaterial(int index)
    {
        b3SurfaceMaterial material = b3DefaultSurfaceMaterial();
        if (index == 0)
        {
            material.friction = 0.2f;
            material.customColor = (uint)b3_colorCadetBlue;
            return material;
        }

        if (index == m_slideMaterial)
        {
            material.friction = m_slideFriction;
            material.customColor = (uint)b3_colorSilver;
            return material;
        }

        // Horizontal is enough, the solver projects tangent velocity onto the contact plane
        float yaw = -B3_PI + 2.0f * B3_PI * (float)(index - m_firstBeltMaterial) / (float)m_yawBinCount;
        material.friction = 0.8f;
        material.tangentVelocity = V3(m_beltSpeed * MathF.Cos(yaw), 0.0f, m_beltSpeed * MathF.Sin(yaw));
        material.customColor = (uint)b3_colorLightSteelBlue;
        return material;
    }

    int GetStationMaterial(int station, int profileSegment)
    {
        bool slide = m_stationDistances[station] >= GetSlideStart();
        if (slide && m_floorSegment - 1 <= profileSegment && profileSegment <= m_floorSegment + 1)
        {
            return m_slideMaterial;
        }

        if (slide == false && profileSegment == m_floorSegment)
        {
            int stationCount = m_stations.Length;
            b3Vec3 direction = m_stations[(station + 1) % stationCount] - m_stations[station];
            float yaw = MathF.Atan2(direction.z, direction.x);
            int bin = (int)MathF.Floor((yaw + B3_PI) / (2.0f * B3_PI) * m_yawBinCount + 0.5f);
            return m_firstBeltMaterial + bin % m_yawBinCount;
        }

        return 0;
    }

    void CreateCircuit()
    {
        BuildStations();

        // The last row repeats the first station and welds to it, closing the loop
        int stationCount = m_stations.Length;

        // Every station shares one column layout, sized for the longer of the two sections
        int* columnCounts = stackalloc int[m_profileSegmentCount];
        int columnTotal = 0;
        for (int j = 0; j < m_profileSegmentCount; ++j)
        {
            float length = b3MaxFloat(GetProfileLength(j, 0.0f), GetProfileLength(j, 1.0f));
            columnCounts[j] = b3MaxInt(1, (int)MathF.Ceiling(length / m_cellSize - 0.01f));
            columnTotal += columnCounts[j];
        }

        int stride = columnTotal + 1;

        List<b3Vec3> vertices = new List<b3Vec3>((stationCount + 1) * stride);
        List<int> indices = new List<int>();
        List<byte> materialIndices = new List<byte>();

        m_lipPoints = new b3Vec3[stationCount];
        for (int k = 0; k <= stationCount; ++k)
        {
            int station = k % stationCount;
            b3Vec3 center = m_stations[station];
            b3Vec3 lateral = m_laterals[station];
            b3Vec3 up = m_ups[station];
            float trough = m_troughs[station];

            b3Vec2 p = EvaluateProfile(0, 0.0f, trough);
            vertices.Add(center + p.x * lateral + p.y * up);

            for (int j = 0; j < m_profileSegmentCount; ++j)
            {
                for (int i = 1; i <= columnCounts[j]; ++i)
                {
                    p = EvaluateProfile(j, (float)i / (float)columnCounts[j], trough);
                    vertices.Add(center + p.x * lateral + p.y * up);
                }
            }

            if (k < stationCount)
            {
                p = EvaluateProfile(1, 0.0f, trough);
                m_lipPoints[k] = center + p.x * lateral + p.y * up;
            }
        }

        int* corners = stackalloc int[6];
        for (int k = 0; k < stationCount; ++k)
        {
            int column = 0;
            for (int j = 0; j < m_profileSegmentCount; ++j)
            {
                int material = GetStationMaterial(k, j);

                for (int i = 0; i < columnCounts[j]; ++i, ++column)
                {
                    int a = k * stride + column;
                    int b = a + 1;
                    int c = a + stride + 1;
                    int d = a + stride;

                    // Air is on the left of the profile direction
                    b3Vec3 expected = b3Cross(vertices[b] - vertices[a], m_tangents[k]);

                    corners[0] = a; corners[1] = b; corners[2] = c; corners[3] = c; corners[4] = d; corners[5] = a;
                    if (((k + column) & 1) != 0)
                    {
                        corners[0] = a; corners[1] = b; corners[2] = d; corners[3] = b; corners[4] = c; corners[5] = d;
                    }

                    for (int n = 0; n < 6; n += 3)
                    {
                        b3Vec3 v1 = vertices[corners[n]];
                        b3Vec3 v2 = vertices[corners[n + 1]];
                        b3Vec3 v3 = vertices[corners[n + 2]];
                        bool reversed = b3Dot(b3Cross(v2 - v1, v3 - v1), expected) < 0.0f;

                        indices.Add(corners[n]);
                        indices.Add(reversed ? corners[n + 2] : corners[n + 1]);
                        indices.Add(reversed ? corners[n + 1] : corners[n + 2]);
                        materialIndices.Add((byte)material);
                    }
                }
            }
        }

        fixed (b3Vec3* vertexPtr = CollectionsMarshal.AsSpan(vertices))
        fixed (int* indexPtr = CollectionsMarshal.AsSpan(indices))
        fixed (byte* materialPtr = CollectionsMarshal.AsSpan(materialIndices))
        {
            b3MeshDef meshDef = default;
            meshDef.vertices = vertexPtr;
            meshDef.indices = indexPtr;
            meshDef.materialIndices = materialPtr;
            meshDef.vertexCount = vertices.Count;
            meshDef.triangleCount = indices.Count / 3;
            meshDef.weldVertices = true;
            meshDef.weldTolerance = 0.001f;
            meshDef.identifyEdges = true;

            m_mesh = b3CreateMesh(in meshDef, ref Unsafe.NullRef<int>(), 0);
        }

        b3SurfaceMaterial* materials = stackalloc b3SurfaceMaterial[m_materialCount];
        for (int i = 0; i < m_materialCount; ++i)
        {
            materials[i] = MakeMaterial(i);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "circuit";
        m_groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.materials = materials;
        shapeDef.materialCount = m_materialCount;
        m_shapeId = b3CreateMeshShape(m_groundId, in shapeDef, in *m_mesh, b3Vec3_one);

        BuildAdjacency();

        m_heatBinCount = b3MaxInt(1, (int)(m_totalLength / m_heatBinLength + 0.5f));
        m_binGhosts = new int[m_heatBinCount];
        m_binManifolds = new int[m_heatBinCount];

        // Station indices changed, so every body needs a fresh search
        for (int i = 0; i < m_bodyCount; ++i)
        {
            m_bodyStations[i] = B3_NULL_INDEX;
        }

        m_markerCount = 0;
        m_markerIndex = 0;
    }

    // The body holding the mesh shapes must go before the mesh data
    void DestroyCircuit()
    {
        if (B3_IS_NON_NULL(m_groundId))
        {
            b3DestroyBody(m_groundId);
            m_groundId = b3_nullBodyId;
        }

        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
            m_mesh = null;
        }
    }

    void UpdateMaterials()
    {
        for (int i = 1; i < m_materialCount; ++i)
        {
            b3Shape_SetMeshMaterial(m_shapeId, MakeMaterial(i), i);
        }
    }

    b3Pos GetSpawnPosition()
    {
        b3Vec3 center = EvaluateCenter(m_spawnDistance);
        float lateral = RandomFloatRange(-0.6f, 0.6f);
        return b3ToPos(V3(center.x, center.y + 1.2f, center.z + lateral));
    }

    void SpawnBody()
    {
        int type = m_bodyType == BodyType.e_mixedBody ? 1 + m_spawnIndex % ((int)BodyType.e_bodyTypeCount - 1) : (int)m_bodyType;
        m_spawnIndex += 1;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.position = GetSpawnPosition();
        bodyDef.rotation = RandomQuat();

        // A jammed body would fall asleep on a moving belt
        bodyDef.enableSleep = false;
        bodyDef.enableContactRecycling = m_contactRecycling;
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.baseMaterial.friction = 0.6f;

        // Round bodies would roll back down the helix without it
        shapeDef.baseMaterial.rollingResistance = 0.3f;

        switch ((BodyType)type)
        {
            case BodyType.e_boxBody:
            {
                float halfLength = (m_spawnIndex & 1) != 0 ? 0.4f : 0.25f;
                b3BoxHull box = b3MakeBoxHull(halfLength, 0.15f, 0.25f);
                b3CreateHullShape(bodyId, in shapeDef, in box._base);
            }
            break;

            case BodyType.e_capsuleBody:
            {
                b3Capsule capsule = new b3Capsule { center1 = V3(-0.3f, 0.0f, 0.0f), center2 = V3(0.3f, 0.0f, 0.0f), radius = 0.15f };
                b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
            }
            break;

            case BodyType.e_sphereBody:
            {
                b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };
                b3CreateSphereShape(bodyId, in shapeDef, in sphere);
            }
            break;

            default:
                b3CreateHullShape(bodyId, in shapeDef, in *m_cylinderHull);
                break;
        }

        m_bodyIds[m_bodyCount] = bodyId;
        m_bodyStations[m_bodyCount] = B3_NULL_INDEX;
        m_bodyCount += 1;
    }

    void DestroyBodies()
    {
        for (int i = 0; i < m_bodyCount; ++i)
        {
            b3DestroyBody(m_bodyIds[i]);
        }

        m_bodyCount = 0;
        m_spawnIndex = 0;
        m_spawnTimer = 0;
    }

    void ResetCounters()
    {
        Array.Clear(m_classCounts);
        Array.Clear(m_flagCounts);
        m_ghostCount = 0;
        m_manifoldCount = 0;
        m_stepGhostCount = 0;
        m_recycleCount = 0;
        m_markerCount = 0;
        m_markerIndex = 0;
        Array.Clear(m_binGhosts);
        Array.Clear(m_binManifolds);
    }

    // Bodies move far less than a station per step, so a local search follows a body along the track and
    // keeps it from snapping to a spiral layer above or below. A body that fell off gets a full search.
    int FindStation(b3Vec3 point, int hint)
    {
        int count = m_stations.Length;
        int best = 0;
        float bestDistanceSquared = FLT_MAX;

        if (hint != B3_NULL_INDEX)
        {
            for (int offset = -m_trackWindow; offset <= m_trackWindow; ++offset)
            {
                int k = (hint + offset + count) % count;
                float distanceSquared = b3LengthSquared(point - m_stations[k]);
                if (distanceSquared < bestDistanceSquared)
                {
                    bestDistanceSquared = distanceSquared;
                    best = k;
                }
            }

            if (bestDistanceSquared < 4.0f)
            {
                return best;
            }
        }

        for (int k = 0; k < count; ++k)
        {
            float distanceSquared = b3LengthSquared(point - m_stations[k]);
            if (distanceSquared < bestDistanceSquared)
            {
                bestDistanceSquared = distanceSquared;
                best = k;
            }
        }

        return best;
    }

    int GetHeatBin(int station)
    {
        return (int)((long)station * m_heatBinCount / (long)m_stations.Length);
    }

    string GetSegmentName(float s)
    {
        int segment = 0;
        while (segment + 1 < m_segmentCount && s >= m_segmentStart[segment + 1])
        {
            segment += 1;
        }

        return m_segments[segment].name;
    }

    void BuildAdjacency()
    {
        GhostUtil.BuildAdjacency(m_mesh, ref m_triangleNormals, ref m_edgeNeighbors, ref m_vertexRings, ref m_vertexTriangles);
    }

    bool MatchesFace(b3Vec3 normal, int triangleIndex)
    {
        return b3Dot(normal, m_triangleNormals[triangleIndex]) >= m_cosTolerance;
    }

    // The normal cone of a convex edge is the arc between its two face normals. Neither face may rise
    // above the edge along the normal, so a concave edge only admits its face normals.
    bool AdmitsEdge(b3Vec3 normal, int triangleIndex, int edgeIndex)
    {
        int neighbor = m_edgeNeighbors[3 * triangleIndex + edgeIndex];
        if (MatchesFace(normal, triangleIndex) || (neighbor != B3_NULL_INDEX && MatchesFace(normal, neighbor)))
        {
            return true;
        }

        b3MeshTriangle* triangles = b3GetMeshTriangles(m_mesh);
        b3Vec3* vertices = b3GetMeshVertices(m_mesh);
        ref b3MeshTriangle tri = ref triangles[triangleIndex];
        int ia = GhostUtil.TriangleIndex(tri, edgeIndex);
        int ib = GhostUtil.TriangleIndex(tri, edgeIndex < 2 ? edgeIndex + 1 : 0);
        int ic = GhostUtil.TriangleIndex(tri, edgeIndex > 0 ? edgeIndex - 1 : 2);

        b3Vec3 a = vertices[ia];
        b3Vec3 axis = b3Normalize(vertices[ib] - a);
        if (b3AbsFloat(b3Dot(normal, axis)) > m_sinTolerance)
        {
            return false;
        }

        if (b3Dot(normal, GhostUtil.GetInwardDirection(a, axis, vertices[ic])) > m_sinTolerance)
        {
            return false;
        }

        if (neighbor != B3_NULL_INDEX)
        {
            ref b3MeshTriangle other = ref triangles[neighbor];
            for (int k = 0; k < 3; ++k)
            {
                int w = GhostUtil.TriangleIndex(other, k);
                if (w != ia && w != ib &&
                    b3Dot(normal, GhostUtil.GetInwardDirection(a, axis, vertices[w])) > m_sinTolerance)
                {
                    return false;
                }
            }
        }

        return true;
    }

    // A vertex normal is valid when the vertex is a local support point in that direction
    bool AdmitsVertex(b3Vec3 normal, int vertexIndex)
    {
        foreach (int t in m_vertexTriangles[vertexIndex])
        {
            if (MatchesFace(normal, t))
            {
                return true;
            }
        }

        b3Vec3* vertices = b3GetMeshVertices(m_mesh);
        b3Vec3 vertex = vertices[vertexIndex];
        foreach (int other in m_vertexRings[vertexIndex])
        {
            if (b3Dot(normal, b3Normalize(vertices[other] - vertex)) > m_sinTolerance)
            {
                return false;
            }
        }

        return true;
    }

    bool AdmitsPoint(b3Vec3 normal, in b3ManifoldPoint point)
    {
        ref b3MeshTriangle triangle = ref b3GetMeshTriangles(m_mesh)[point.triangleIndex];

        switch ((b3TriangleFeature)point.triangleFeature)
        {
            case b3_featureTriangleFace:
                return MatchesFace(normal, point.triangleIndex);

            case b3_featureEdge1:
            case b3_featureEdge2:
            case b3_featureEdge3:
                return AdmitsEdge(normal, point.triangleIndex, point.triangleFeature - (int)b3_featureEdge1);

            case b3_featureVertex1:
            case b3_featureVertex2:
            case b3_featureVertex3:
                return AdmitsVertex(normal, GhostUtil.TriangleIndex(triangle, point.triangleFeature - (int)b3_featureVertex1));

            default:
                // No feature was resolved, so any feature of the triangle may own the normal
                if (MatchesFace(normal, point.triangleIndex))
                {
                    return true;
                }

                for (int k = 0; k < 3; ++k)
                {
                    if (AdmitsEdge(normal, point.triangleIndex, k) || AdmitsVertex(normal, GhostUtil.TriangleIndex(triangle, k)))
                    {
                        return true;
                    }
                }

                return false;
        }
    }

    static GhostClass Classify(in b3ManifoldPoint point)
    {
        switch ((b3TriangleFeature)point.triangleFeature)
        {
            case b3_featureTriangleFace:
                return GhostClass.e_faceGhost;

            case b3_featureEdge1:
            case b3_featureEdge2:
            case b3_featureEdge3:
                return GhostClass.e_edgeGhost;

            case b3_featureVertex1:
            case b3_featureVertex2:
            case b3_featureVertex3:
                return GhostClass.e_vertexGhost;

            default:
                return GhostClass.e_otherGhost;
        }
    }

    void CountGhosts(b3BodyId bodyId, b3Pos center, int heatBin)
    {
        // Clustering merges manifolds whose normals agree within its threshold and hands them one normal,
        // so a point may carry a normal that far from its own feature
        float angle = m_toleranceDegrees * B3_DEG_TO_RAD + MathF.Acos(0.996f);
        m_cosTolerance = MathF.Cos(angle);
        m_sinTolerance = MathF.Sin(angle);

        b3ContactData* contacts = stackalloc b3ContactData[16];
        int contactCount = b3Body_GetContactData(bodyId, contacts, 16);

        for (int i = 0; i < contactCount; ++i)
        {
            bool bodyIsA = B3_ID_EQUALS(b3Shape_GetBody(contacts[i].shapeIdA), bodyId);
            b3ShapeId otherId = bodyIsA ? contacts[i].shapeIdB : contacts[i].shapeIdA;
            if (b3Shape_GetType(otherId) != b3_meshShape)
            {
                continue;
            }

            for (int j = 0; j < contacts[i].manifoldCount; ++j)
            {
                b3Manifold* manifold = contacts[i].manifolds + j;
                b3Vec3 normal = bodyIsA ? b3Neg(manifold->normal) : manifold->normal;

                // Speculative points that never pushed are harmless. Clustering hands every point the normal
                // of one member, so the manifold is sound if any pushing point owns that normal.
                int pushCount = 0;
                int firstPush = 0;
                bool admitted = false;
                for (int k = 0; k < manifold->pointCount && admitted == false; ++k)
                {
                    ref b3ManifoldPoint mp = ref manifold->points[k];
                    if (mp.totalNormalImpulse <= 0.0f)
                    {
                        continue;
                    }

                    firstPush = pushCount == 0 ? k : firstPush;
                    pushCount += 1;
                    admitted = AdmitsPoint(normal, mp);
                }

                if (pushCount == 0)
                {
                    continue;
                }

                m_manifoldCount += 1;
                m_binManifolds[heatBin] += 1;

                if (admitted)
                {
                    continue;
                }

                ref b3ManifoldPoint point = ref manifold->points[firstPush];
                m_ghostCount += 1;
                m_binGhosts[heatBin] += 1;
                m_stepGhostCount += 1;
                m_classCounts[(int)Classify(point)] += 1;
                for (int bit = 0; bit < m_flagCount; ++bit)
                {
                    m_flagCounts[bit] += (point.meshFlags >> bit) & 1;
                }

                b3Vec3 anchor = bodyIsA ? point.anchorA : point.anchorB;
                m_markers[m_markerIndex] = new Marker { point = b3OffsetPos(center, anchor), normal = normal };
                m_markerIndex = (m_markerIndex + 1) % m_markerCapacity;
                m_markerCount = b3MinInt(m_markerCount + 1, m_markerCapacity);
            }
        }
    }

    public override void Step()
    {
        // Contacts are computed at the start of the step and anchors stay relative to that body position.
        // A fast body moves past the margin within a step, so the end position would query the wrong triangles.
        for (int i = 0; i < m_bodyCount; ++i)
        {
            m_contactCenters[i] = b3Body_GetWorldCenter(m_bodyIds[i]);
        }

        base.Step();

        if (m_didStep)
        {
            m_stepGhostCount = 0;

            for (int i = 0; i < m_bodyCount; ++i)
            {
                b3BodyId bodyId = m_bodyIds[i];
                b3Pos position = b3Body_GetPosition(bodyId);

                // Off the belt and on the ground, so drop it back in at the start
                if (position.y < m_baseHeight - 0.5f)
                {
                    b3Body_SetTransform(bodyId, GetSpawnPosition(), RandomQuat());
                    b3Body_SetLinearVelocity(bodyId, b3Vec3_zero);
                    b3Body_SetAngularVelocity(bodyId, b3Vec3_zero);
                    m_bodyStations[i] = B3_NULL_INDEX;
                    m_recycleCount += 1;
                    continue;
                }

                m_bodyStations[i] = FindStation(b3ToVec3(m_contactCenters[i]), m_bodyStations[i]);
                CountGhosts(bodyId, m_contactCenters[i], GetHeatBin(m_bodyStations[i]));
            }

            m_spawnTimer += 1;
            if (m_bodyCount < m_targetCount && m_spawnTimer >= m_spawnInterval)
            {
                SpawnBody();
                m_spawnTimer = 0;
            }
        }

#if false
        // C: #if 0 in the original
        float rate = m_manifoldCount > 0 ? 1.0e6f * (float)m_ghostCount / (float)m_manifoldCount : 0.0f;
        DrawTextLine("ghost manifolds: %d this step, %d of %d pushing (%.0f ppm)", m_stepGhostCount, m_ghostCount,
                     m_manifoldCount, rate);
        DrawTextLine("ghost feature: face %d, edge %d, vertex %d, unresolved %d", m_classCounts[(int)GhostClass.e_faceGhost],
                     m_classCounts[(int)GhostClass.e_edgeGhost], m_classCounts[(int)GhostClass.e_vertexGhost],
                     m_classCounts[(int)GhostClass.e_otherGhost]);
        DrawTextLine("ghost origin: hull face %d, snapped %d, deep %d", m_flagCounts[0], m_flagCounts[1], m_flagCounts[2]);
        int worstBin = 0;
        for (int i = 1; i < m_heatBinCount; ++i)
        {
            worstBin = m_binGhosts[i] > m_binGhosts[worstBin] ? i : worstBin;
        }

        if (m_binGhosts[worstBin] > 0)
        {
            float s = ((float)worstBin + 0.5f) * m_totalLength / (float)m_heatBinCount;
            float binRate = 1.0e6f * (float)m_binGhosts[worstBin] / (float)m_binManifolds[worstBin];
            DrawTextLine("worst metre: %.0f m along the %s, %d ghosts (%.0f ppm)", s, GetSegmentName(s),
                         m_binGhosts[worstBin], binRate);
        }
        else
        {
            DrawTextLine("worst metre: none");
        }

        DrawTextLine("bodies: %d, recycled: %d", m_bodyCount, m_recycleCount);
        DrawTextLine("triangles: %d, stations: %d, length: %.0f m", m_mesh->triangleCount, m_stations.Length, m_totalLength);
#endif
    }

    public override void Render()
    {
        base.Render();

        int stationCount = m_stations.Length;

        if (m_drawFlow)
        {
            int stride = b3MaxInt(1, stationCount / 96);
            float slide0 = GetSlideStart();
            for (int k = 0; k < stationCount; k += stride)
            {
                if (m_stationDistances[k] >= slide0)
                {
                    continue;
                }

                b3Vec3 p = m_stations[k] + 0.05f * m_ups[k];
                b3Vec3 t = m_tangents[k];
                DrawArrow(b3ToPos(p), b3ToPos(p + 0.25f * m_beltSpeed * t), MakeColor(b3_colorGold));
            }
        }

        if (m_drawHeat)
        {
            DrawHeat();
        }

        if (m_drawGhosts)
        {
            for (int i = 0; i < m_markerCount; ++i)
            {
                b3Pos p = m_markers[i].point;
                DrawPoint(p, 8.0f, MakeColor(b3_colorRed));
                DrawLine(p, p + 0.5f * m_markers[i].normal, MakeColor(b3_colorRed));
            }
        }
    }

    // The strip runs along the outer lip. Each metre of track is a tick, gray before any traffic and green
    // while clean. Ghosts raise a bar whose height follows the count and whose color runs from gold to red
    // with the rate.
    void DrawHeat()
    {
        int stationCount = m_stations.Length;

        int maxGhosts = 1;
        float maxRate = 0.0f;
        for (int i = 0; i < m_heatBinCount; ++i)
        {
            maxGhosts = b3MaxInt(maxGhosts, m_binGhosts[i]);
            if (m_binManifolds[i] > 0)
            {
                maxRate = b3MaxFloat(maxRate, (float)m_binGhosts[i] / (float)m_binManifolds[i]);
            }
        }

        Vec4 idle = MakeColor(b3_colorDimGray);
        Vec4 clean = MakeColor(b3_colorLimeGreen);
        Vec4 low = MakeColor(b3_colorGold);
        Vec4 high = MakeColor(b3_colorRed);

        for (int i = 0; i < m_heatBinCount; ++i)
        {
            int first = (int)((long)i * stationCount / m_heatBinCount);
            int last = (int)((long)(i + 1) * stationCount / m_heatBinCount);
            b3Vec3 a = m_lipPoints[first] + 0.05f * b3Vec3_axisY;
            b3Vec3 b = m_lipPoints[last % stationCount] + 0.05f * b3Vec3_axisY;

            Vec4 color = m_binManifolds[i] > 0 ? clean : idle;
            DrawLineEx(b3ToPos(a), b3ToPos(b), color, 0.04f, OVERLAY_THICKNESS_WORLD, OVERLAY_OCCLUSION_DIM);

            if (m_binGhosts[i] == 0)
            {
                continue;
            }

            float rate = (float)m_binGhosts[i] / (float)m_binManifolds[i];
            float t = maxRate > 0.0f ? rate / maxRate : 1.0f;
            Vec4 barColor = MakeVec4(low.x + t * (high.x - low.x), low.y + t * (high.y - low.y),
                                     low.z + t * (high.z - low.z), 1.0f);

            float height = 0.2f + 1.8f * (float)m_binGhosts[i] / (float)maxGhosts;
            b3Vec3 @base = m_lipPoints[(first + last) / 2 % stationCount];
            DrawLineEx(b3ToPos(@base), b3ToPos(@base + height * b3Vec3_axisY), barColor, 0.08f,
                       OVERLAY_THICKNESS_WORLD, OVERLAY_OCCLUSION_DIM);
        }
    }

    static readonly string[] s_bodyNames = { "Mixed", "Box", "Capsule", "Sphere", "Cylinder" };

    public override bool DrawControls()
    {
        bool rebuild = false;
        bool respawn = false;

        UI.SliderFloat("Cell Size", ref m_cellSize, 0.1f, 0.5f, "%.2f m");
        rebuild |= UI.IsItemDeactivatedAfterEdit();

        if (UI.SliderFloat("Belt Speed", ref m_beltSpeed, 0.0f, 6.0f, "%.1f m/s"))
        {
            UpdateMaterials();
        }

        if (UI.SliderFloat("Slide Friction", ref m_slideFriction, 0.0f, 0.2f, "%.3f"))
        {
            UpdateMaterials();
        }

        UI.SliderInt("Body Count", ref m_targetCount, 1, m_maxBodies);
        UI.SliderInt("Spawn Interval", ref m_spawnInterval, 1, 60);

        int bodyType = (int)m_bodyType;
        if (UI.Combo("Bodies", ref bodyType, s_bodyNames, (int)BodyType.e_bodyTypeCount))
        {
            m_bodyType = (BodyType)bodyType;
            respawn = true;
        }

        if (UI.Checkbox("Contact Recycling", ref m_contactRecycling))
        {
            for (int i = 0; i < m_bodyCount; ++i)
            {
                b3Body_EnableContactRecycling(m_bodyIds[i], m_contactRecycling);
            }
        }

        UI.SliderFloat("Ghost Tolerance", ref m_toleranceDegrees, 1.0f, 20.0f, "%.0f deg");
        UI.Checkbox("Draw Flow", ref m_drawFlow);
        UI.Checkbox("Draw Ghosts", ref m_drawGhosts);
        UI.Checkbox("Draw Heat", ref m_drawHeat);

        respawn |= UI.Button("Respawn");
        if (UI.Button("Reset Counters"))
        {
            ResetCounters();
        }

        if (rebuild)
        {
            DestroyCircuit();
            CreateCircuit();
            ResetCounters();
        }

        if (respawn)
        {
            DestroyBodies();
            ResetCounters();
        }

        // Shrinking the count drops the newest bodies
        while (m_bodyCount > m_targetCount)
        {
            m_bodyCount -= 1;
            b3DestroyBody(m_bodyIds[m_bodyCount]);
        }

        return true;
    }

    readonly Segment[] m_segments = new Segment[m_segmentCount];
    readonly float[] m_segmentStart = new float[m_segmentCount];
    float m_totalLength;

    b3Vec3[] m_stations = Array.Empty<b3Vec3>();
    float[] m_stationDistances = Array.Empty<float>();
    b3Vec3[] m_tangents = Array.Empty<b3Vec3>();
    b3Vec3[] m_laterals = Array.Empty<b3Vec3>();
    b3Vec3[] m_ups = Array.Empty<b3Vec3>();
    float[] m_troughs = Array.Empty<float>();
    b3Vec3[] m_lipPoints = Array.Empty<b3Vec3>();

    int m_heatBinCount = 1;
    int[] m_binGhosts = Array.Empty<int>();
    int[] m_binManifolds = Array.Empty<int>();

    b3Vec3[] m_triangleNormals = Array.Empty<b3Vec3>();
    int[] m_edgeNeighbors = Array.Empty<int>();
    List<int>[] m_vertexRings = Array.Empty<List<int>>();
    List<int>[] m_vertexTriangles = Array.Empty<List<int>>();

    b3BodyId m_groundId;
    b3MeshData* m_mesh = null;
    b3ShapeId m_shapeId = default;
    b3HullData* m_cylinderHull;

    readonly b3BodyId[] m_bodyIds = new b3BodyId[m_maxBodies];
    readonly b3Pos[] m_contactCenters = new b3Pos[m_maxBodies];
    readonly int[] m_bodyStations = new int[m_maxBodies];
    int m_bodyCount;
    int m_spawnIndex;
    int m_spawnTimer;

    float m_cellSize;
    float m_beltSpeed;
    float m_slideFriction;
    int m_targetCount;
    int m_spawnInterval;
    BodyType m_bodyType;
    float m_toleranceDegrees;
    float m_cosTolerance = 1.0f;
    float m_sinTolerance = 0.0f;
    bool m_contactRecycling;
    bool m_drawFlow;
    bool m_drawGhosts;
    bool m_drawHeat;

    const int m_flagCount = 3;
    readonly int[] m_classCounts = new int[(int)GhostClass.e_ghostClassCount];
    readonly int[] m_flagCounts = new int[m_flagCount];
    int m_ghostCount;
    int m_manifoldCount;
    int m_stepGhostCount;
    int m_recycleCount;
    readonly Marker[] m_markers = new Marker[m_markerCapacity];
    int m_markerCount;
    int m_markerIndex;
}

static class SampleGhostRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Ghost", "Crest Ladder", c => new CrestLadder(c));
        SampleRegistry.RegisterSample("Ghost", "Hub Peak", c => new HubPeak(c));
        SampleRegistry.RegisterSample("Ghost", "Saddle Vertex", c => new SaddleVertex(c));
        SampleRegistry.RegisterSample("Ghost", "Diagonal Roll", c => new DiagonalRoll(c));
        SampleRegistry.RegisterSample("Ghost", "Fine Mesh Load", c => new FineMeshLoad(c));
        SampleRegistry.RegisterSample("Ghost", "Scenarios", c => new GhostCollisions(c));
        SampleRegistry.RegisterSample("Ghost", "Conveyor Circuit", c => new ConveyorCircuit(c));
    }
#pragma warning restore CA2255
}
