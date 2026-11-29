// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_manifold.cpp

using System.Runtime.CompilerServices;
using static Box3DSamples.Samples.Manifolds.GhostBuilders;
using UIColor = Sokol.GUI.UIColor;

namespace Box3DSamples.Samples.Manifolds;

// C: DrawGizmoControls + DrawTransformGizmo on ImGuizmo (TRANSLATE | ROTATE, world or local axes, Alt drag orbits
// the camera). Sokol.GUI has no gizmo, so this is a small stand-in with the same operations: drag an axis arrow to
// move the shape along that axis, drag a ring to turn it about that axis. It is drawn into the overlay from Render
// (the overlay of a frame is already submitted when DrawSampleWindows runs) and takes the sample mouse events.
// On a touch screen pick the "Grab" tap tool to drag a handle.
public sealed unsafe class TransformGizmo
{
    // -1 none, 0..2 translate along x, y, z, 3..5 rotate about x, y, z
    int m_active = -1;
    b3WorldTransform m_start;

    // World axis of the dragged handle, fixed for the drag
    b3Vec3 m_axis;

    // Translate: line parameter under the cursor at the grab. Rotate: unit vector from the center at the grab.
    float m_startParam;
    b3Vec3 m_startVector;

    const int ringSegments = 48;
    const float ringScale = 0.8f;

    public static void DrawControls(ref bool show, ref bool local)
    {
        UI.Checkbox("Gizmo (G)", ref show);
        UI.Checkbox("Local axes", ref local);
    }

    // A constant size on screen, like ImGuizmo
    static float HandleLength(Camera camera, b3Pos p)
    {
        float distance = b3Distance(p, camera.DrawOrigin());
        return 0.25f * distance * MathF.Tan(0.5f * camera.m_fov);
    }

    static b3Vec3 Axis(in b3WorldTransform transform, bool local, int index)
    {
        b3Vec3 axis = index == 0 ? b3Vec3_axisX : (index == 1 ? b3Vec3_axisY : b3Vec3_axisZ);
        return local ? b3RotateVector(transform.q, axis) : axis;
    }

    static void RingBasis(b3Vec3 axis, out b3Vec3 u, out b3Vec3 v)
    {
        u = b3Normalize(b3Perp(axis));
        v = b3Cross(axis, u);
    }

    static b3Pos RingPoint(b3Pos center, b3Vec3 u, b3Vec3 v, float radius, int i)
    {
        float angle = 2.0f * B3_PI * i / ringSegments;
        return b3OffsetPos(center, b3Add(b3MulSV(radius * MathF.Cos(angle), u), b3MulSV(radius * MathF.Sin(angle), v)));
    }

    // The view is eye relative, so points are placed against the draw origin
    static bool Project(Camera camera, b3Pos p, out float x, out float y)
    {
        return ProjectWorldToScreen(camera.View(), camera.Proj(), camera.m_width, camera.m_height, b3SubPos(p, camera.DrawOrigin()),
                                    out x, out y);
    }

    static float SegmentDistance(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay;
        float lengthSquared = dx * dx + dy * dy;
        float t = lengthSquared > 0.0f ? b3ClampFloat(((px - ax) * dx + (py - ay) * dy) / lengthSquared, 0.0f, 1.0f) : 0.0f;
        float ex = ax + t * dx - px, ey = ay + t * dy - py;
        return MathF.Sqrt(ex * ex + ey * ey);
    }

    int Pick(Camera camera, in b3WorldTransform transform, bool local, float x, float y)
    {
        float length = HandleLength(camera, transform.p);
        float bestDistance = 8.0f * MathF.Max(1.0f, Shell.Dpi);
        int best = -1;

        if (Project(camera, transform.p, out float cx, out float cy))
        {
            for (int i = 0; i < 3; ++i)
            {
                b3Pos tip = b3OffsetPos(transform.p, b3MulSV(length, Axis(transform, local, i)));
                if (Project(camera, tip, out float tx, out float ty))
                {
                    float distance = SegmentDistance(x, y, cx, cy, tx, ty);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = i;
                    }
                }
            }
        }

        // The arrows win over the rings
        if (best >= 0)
        {
            return best;
        }

        float radius = ringScale * length;
        for (int i = 0; i < 3; ++i)
        {
            RingBasis(Axis(transform, local, i), out b3Vec3 u, out b3Vec3 v);
            bool havePrevious = Project(camera, RingPoint(transform.p, u, v, radius, 0), out float x1, out float y1);
            for (int k = 1; k <= ringSegments; ++k)
            {
                bool haveNext = Project(camera, RingPoint(transform.p, u, v, radius, k), out float x2, out float y2);
                if (havePrevious && haveNext)
                {
                    float distance = SegmentDistance(x, y, x1, y1, x2, y2);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = 3 + i;
                    }
                }

                havePrevious = haveNext;
                x1 = x2;
                y1 = y2;
            }
        }

        return best;
    }

    // Closest point of the line center + t * axis to the pick ray
    static bool AxisParam(PickRay ray, b3Pos center, b3Vec3 axis, out float t)
    {
        t = 0.0f;
        b3Vec3 d = b3Normalize(ray.translation);
        b3Vec3 w = b3SubPos(center, ray.origin);
        float b = b3Dot(axis, d);
        float denominator = 1.0f - b * b;
        if (denominator < 1.0e-4f)
        {
            return false;
        }

        t = (b * b3Dot(d, w) - b3Dot(axis, w)) / denominator;
        return true;
    }

    // Unit vector from the center to the pick ray hit on the plane through the center
    static bool PlaneVector(PickRay ray, b3Pos center, b3Vec3 axis, out b3Vec3 vector)
    {
        vector = b3Vec3_zero;
        float denominator = b3Dot(axis, ray.translation);
        if (MathF.Abs(denominator) < 1.0e-6f)
        {
            return false;
        }

        float s = b3Dot(axis, b3SubPos(center, ray.origin)) / denominator;
        b3Pos hit = b3OffsetPos(ray.origin, b3MulSV(s, ray.translation));
        b3Vec3 offset = b3SubPos(hit, center);
        offset = b3MulSub(offset, b3Dot(offset, axis), axis);
        if (b3LengthSquared(offset) < 1.0e-12f)
        {
            return false;
        }

        vector = b3Normalize(offset);
        return true;
    }

    public void Draw(Camera camera, in b3WorldTransform transform, bool local, float mouseX, float mouseY)
    {
        int hot = m_active >= 0 ? m_active : Pick(camera, transform, local, mouseX, mouseY);
        float length = HandleLength(camera, transform.p);
        Vec4 hotColor = MakeColor(b3_colorYellow);

        for (int i = 0; i < 3; ++i)
        {
            Vec4 color = i == 0 ? MakeVec4(1.0f, 0.0f, 0.0f, 1.0f) : (i == 1 ? MakeVec4(0.0f, 1.0f, 0.0f, 1.0f) : MakeVec4(0.0f, 0.0f, 1.0f, 1.0f));
            b3Vec3 axis = Axis(transform, local, i);

            b3Pos tip = b3OffsetPos(transform.p, b3MulSV(length, axis));
            DrawArrowEx(transform.p, tip, hot == i ? hotColor : color, 3.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM, 0.15f);

            RingBasis(axis, out b3Vec3 u, out b3Vec3 v);
            float radius = ringScale * length;
            Vec4 ringColor = hot == 3 + i ? hotColor : color;
            float thickness = hot == 3 + i ? 3.0f : 2.0f;
            b3Pos previous = RingPoint(transform.p, u, v, radius, 0);
            for (int k = 1; k <= ringSegments; ++k)
            {
                b3Pos next = RingPoint(transform.p, u, v, radius, k);
                DrawLineEx(previous, next, ringColor, thickness, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM);
                previous = next;
            }
        }

        DrawPointEx(transform.p, MakeColor(b3_colorWhite), 6.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM);
    }

    // Returns true when a handle was grabbed
    public bool MouseDown(Camera camera, b3Vec2 p, int button, int modifiers, in b3WorldTransform transform, bool local)
    {
        // Alt drag orbits the camera. Ctrl is the touch Grab tool.
        if (button != 0 || (modifiers & ~MOD_CTRL) != 0)
        {
            return false;
        }

        int handle = Pick(camera, transform, local, p.x, p.y);
        if (handle < 0)
        {
            return false;
        }

        PickRay ray = camera.BuildPickRay(p.x, p.y);
        b3Vec3 axis = Axis(transform, local, handle % 3);
        if (handle < 3)
        {
            if (AxisParam(ray, transform.p, axis, out float t) == false)
            {
                return false;
            }

            m_startParam = t;
        }
        else
        {
            if (PlaneVector(ray, transform.p, axis, out b3Vec3 vector) == false)
            {
                return false;
            }

            m_startVector = vector;
        }

        m_axis = axis;
        m_start = transform;
        m_active = handle;
        return true;
    }

    public void MouseMove(Camera camera, b3Vec2 p, ref b3WorldTransform transform)
    {
        if (m_active < 0)
        {
            return;
        }

        PickRay ray = camera.BuildPickRay(p.x, p.y);
        if (m_active < 3)
        {
            if (AxisParam(ray, m_start.p, m_axis, out float t))
            {
                transform.p = b3OffsetPos(m_start.p, b3MulSV(t - m_startParam, m_axis));
            }
        }
        else if (PlaneVector(ray, m_start.p, m_axis, out b3Vec3 vector))
        {
            // The quaternion keeps the rotation orthonormal
            float angle = MathF.Atan2(b3Dot(m_axis, b3Cross(m_startVector, vector)), b3Dot(m_startVector, vector));
            transform.q = b3NormalizeQuat(b3MulQuat(b3MakeQuatFromAxisAngle(m_axis, angle), m_start.q));
            transform.p = m_start.p;
        }
    }

    public void MouseUp()
    {
        m_active = -1;
    }
}

public unsafe class Manifold : Sample
{
    public Manifold(SampleContext sampleContext) : base(sampleContext)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(35.0f, 30.0f, 50.0f, V3(0.0f, 5.0f, 0.0f));
        }

        m_points = (b3LocalManifoldPoint*)NativeMemory.AllocZeroed((nuint)(m_pointCapacity * sizeof(b3LocalManifoldPoint)));
        m_manifold = default;
        m_manifold.points = m_points;

        {
            m_transformA.p = V3(3.5f, 0.5f, 0.0f);
            m_transformA.q = b3MakeQuatFromAxisAngle(V3(0.0f, 1.0f, 0.0f), 0.5f * B3_PI);
        }

        {
            m_transformB.p = V3(0.0f, 1.5f, 3.5f);
            m_transformB.q = b3Quat_identity;
        }

        m_simplexCache = default;
        m_satCache = default;
        m_manualFeature = 0;
        m_drawPoints = true;
        m_useCache = false;
        m_showGizmo = true;
        m_gizmoLocal = false;
    }

    public override void Dispose()
    {
        NativeMemory.Free(m_points);
        m_points = null;
        base.Dispose();
    }

    public override void Render()
    {
        // C: drawn by DrawSampleWindows, see TransformGizmo
        if (m_showGizmo)
        {
            m_gizmo.Draw(m_camera, m_transformB, m_gizmoLocal, m_context.mouseX, m_context.mouseY);
        }

        DrawTextLine("count = %d", m_manifold.pointCount);

        DrawAxes(b3WorldTransform_identity, 0.5f);
        DrawGroundGrid(80);

        if (m_manifold.pointCount == 0 || m_drawPoints == false)
        {
            return;
        }

        float length = 0.5f * b3GetLengthUnitsPerMeter();
        b3Vec3 normal = b3RotateVector(m_transformA.q, m_manifold.normal);

        for (int pointIndex = 0; pointIndex < m_manifold.pointCount; ++pointIndex)
        {
            ref b3LocalManifoldPoint manifoldPoint = ref m_manifold.points[pointIndex];

            b3Pos point = b3TransformWorldPoint(m_transformA, manifoldPoint.point);

            DrawLine(point, point + length * normal, MakeColor(b3_colorWhite));

            if (manifoldPoint.separation > 0.0f)
            {
                DrawPoint(point, 10.0f, MakeColor(b3_colorWhite));
            }
            else
            {
                DrawPoint(point, 10.0f, MakeColor(b3_colorYellow));
            }

            DrawString3D(point, MakeColor(b3_colorWhite), CFormat.Format("   %.3f", manifoldPoint.separation));

            b3Vec3 perp = b3Perp(normal);
            b3FeaturePair pair = manifoldPoint.pair;
            DrawString3D(point + 0.025f * normal + 0.05f * perp, MakeColor(b3_colorPapayaWhip),
                         CFormat.Format("  %X:%X %X:%X", pair.owner1, pair.index1, pair.owner2, pair.index2));
        }

        base.Render();
    }

    public override bool HasSolverControls()
    {
        return false;
    }

    public override bool DrawControls()
    {
        UI.Checkbox("Use cache", ref m_useCache);
        if (m_useCache)
        {
            UI.RadioButton("auto", ref m_manualFeature, 0);
            UI.RadioButton("faceA", ref m_manualFeature, 1);
            UI.RadioButton("faceB", ref m_manualFeature, 2);
            UI.RadioButton("edgePair", ref m_manualFeature, 3);
        }

        UI.Checkbox("Draw Points", ref m_drawPoints);
        TransformGizmo.DrawControls(ref m_showGizmo, ref m_gizmoLocal);

        return true;
    }

    public override void Keyboard(int key, int action, int modifiers)
    {
        if (key == KEY_G && action == ACTION_PRESS && modifiers == 0)
        {
            m_showGizmo = !m_showGizmo;
        }
    }

    // The gizmo moves the shape, so keep the picking in Sample off
    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (m_showGizmo)
        {
            m_gizmo.MouseDown(m_camera, p, button, modifiers, m_transformB, m_gizmoLocal);
        }
    }

    public override void MouseMove(b3Vec2 p)
    {
        base.MouseMove(p);
        if (m_showGizmo)
        {
            m_gizmo.MouseMove(m_camera, p, ref m_transformB);
        }
        else
        {
            m_gizmo.MouseUp();
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        base.MouseUp(p, button);
        m_gizmo.MouseUp();
    }

    public const int m_pointCapacity = 64;
    public b3LocalManifold m_manifold;
    public b3LocalManifoldPoint* m_points;
    public b3WorldTransform m_transformA;
    public b3WorldTransform m_transformB;
    public b3SimplexCache m_simplexCache;
    public b3SATCache m_satCache;
    public int m_manualFeature;
    public bool m_useCache;
    public bool m_drawPoints;
    public bool m_showGizmo;
    public bool m_gizmoLocal;
    public readonly TransformGizmo m_gizmo = new TransformGizmo();
}

public unsafe class TriangleManifold : Sample
{
    public TriangleManifold(SampleContext sampleContext) : base(sampleContext)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(35.0f, 30.0f, 50.0f, V3(0.0f, 5.0f, 0.0f));
        }

        m_manifold = default;
        m_points = (b3LocalManifoldPoint*)NativeMemory.AllocZeroed((nuint)(m_pointCapacity * sizeof(b3LocalManifoldPoint)));
        m_manifold.points = m_points;

        {
            m_transformA.p = V3(3.5f, 0.5f, 0.0f);
            m_transformA.q = b3MakeQuatFromAxisAngle(V3(0.0f, 1.0f, 0.0f), 0.5f * B3_PI);
        }

        {
            m_transformB.p = V3(0.0f, 1.5f, 3.5f);
            m_transformB.q = b3Quat_identity;
        }

        m_simplexCache = default;
        m_satCache = default;
        m_useCache = false;

        m_manualFeature = 0;
        m_showGizmo = true;
        m_gizmoLocal = false;
    }

    public override void Dispose()
    {
        NativeMemory.Free(m_points);
        m_points = null;
        base.Dispose();
    }

    public override void Render()
    {
        // C: drawn by DrawSampleWindows, see TransformGizmo
        if (m_showGizmo)
        {
            m_gizmo.Draw(m_camera, m_transformB, m_gizmoLocal, m_context.mouseX, m_context.mouseY);
        }

        DrawTextLine("count = %d", m_manifold.pointCount);
        DrawTextLine("feature = %d", (int)m_manifold.feature);
        DrawTextLine("cache hit = %d", m_satCache.hit);

        DrawAxes(b3WorldTransform_identity, 1.0f);
        DrawGroundGrid(10);

        if (m_manifold.pointCount > 0)
        {
            float length = 0.5f * b3GetLengthUnitsPerMeter();
            b3Vec3 normal = b3RotateVector(m_transformB.q, m_manifold.normal);

            for (int pointIndex = 0; pointIndex < m_manifold.pointCount; ++pointIndex)
            {
                ref b3LocalManifoldPoint manifoldPoint = ref m_manifold.points[pointIndex];

                b3Pos point = b3TransformWorldPoint(m_transformB, manifoldPoint.point);
                DrawLine(point, point + length * normal, MakeColor(b3_colorWhite));

                if (manifoldPoint.separation > 0.0f)
                {
                    DrawPoint(point, 10.0f, MakeColor(b3_colorWhite));
                }
                else
                {
                    DrawPoint(point, 10.0f, MakeColor(b3_colorYellow));
                }

                DrawString3D(point, MakeColor(b3_colorWhite), CFormat.Format("  %.2f", 100.0f * manifoldPoint.separation));

                b3FeaturePair pair = manifoldPoint.pair;
                DrawString3D(point + 0.025f * normal, MakeColor(b3_colorPapayaWhip),
                             CFormat.Format("  %X:%X %X:%X", pair.owner1, pair.index1, pair.owner2, pair.index2));
            }
        }

        DrawTriangle(m_transformA, m_triangle[0], m_triangle[1], m_triangle[2], MakeColor(b3_colorCyan));

        b3Pos p1 = b3TransformWorldPoint(m_transformA, m_triangle[0]);
        b3Pos p2 = b3TransformWorldPoint(m_transformA, m_triangle[1]);
        b3Pos p3 = b3TransformWorldPoint(m_transformA, m_triangle[2]);
        DrawString3D(p1, MakeColor(b3_colorWhite), "0");
        DrawString3D(p2, MakeColor(b3_colorWhite), "1");
        DrawString3D(p3, MakeColor(b3_colorWhite), "2");

        b3Vec3 triangleNormal = b3Normalize(b3Cross(p2 - p1, p3 - p1));
        b3Pos center = p1 + (1.0f / 3.0f) * ((p2 - p1) + (p3 - p1));
        DrawArrow(center, center + 0.5f * triangleNormal, MakeColor(b3_colorMediumPurple));

        base.Render();
    }

    public override bool HasSolverControls()
    {
        return false;
    }

    public override bool DrawControls()
    {
        UI.Checkbox("Use cache", ref m_useCache);
        if (m_useCache)
        {
            UI.RadioButton("auto", ref m_manualFeature, 0);
            UI.RadioButton("faceA", ref m_manualFeature, 1);
            UI.RadioButton("faceB", ref m_manualFeature, 2);
            UI.RadioButton("edgePair", ref m_manualFeature, 3);
        }

        TransformGizmo.DrawControls(ref m_showGizmo, ref m_gizmoLocal);

        return true;
    }

    public override void Keyboard(int key, int action, int modifiers)
    {
        if (key == KEY_G && action == ACTION_PRESS && modifiers == 0)
        {
            m_showGizmo = !m_showGizmo;
        }
    }

    // The gizmo moves the shape, so keep the picking in Sample off
    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (m_showGizmo)
        {
            m_gizmo.MouseDown(m_camera, p, button, modifiers, m_transformB, m_gizmoLocal);
        }
    }

    public override void MouseMove(b3Vec2 p)
    {
        base.MouseMove(p);
        if (m_showGizmo)
        {
            m_gizmo.MouseMove(m_camera, p, ref m_transformB);
        }
        else
        {
            m_gizmo.MouseUp();
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        base.MouseUp(p, button);
        m_gizmo.MouseUp();
    }

    public const int m_pointCapacity = 8;
    public b3LocalManifold m_manifold;
    public b3LocalManifoldPoint* m_points;

    // Triangle transform
    public b3WorldTransform m_transformA;

    // Convex shape transform
    public b3WorldTransform m_transformB;

    public b3Vec3[] m_triangle = new b3Vec3[3];
    public b3SimplexCache m_simplexCache;
    public b3SATCache m_satCache;
    public int m_manualFeature;
    public bool m_useCache;
    public bool m_showGizmo;
    public bool m_gizmoLocal;
    public readonly TransformGizmo m_gizmo = new TransformGizmo();
}

public unsafe class SphereAndSphere : Manifold
{
    public SphereAndSphere(SampleContext sampleContext) : base(sampleContext)
    {
        m_sphere = new b3Sphere { center = V3(0.5f, 0.0f, -0.25f), radius = 2.0f };
    }

    public override void Render()
    {
        DrawSolidSphere(m_transformA, m_sphere, MakeColor(b3_colorGreen));
        DrawSolidSphere(m_transformB, m_sphere, MakeColor(b3_colorCyan));

        base.Render();
    }

    public override void Step()
    {
        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        {
            b3CollideSpheres(manifold, m_pointCapacity, in m_sphere, in m_sphere, transformBtoA);
        }
    }

    public static Sample Create(SampleContext sampleContext)
    {
        return new SphereAndSphere(sampleContext);
    }

    public b3Sphere m_sphere;
}

public unsafe class CapsuleAndSphere : Manifold
{
    public static Sample Create(SampleContext sampleContext)
    {
        return new CapsuleAndSphere(sampleContext);
    }

    public CapsuleAndSphere(SampleContext sampleContext) : base(sampleContext)
    {
        m_capsule = new b3Capsule { center1 = V3(-2.0f, 0.0f, 0.0f), center2 = V3(2.0f, 0.0f, 0.0f), radius = 1.0f };
        m_sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 2.0f };

        m_transformA = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(-4.0f, 0.0f, 0.0f), b3Quat_identity);
    }

    public override void Render()
    {
        DrawSolidCapsule(m_transformA, m_capsule, MakeColor(b3_colorCyan));
        DrawSolidSphere(m_transformB, m_sphere, MakeColor(b3_colorGreen));

        base.Render();
    }

    public override void Step()
    {
        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        {
            b3CollideCapsuleAndSphere(manifold, m_pointCapacity, in m_capsule, in m_sphere, transformBtoA);
        }
    }

    public b3Sphere m_sphere;
    public b3Capsule m_capsule;
}

public unsafe class HullAndSphere : Manifold
{
    public HullAndSphere(SampleContext sampleContext) : base(sampleContext)
    {
        m_sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 1.0f };
        m_hull = b3MakeBoxHull(2.0f, 0.5f, 0.5f);

        m_transformA = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(1.5f, 0.0f, 0.0f), b3Quat_identity);
    }

    public override void Render()
    {
        DrawHull(m_transformA, in m_hull._base, MakeColor(b3_colorCyan));
        DrawSolidSphere(m_transformB, m_sphere, MakeColor(b3_colorGreen));

        base.Render();
    }

    public override void Step()
    {
        if (m_useCache == false)
        {
            m_simplexCache = default;
        }

        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        fixed (b3SimplexCache* cache = &m_simplexCache)
        {
            b3CollideHullAndSphere(manifold, m_pointCapacity, in m_hull._base, in m_sphere, transformBtoA, cache);
        }
    }

    public static Sample Create(SampleContext sampleContext)
    {
        return new HullAndSphere(sampleContext);
    }

    public b3Sphere m_sphere;
    public b3BoxHull m_hull;
}

public unsafe class TriangleAndSphere : TriangleManifold
{
    public static Sample Create(SampleContext sampleContext)
    {
        return new TriangleAndSphere(sampleContext);
    }

    public TriangleAndSphere(SampleContext sampleContext) : base(sampleContext)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 10.0f, b3Pos_zero);
        }

        m_sphere = new b3Sphere { center = V3(0.0f, 0.0f, 0.0f), radius = 0.25f };
        m_triangle[0] = V3(0.0f, 0.0f, 0.0f);
        m_triangle[1] = V3(4.0f, 0.0f, 4.0f);
        m_triangle[2] = V3(4.0f, 0.0f, 0.0f);

        // b3Quat qA = b3MakeQuatFromAxisAngle( { 0.0f, 1.0f, 0.0f }, 2.0f );
        // m_transformA = { { 1.0f, 1.0f, 0.0f }, qA };

        m_transformA = b3WorldTransform_identity;
        m_transformB = T(V3(2.0f, 0.5f, 1.0f), b3Quat_identity);
    }

    public override void Render()
    {
        DrawSolidSphere(m_transformB, m_sphere, MakeColorAlpha(b3_colorGreen, 0.5f));

        base.Render();
    }

    public override void Step()
    {
        // Convert triangle to frame B
        b3Transform xf = b3InvMulWorldTransforms(m_transformB, m_transformA);
        b3Vec3* localTriangle = stackalloc b3Vec3[3];
        localTriangle[0] = b3TransformPoint(xf, m_triangle[0]);
        localTriangle[1] = b3TransformPoint(xf, m_triangle[1]);
        localTriangle[2] = b3TransformPoint(xf, m_triangle[2]);

        fixed (b3LocalManifold* manifold = &m_manifold)
        {
            b3CollideTriangleAndSphere(manifold, m_pointCapacity, in *localTriangle, in m_sphere);
        }
    }

    public b3Sphere m_sphere;
}

public unsafe class CapsuleAndCapsule : Manifold
{
    public CapsuleAndCapsule(SampleContext sampleContext) : base(sampleContext)
    {
        m_capsule = new b3Capsule { center1 = V3(-2.0f, 0.0f, 0.0f), center2 = V3(2.0f, 0.0f, 0.0f), radius = 1.0f };

        m_transformA = T(V3(1.0f, 1.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(-4.0f, 1.0f, 0.0f), b3Quat_identity);
    }

    public override void Render()
    {
        DrawSolidCapsule(m_transformA, m_capsule, MakeColor(b3_colorGreen));
        DrawSolidCapsule(m_transformB, m_capsule, MakeColor(b3_colorCyan));

        base.Render();
    }

    public override void Step()
    {
        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        {
            b3CollideCapsules(manifold, m_pointCapacity, in m_capsule, in m_capsule, transformBtoA);
        }
    }

    public static Sample Create(SampleContext sampleContext)
    {
        return new CapsuleAndCapsule(sampleContext);
    }

    public b3Capsule m_capsule;
}

public unsafe class CapsuleAndHull : Manifold
{
    public CapsuleAndHull(SampleContext sampleContext) : base(sampleContext)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 5.0f, b3Pos_zero);
        }

        m_capsule = new b3Capsule { center1 = V3(-1.0f, 0.0f, 0.0f), center2 = V3(1.0f, 0.0f, 0.0f), radius = 0.15f };
        m_hull = b3MakeBoxHull(1.0f, 0.5f, 0.5f);

        m_transformA = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(0.0f, 1.0f, 0.0f), b3Quat_identity);

        /*
            p	[ 1.58523774, 0.729615569, 0.451690674 ]	b3Vec3
            q	[ [ -0.00256555085, -0.0201825816, 0.126076236 ], 0.991811991 ]	b3Quat
         */
        // m_capsule = {
        //	{ 0.0799999982, -0.0151330000, -0.0918010026 }, { -0.0799999982, -0.0151330000,
        //-0.0918010026 }, 0.100000001 };
        // m_hull = b3CreateBox( { 0.5f, 1.0f, 1.5f } );

        m_transformB = T(V3(1.58523774f, 0.729615569f, 0.451690674f),
                         Q(-0.00256555085f, -0.0201825816f, 0.126076236f, 0.991811991f));
    }

    public override void Render()
    {
        DrawHull(m_transformA, in m_hull._base, MakeColor(b3_colorCyan));
        DrawSolidCapsule(m_transformB, m_capsule, MakeColor(b3_colorGreen));

        base.Render();
    }

    public override void Step()
    {
        if (m_useCache == false)
        {
            m_simplexCache = default;
        }

        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        fixed (b3SimplexCache* cache = &m_simplexCache)
        {
            b3CollideHullAndCapsule(manifold, m_pointCapacity, in m_hull._base, in m_capsule, transformBtoA, cache);
        }
    }

    public static Sample Create(SampleContext sampleContext)
    {
        return new CapsuleAndHull(sampleContext);
    }

    public b3BoxHull m_hull;
    public b3Capsule m_capsule;
}

public unsafe class TriangleAndCapsule : TriangleManifold
{
    public static Sample Create(SampleContext sampleContext)
    {
        return new TriangleAndCapsule(sampleContext);
    }

    public TriangleAndCapsule(SampleContext sampleContext) : base(sampleContext)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 10.0f, b3Pos_zero);
        }

        m_capsule = new b3Capsule { center1 = V3(-0.5f, 0.0f, 0.0f), center2 = V3(0.5f, 0.0f, 0.0f), radius = 0.05f };
        m_triangle[0] = V3(-4.0f, 0.0f, -4.0f);
        m_triangle[1] = V3(-4.0f, 0.0f, 0.0f);
        m_triangle[2] = V3(0.0f, 0.0f, 0.0f);

        m_transformA = b3WorldTransform_identity;
        m_transformB = T(V3(-1.0f, 0.0f, -1.0f), b3Quat_identity);
    }

    public override void Render()
    {
        DrawSolidCapsule(m_transformB, m_capsule, MakeColorAlpha(b3_colorGreen, 0.5f));
        DrawAxes(m_transformB, 0.1f);

        base.Render();
    }

    public override void Step()
    {
        if (m_useCache == false)
        {
            m_simplexCache = default;
        }

        // Put triangle into capsule coordinates
        b3Transform xf = b3InvMulWorldTransforms(m_transformB, m_transformA);
        b3Vec3* localTriangle = stackalloc b3Vec3[3];
        localTriangle[0] = b3TransformPoint(xf, m_triangle[0]);
        localTriangle[1] = b3TransformPoint(xf, m_triangle[1]);
        localTriangle[2] = b3TransformPoint(xf, m_triangle[2]);

        fixed (b3LocalManifold* manifold = &m_manifold)
        fixed (b3SimplexCache* cache = &m_simplexCache)
        {
            b3CollideTriangleAndCapsule(manifold, m_pointCapacity, in *localTriangle, in m_capsule, cache);
        }
    }

    public b3Capsule m_capsule;
}

public unsafe class HullAndHull : Manifold
{
    public HullAndHull(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 4.0f, b3Pos_zero);
        }

        // The hull pointers point into the boxes, so the boxes live in native memory where they do not move
        m_boxA = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));
        m_boxB = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));

        // m_boxA = b3MakeTransformedBoxHull( 0.5f, 0.5f, 0.5f, { { 0.0f, -0.5f, 0.0f },
        // b3Quat_identity } );

        b3Transform transform = T(V3(1.0f, 0.5f, 0.0f), b3Quat_identity);
        *m_boxA = b3MakeTransformedBoxHull(0.5f, 1.0f, 1.0f, transform);

        // m_hull = CreateConvex( 0.6f, 0.0f, 0.95f, 1.0f, context->arena );
        m_hullA = &m_boxA->_base;

        *m_boxB = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        // m_hull = CreateConvex( 0.6f, 0.0f, 0.95f, 1.0f, context->arena );
        m_hullB = &m_boxB->_base;

        /*
-		xfA	{p=[ -10.0000000, 0.00000000, -10.0000000 ] q=[ [ 0.00000000, 0.00000000, 0.00000000
], 1.00000000 ] }	b3Transform +		p	[ -10.0000000, 0.00000000, -10.0000000 ]	b3Vec3 +
q	[ [ 0.00000000, 0.00000000, 0.00000000 ], 1.00000000 ]	b3Quat -		xfB	{p=[
-10.0000000, 1.00000000, -10.0000000 ] q=[ [ 0.00000000, 0.00000000, 0.00000000 ], 1.00000000 ] }
b3Transform +		p	[ -10.0000000, 1.00000000, -10.0000000 ]	b3Vec3 +		q	[ [
0.00000000, 0.00000000, 0.00000000 ], 1.00000000 ]	b3Quat

        */
        m_transformA = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);

        /*
            p	[ 0.691772044, 0.951781273, 0.0741987228 ]	b3Vec3
            q	[ [ -0.00162522844, -0.0456664972, 0.0355294086 ], 0.998323441 ]	b3Quat
         */
        // m_transformB = { { 0.691772044, 0.951781273, 0.0741987228 },
        //				 { { -0.00162522844, -0.0456664972, 0.0355294086 }, 0.998323441 } };

        m_satCache = default;
    }

    public override void Dispose()
    {
        if (m_hullA != &m_boxA->_base)
        {
            b3DestroyHull(m_hullA);
        }

        if (m_hullB != &m_boxB->_base)
        {
            b3DestroyHull(m_hullB);
        }

        NativeMemory.Free(m_boxA);
        NativeMemory.Free(m_boxB);
        m_boxA = null;
        m_boxB = null;
        base.Dispose();
    }

    public b3HullData* CreateConvex(float radius1, float height1, float radius2, float height2)
    {
        const int sideCount = 32;
        const float deltaAlpha = 2.0f * B3_PI / sideCount;

        int vertexCount = 2 * sideCount;
        b3Vec3* vertexBase = stackalloc b3Vec3[2 * sideCount];

        float alpha = 0.0f;
        for (int sideIndex = 0; sideIndex < sideCount; ++sideIndex)
        {
            b3CosSin cs = b3ComputeCosSin(alpha);

            float x1 = radius1 * cs.cosine;
            float z1 = radius1 * cs.sine;
            float x2 = radius2 * cs.cosine;
            float z2 = radius2 * cs.sine;

            vertexBase[2 * sideIndex + 0] = V3(x1, height1, z1);
            vertexBase[2 * sideIndex + 1] = V3(x2, height2, z2);
            alpha += deltaAlpha;
        }

        return b3CreateHull(in *vertexBase, vertexCount, vertexCount);
    }

    public override void Render()
    {
        DrawHull(m_transformA, in *m_hullA, MakeColor(b3_colorGreen));
        DrawHull(m_transformB, in *m_hullB, MakeColor(b3_colorCyan));

        base.Render();
    }

    public override void Step()
    {
        if (m_useCache == true)
        {
            if (m_manualFeature == 1)
            {
                m_satCache.type = (byte)b3_manualFaceAxisA;
            }
            else if (m_manualFeature == 2)
            {
                m_satCache.type = (byte)b3_manualFaceAxisB;
            }
            else if (m_manualFeature == 3)
            {
                m_satCache.type = (byte)b3_manualEdgePairAxis;
            }
        }
        else
        {
            m_satCache = default;
        }

        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        fixed (b3SATCache* cache = &m_satCache)
        {
            b3CollideHulls(manifold, m_pointCapacity, in *m_hullA, in *m_hullB, transformBtoA, cache);
        }

        DrawTextLine("SAT type: %d", m_satCache.type);
    }

    public static Sample Create(SampleContext sampleContext)
    {
        return new HullAndHull(sampleContext);
    }

    public b3BoxHull* m_boxA;
    public b3BoxHull* m_boxB;
    public b3HullData* m_hullA;
    public b3HullData* m_hullB;
}

// Shows the candidate axes culled in the separating axis test. No axis n can separate the hulls by
// more than dot(n, centerB - centerA) - innerRadiusA - innerRadiusB, so any face whose bound is
// below the best separation found so far is skipped. An edge survives only if the plane separation
// of the other hull's inscribed sphere can beat the best face separation somewhere over the Gauss
// map arc of the edge. The support points of the best faces lie on the other hull, so they give a
// second, tighter arc test. This recomputes the culling decisions of b3ComputeSeparatingAxis from
// public hull data and must be kept in sync with it.
public unsafe class HullCulling : Manifold
{
    // C: enum FeatureState, stored in uint8_t arrays
    public const byte e_unreached = 0;
    public const byte e_culled = 1;
    public const byte e_tested = 2;

    // C: enum EdgeBound
    public const int e_noBound = 0;
    public const int e_sphereBound = 1;
    public const int e_supportBound = 2;
    public const int e_bothBounds = 3;

    // Mirrors B3_EDGE_PROBE_MIN_TESTS
    public const int probeMinTests = 10;

    static readonly string[] s_edgeBounds = { "None", "Sphere", "Support", "Sphere + Support" };

    public HullCulling(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(20.0f, 20.0f, 14.0f, V3(0.0f, 1.8f, 0.0f));
        }

        m_useCylinders = false;
        m_cylinderHeight = 2.0f;
        m_cylinderRadius = 2.0f;
        m_cylinderSides = 32;
        m_hullA = null;
        m_hullB = null;
        CreateHulls();

        m_transformA = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(0.4f, 3.6f, 0.2f),
                         b3MakeQuatFromAxisAngle(b3Normalize(V3(1.0f, 0.0f, 1.0f)), 0.3f));

        m_showSpheres = true;
        m_showCulled = true;
        m_showNormals = true;
        m_edgeBound = e_bothBounds;
        ResetCounts();
    }

    public override void Dispose()
    {
        b3DestroyHull(m_hullA);
        b3DestroyHull(m_hullB);
        m_hullA = null;
        m_hullB = null;
        base.Dispose();
    }

    public void CreateHulls()
    {
        if (m_hullA != null)
        {
            b3DestroyHull(m_hullA);
            b3DestroyHull(m_hullB);
        }

        if (m_useCylinders)
        {
            float yOffset = -0.5f * m_cylinderHeight;
            m_hullA = b3CreateCylinder(m_cylinderHeight, m_cylinderRadius, yOffset, m_cylinderSides);
            m_hullB = b3CreateCylinder(m_cylinderHeight, m_cylinderRadius, yOffset, m_cylinderSides);
        }
        else
        {
            m_hullA = b3CreateComplexHull(2.0f);
            m_hullB = b3CreateComplexHull(2.0f);
        }
    }

    public override bool DrawControls()
    {
        base.DrawControls();

        UI.Checkbox("Inscribed spheres", ref m_showSpheres);
        UI.Checkbox("Culled features", ref m_showCulled);
        UI.Checkbox("Face normals", ref m_showNormals);

        // C: SetNextItemWidth from CalcTextSize, the facade sizes the combo itself
        UI.Combo("Edge bound", ref m_edgeBound, s_edgeBounds, s_edgeBounds.Length);

        bool rebuild = UI.Checkbox("Cylinders", ref m_useCylinders);
        if (m_useCylinders)
        {
            rebuild |= UI.SliderFloat("Height", ref m_cylinderHeight, 0.1f, 8.0f, "%.2f");
            rebuild |= UI.SliderFloat("Radius", ref m_cylinderRadius, 0.1f, 4.0f, "%.2f");
            rebuild |= UI.SliderInt("Sides", ref m_cylinderSides, 3, 32);
        }

        if (rebuild)
        {
            m_cylinderHeight = b3ClampFloat(m_cylinderHeight, 0.1f, 8.0f);
            m_cylinderRadius = b3ClampFloat(m_cylinderRadius, 0.1f, 4.0f);
            m_cylinderSides = b3ClampInt(m_cylinderSides, 3, 32);
            CreateHulls();
        }

        return true;
    }

    public void ResetCounts()
    {
        Array.Clear(m_faceStateA);
        Array.Clear(m_faceStateB);
        Array.Clear(m_edgeStateA);
        Array.Clear(m_edgeStateB);
        m_seedA = 0;
        m_seedB = 0;
        m_probeVertexA = 0;
        m_probeVertexB = 0;
        m_keptEdgeCountA = 0;
        m_keptEdgeCountB = 0;
        m_sphereKeptEdgeCountA = 0;
        m_sphereKeptEdgeCountB = 0;
        m_separationA = -FLT_MAX;
        m_separationB = -FLT_MAX;
        m_gap = 0.0f;
        m_probeApplied = false;
        m_separatedFeature = b3_invalidAxis;
    }

    // Face of A against the vertices of B, in frame A. The deepest vertex of B is the support
    // point.
    public static float FaceSeparationA(b3HullData* hullA, b3HullData* hullB, b3Transform transformBtoA, int faceIndex,
                                        int* vertexIndex = null)
    {
        b3Plane plane = b3GetHullPlanes(hullA)[faceIndex];
        b3Vec3* points = b3GetHullPoints(hullB);
        float separation = FLT_MAX;
        int bestIndex = 0;
        for (int i = 0; i < hullB->vertexCount; ++i)
        {
            b3Vec3 point = b3TransformPoint(transformBtoA, points[i]);
            float s = b3Dot(plane.normal, point) - plane.offset;
            if (s < separation)
            {
                separation = s;
                bestIndex = i;
            }
        }

        if (vertexIndex != null)
        {
            *vertexIndex = bestIndex;
        }

        return separation;
    }

    // Face of B against the vertices of A, in frame B. The deepest vertex of A is the support
    // point.
    public static float FaceSeparationB(b3HullData* hullA, b3HullData* hullB, b3Transform transformBtoA, int faceIndex,
                                        int* vertexIndex = null)
    {
        b3Plane plane = b3GetHullPlanes(hullB)[faceIndex];
        b3Vec3* points = b3GetHullPoints(hullA);
        float separation = FLT_MAX;
        int bestIndex = 0;
        for (int i = 0; i < hullA->vertexCount; ++i)
        {
            b3Vec3 point = b3InvTransformPoint(transformBtoA, points[i]);
            float s = b3Dot(plane.normal, point) - plane.offset;
            if (s < separation)
            {
                separation = s;
                bestIndex = i;
            }
        }

        if (vertexIndex != null)
        {
            *vertexIndex = bestIndex;
        }

        return separation;
    }

    // Mirrors b3TestEdgeCandidateSorted
    public static bool ArcCanReachSorted(float a, float b, float c, float bound)
    {
        const float parallelTolerance = 1.0e-4f;
        float hi = b3MaxFloat(a, b);
        float lo = b3MinFloat(a, b);
        float u = lo - c * hi;
        float s = 1.0f - c * c;
        bool exterior = hi >= bound;
        bool interior = u >= 0.0f && (u * u >= (bound - hi) * (bound + hi) * s || s < parallelTolerance);
        return exterior || interior;
    }

    // Arc test of every surviving edge against the plane separations of a point on the other hull.
    // Mirrors the gather loops and b3FilterEdgeCandidates, edges that fail are culled.
    public static int CullEdges(b3HullData* hull, b3Vec3 point, float bound, byte[] states)
    {
        b3HullHalfEdge* edges = b3GetHullEdges(hull);
        b3Plane* planes = b3GetHullPlanes(hull);
        float* cosines = b3GetHullEdgeCosines(hull);
        int keptCount = 0;
        for (int i = 0; i < hull->edgeCount; i += 2)
        {
            if (states[i / 2] == e_culled)
            {
                continue;
            }

            b3Plane plane1 = planes[edges[i].face];
            b3Plane plane2 = planes[edges[i + 1].face];
            float d1 = b3Dot(plane1.normal, point) - plane1.offset;
            float d2 = b3Dot(plane2.normal, point) - plane2.offset;
            bool kept = ArcCanReachSorted(d1, d2, cosines[i >> 1], bound);
            states[i / 2] = kept ? e_tested : e_culled;
            keptCount += kept ? 1 : 0;
        }
        return keptCount;
    }

    // Mirrors the culling in b3ComputeSeparatingAxis with early return enabled
    public void ComputeCulling(b3Transform transformBtoA)
    {
        ResetCounts();

        b3HullData* hullA = m_hullA;
        b3HullData* hullB = m_hullB;
        b3Plane* planesA = b3GetHullPlanes(hullA);
        b3Plane* planesB = b3GetHullPlanes(hullB);
        float speculativeDistance = B3_SPECULATIVE_DISTANCE;

        b3Vec3 deltaCenter = b3Sub(b3TransformPoint(transformBtoA, hullB->center), hullA->center);
        float centerDistance = b3Length(deltaCenter);
        float radius = hullA->innerRadius + hullB->innerRadius;
        float radiusBound = radius - (B3_LINEAR_SLOP + 0.001f * (centerDistance + radius));
        m_gap = centerDistance - radius;

        float* dotA = stackalloc float[B3_MAX_HULL_FACES];
        for (int i = 0; i < hullA->faceCount; ++i)
        {
            dotA[i] = b3Dot(planesA[i].normal, deltaCenter);
            m_seedA = dotA[i] > dotA[m_seedA] ? i : m_seedA;
        }

        // The seed support vertex stands in for the probe if no face improves on it
        int probeVertex;
        float seedSeparationA = FaceSeparationA(hullA, hullB, transformBtoA, m_seedA, &probeVertex);
        m_probeVertexB = probeVertex;
        float floorA = b3MinFloat(seedSeparationA, speculativeDistance);
        for (int i = 0; i < hullA->faceCount; ++i)
        {
            if (dotA[i] - radiusBound < b3MaxFloat(floorA, m_separationA))
            {
                m_faceStateA[i] = e_culled;
                continue;
            }

            m_faceStateA[i] = e_tested;
            int vertexIndex;
            float separation = FaceSeparationA(hullA, hullB, transformBtoA, i, &vertexIndex);
            if (separation > m_separationA)
            {
                m_separationA = separation;
                m_probeVertexB = vertexIndex;
                if (separation > speculativeDistance)
                {
                    m_separatedFeature = b3_faceAxisA;
                    return;
                }
            }
        }

        b3Vec3 deltaCenterB = b3Neg(b3InvRotateVector(transformBtoA.q, deltaCenter));
        float* dotB = stackalloc float[B3_MAX_HULL_FACES];
        for (int i = 0; i < hullB->faceCount; ++i)
        {
            dotB[i] = b3Dot(planesB[i].normal, deltaCenterB);
            m_seedB = dotB[i] > dotB[m_seedB] ? i : m_seedB;
        }

        float seedSeparationB = FaceSeparationB(hullA, hullB, transformBtoA, m_seedB, &probeVertex);
        m_probeVertexA = probeVertex;
        float floorB = b3MaxFloat(seedSeparationB, m_separationA);
        floorB = b3MinFloat(floorB, speculativeDistance);
        for (int i = 0; i < hullB->faceCount; ++i)
        {
            if (dotB[i] - radiusBound < b3MaxFloat(floorB, m_separationB))
            {
                m_faceStateB[i] = e_culled;
                continue;
            }

            m_faceStateB[i] = e_tested;
            int vertexIndex;
            float separation = FaceSeparationB(hullA, hullB, transformBtoA, i, &vertexIndex);
            if (separation > m_separationB)
            {
                m_separationB = separation;
                m_probeVertexA = vertexIndex;
                if (separation > speculativeDistance)
                {
                    m_separatedFeature = b3_faceAxisB;
                    return;
                }
            }
        }

        bool useSphere = m_edgeBound == e_sphereBound || m_edgeBound == e_bothBounds;
        bool useSupport = m_edgeBound == e_supportBound || m_edgeBound == e_bothBounds;
        float maxFaceSeparation = b3MaxFloat(m_separationA, m_separationB);

        if (useSphere)
        {
            // Inscribed sphere bound, the arc inputs are plane separations of the other hull's
            // center
            float boundSlack = radius - radiusBound;
            float thresholdA = maxFaceSeparation + hullB->innerRadius - boundSlack;
            float thresholdB = maxFaceSeparation + hullA->innerRadius - boundSlack;
            b3Vec3 centerBinA = b3TransformPoint(transformBtoA, hullB->center);
            b3Vec3 centerAinB = b3InvTransformPoint(transformBtoA, hullA->center);
            m_keptEdgeCountA = CullEdges(hullA, centerBinA, thresholdA, m_edgeStateA);
            m_keptEdgeCountB = CullEdges(hullB, centerAinB, thresholdB, m_edgeStateB);
        }
        else
        {
            m_keptEdgeCountA = hullA->edgeCount / 2;
            m_keptEdgeCountB = hullB->edgeCount / 2;
            Array.Fill(m_edgeStateA, e_tested, 0, m_keptEdgeCountA);
            Array.Fill(m_edgeStateB, e_tested, 0, m_keptEdgeCountB);
        }

        m_sphereKeptEdgeCountA = m_keptEdgeCountA;
        m_sphereKeptEdgeCountB = m_keptEdgeCountB;

        // The probe is gated on the edge pair work in SIMD groups of A edges
        int testCount = m_keptEdgeCountB * ((m_keptEdgeCountA + 3) >> 2);
        m_probeApplied = useSupport && testCount >= probeMinTests;
        if (m_probeApplied)
        {
            float probeBound =
                maxFaceSeparation - (0.1f * B3_LINEAR_SLOP + 0.001f * b3AbsFloat(centerDistance + radius));
            b3Vec3 probeB = b3TransformPoint(transformBtoA, b3GetHullPoints(hullB)[m_probeVertexB]);
            b3Vec3 probeA = b3InvTransformPoint(transformBtoA, b3GetHullPoints(hullA)[m_probeVertexA]);
            m_keptEdgeCountA = CullEdges(hullA, probeB, probeBound, m_edgeStateA);
            m_keptEdgeCountB = CullEdges(hullB, probeA, probeBound, m_edgeStateB);
        }
    }

    public override void Step()
    {
        // Clear the cache so every step runs the full separating axis test
        m_satCache = default;
        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        fixed (b3LocalManifold* manifold = &m_manifold)
        fixed (b3SATCache* cache = &m_satCache)
        {
            b3CollideHulls(manifold, m_pointCapacity, in *m_hullA, in *m_hullB, transformBtoA, cache);
        }
        ComputeCulling(transformBtoA);
    }

    public static int CountState(byte[] states, int count, byte state)
    {
        int n = 0;
        for (int i = 0; i < count; ++i)
        {
            n += states[i] == state ? 1 : 0;
        }
        return n;
    }

    public void DrawEdges(b3WorldTransform transform, b3HullData* hull, byte[] states, Vec4 keptColor)
    {
        b3HullHalfEdge* edges = b3GetHullEdges(hull);
        b3Vec3* points = b3GetHullPoints(hull);
        for (int i = 0; i < hull->edgeCount; i += 2)
        {
            b3Pos p1 = b3TransformWorldPoint(transform, points[edges[i].origin]);
            b3Pos p2 = b3TransformWorldPoint(transform, points[edges[i + 1].origin]);
            byte state = states[i / 2];
            if (state == e_tested)
            {
                DrawLineEx(p1, p2, keptColor, 4.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM);
            }
            else if (state == e_culled && m_showCulled)
            {
                DrawLine(p1, p2, MakeColor(b3_colorSlateGray));
            }
            else if (state == e_unreached)
            {
                DrawLineEx(p1, p2, MakeColor(b3_colorDimGray), 1.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DASHED);
            }
        }
    }

    public void DrawFaceNormals(b3WorldTransform transform, b3HullData* hull, byte[] states, int seed, Vec4 testedColor)
    {
        b3HullFace* faces = b3GetHullFaces(hull);
        b3HullHalfEdge* edges = b3GetHullEdges(hull);
        b3Plane* planes = b3GetHullPlanes(hull);
        b3Vec3* points = b3GetHullPoints(hull);
        float length = 0.4f * b3GetLengthUnitsPerMeter();

        for (int i = 0; i < hull->faceCount; ++i)
        {
            byte state = states[i];
            if (state == e_unreached || (state == e_culled && m_showCulled == false))
            {
                continue;
            }

            b3Vec3 centroid = b3Vec3_zero;
            int count = 0;
            int edgeIndex = faces[i].edge;
            do
            {
                centroid = b3Add(centroid, points[edges[edgeIndex].origin]);
                count += 1;
                edgeIndex = edges[edgeIndex].next;
            }
            while (edgeIndex != faces[i].edge);
            centroid = b3MulSV(1.0f / (float)count, centroid);

            b3Pos p1 = b3TransformWorldPoint(transform, centroid);
            b3Pos p2 = b3TransformWorldPoint(transform, b3MulAdd(centroid, length, planes[i].normal));

            if (i == seed)
            {
                DrawArrowEx(p1, p2, MakeColor(b3_colorGold), 3.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM, 0.25f);
            }
            else if (state == e_tested)
            {
                DrawArrowEx(p1, p2, testedColor, 2.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM, 0.25f);
            }
            else
            {
                DrawLine(p1, p2, MakeColor(b3_colorSlateGray));
            }
        }
    }

    public override void Render()
    {
        b3HullData* hullA = m_hullA;
        b3HullData* hullB = m_hullB;

        DrawEdges(m_transformA, hullA, m_edgeStateA, MakeColor(b3_colorOrange));
        DrawEdges(m_transformB, hullB, m_edgeStateB, MakeColor(b3_colorDeepSkyBlue));

        if (m_showNormals)
        {
            DrawFaceNormals(m_transformA, hullA, m_faceStateA, m_seedA, MakeColor(b3_colorOrange));
            DrawFaceNormals(m_transformB, hullB, m_faceStateB, m_seedB, MakeColor(b3_colorDeepSkyBlue));
        }

        b3Pos centerA = b3TransformWorldPoint(m_transformA, hullA->center);
        b3Pos centerB = b3TransformWorldPoint(m_transformB, hullB->center);
        DrawLine(centerA, centerB, MakeColor(b3_colorWhite));

        if (m_showSpheres)
        {
            b3Sphere sphereA = new b3Sphere { center = hullA->center, radius = hullA->innerRadius };
            b3Sphere sphereB = new b3Sphere { center = hullB->center, radius = hullB->innerRadius };
            DrawWireSphere(m_transformA, in sphereA, 32, MakeColor(b3_colorOrange));
            DrawWireSphere(m_transformB, in sphereB, 32, MakeColor(b3_colorDeepSkyBlue));
        }

        if (m_probeApplied)
        {
            b3Pos probeA = b3TransformWorldPoint(m_transformA, b3GetHullPoints(hullA)[m_probeVertexA]);
            b3Pos probeB = b3TransformWorldPoint(m_transformB, b3GetHullPoints(hullB)[m_probeVertexB]);
            DrawPoint(probeA, 12.0f, MakeColor(b3_colorMagenta));
            DrawPoint(probeB, 12.0f, MakeColor(b3_colorMagenta));
        }

        int faceCountA = hullA->faceCount;
        int faceCountB = hullB->faceCount;
        int edgeCountA = hullA->edgeCount / 2;
        int edgeCountB = hullB->edgeCount / 2;
        int testedA = CountState(m_faceStateA, faceCountA, e_tested);
        int testedB = CountState(m_faceStateB, faceCountB, e_tested);
        int culledA = CountState(m_faceStateA, faceCountA, e_culled);
        int culledB = CountState(m_faceStateB, faceCountB, e_culled);
        bool edgesReached = m_separatedFeature == b3_invalidAxis;
        int seedCount = m_separatedFeature == b3_faceAxisA ? 1 : 2;

        DrawTextLine("vertices %d, faces %d, edges %d", hullA->vertexCount, faceCountA, edgeCountA);
        DrawTextLine("|d| - rA - rB = %.3f", m_gap);
        DrawTextLine("faces A: tested %d, culled %d of %d, best separation %.4f", testedA, culledA, faceCountA, m_separationA);

        if (m_separatedFeature == b3_faceAxisA)
        {
            DrawTextLine("separated by face A, B faces and edges not reached");
        }
        else
        {
            DrawTextLine("faces B: tested %d, culled %d of %d, best separation %.4f", testedB, culledB, faceCountB,
                         m_separationB);
        }

        if (m_separatedFeature == b3_faceAxisB)
        {
            DrawTextLine("separated by face B, edges not reached");
        }

        DrawTextLine("support queries: %d of %d (including %d seed)", testedA + testedB + seedCount,
                     faceCountA + faceCountB, seedCount);

        if (edgesReached)
        {
            int pairCount = m_keptEdgeCountA * m_keptEdgeCountB;
            int totalPairCount = edgeCountA * edgeCountB;
            DrawTextLine("edges kept: A %d of %d, B %d of %d", m_keptEdgeCountA, edgeCountA, m_keptEdgeCountB, edgeCountB);
            DrawTextLine("edge pairs: %d of %d (%.1f%%)", pairCount, totalPairCount, 100.0f * pairCount / totalPairCount);

            if (m_probeApplied && m_edgeBound == e_bothBounds)
            {
                int spherePairCount = m_sphereKeptEdgeCountA * m_sphereKeptEdgeCountB;
                DrawTextLine("sphere bound: A %d, B %d, edge pairs %d (%.1f%%)", m_sphereKeptEdgeCountA,
                             m_sphereKeptEdgeCountB, spherePairCount, 100.0f * spherePairCount / totalPairCount);
            }

            if (m_probeApplied)
            {
                DrawTextLine("magenta points are the support probes");
            }
            else if (m_edgeBound == e_supportBound || m_edgeBound == e_bothBounds)
            {
                DrawTextLine("probe skipped, fewer than %d edge tests", probeMinTests);
            }
        }

        DrawTextLine("SAT type: %d", m_satCache.type);

        base.Render();
    }

    public static Sample Create(SampleContext context)
    {
        return new HullCulling(context);
    }

    public b3HullData* m_hullA;
    public b3HullData* m_hullB;
    public byte[] m_faceStateA = new byte[B3_MAX_HULL_FACES];
    public byte[] m_faceStateB = new byte[B3_MAX_HULL_FACES];
    public byte[] m_edgeStateA = new byte[B3_MAX_HULL_EDGES];
    public byte[] m_edgeStateB = new byte[B3_MAX_HULL_EDGES];
    public int m_seedA;
    public int m_seedB;

    // Support vertex on each hull for the best face of the other, it probes the edges of the other
    // hull
    public int m_probeVertexA;
    public int m_probeVertexB;

    public int m_keptEdgeCountA;
    public int m_keptEdgeCountB;
    public int m_sphereKeptEdgeCountA;
    public int m_sphereKeptEdgeCountB;
    public float m_separationA;
    public float m_separationB;
    public float m_gap;
    public b3SeparatingFeature m_separatedFeature;
    public float m_cylinderHeight;
    public float m_cylinderRadius;
    public int m_cylinderSides;
    public bool m_useCylinders;
    public bool m_showSpheres;
    public bool m_showCulled;
    public bool m_showNormals;
    public int m_edgeBound;
    public bool m_probeApplied;
}

// Shows that an edge pair can win the separating axis test even when the direction between the hull
// centers peaks outside the Gauss map arc (wedge) of one of its edges. The inscribed sphere bound
// of such an edge peaks at a face normal at the end of its arc, yet the edge axis beats the real
// separation of those faces. So outside wedge edges can only be culled by their sphere bound, not
// by the face results. Everything here is brute force over all faces and all edge pairs,
// independent of the pruning in the SAT.
public unsafe class EdgeAxisWedge : Manifold
{
    public struct EdgeAxis
    {
        public b3Vec3 normal;
        public float separation;
        public int edgeA;
        public int edgeB;
    }

    // Gauss map arc of one edge in frame A, with the peak of dot(n, d) on its great circle
    public struct Arc
    {
        public b3Vec3 u;
        public b3Vec3 v;
        public b3Vec3 peak;
        public float a;
        public float b;
        public float c;
        public float separationU;
        public float separationV;

        // Angle from the peak to the nearest end of the arc, negative when the peak is on the arc
        public float outsideDegrees;
        public bool inside;
    }

    public EdgeAxisWedge(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 22.0f, V3(-4.5f, 1.0f, 0.0f));
        }

        m_transformA = T(V3(0.0f, 0.0f, 0.0f), b3Quat_identity);
        m_transformB = T(V3(0.0f, 3.6f, 0.0f), b3Quat_identity);

        // m_hullA can point into the box, so the box lives in native memory where it does not move
        m_box = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));

        m_gaussCenter = V3(-10.0f, 1.0f, 0.0f);
        m_gaussRadius = 2.0f;
        m_searchCount = 0;
        m_searchFound = false;
        m_hullType = e_slab;
        m_createdHull = null;

        // Start with an example
        SetHull(m_hullType);
    }

    public override void Dispose()
    {
        if (m_createdHull != null)
        {
            b3DestroyHull(m_createdHull);
            m_createdHull = null;
        }

        NativeMemory.Free(m_box);
        m_box = null;
        base.Dispose();
    }

    // C: enum HullType
    public const int e_slab = 0;
    public const int e_tetrahedron = 1;
    public const int e_complex = 2;

    static readonly string[] s_hullNames = { "Slab", "Tetrahedron", "Complex Hull" };

    // Both hulls are the same shape
    public void SetHull(int type)
    {
        if (m_createdHull != null)
        {
            b3DestroyHull(m_createdHull);
            m_createdHull = null;
        }

        if (type == e_slab)
        {
            *m_box = b3MakeBoxHull(2.0f, 0.25f, 1.0f);
            m_hullA = &m_box->_base;
        }
        else if (type == e_tetrahedron)
        {
            b3Vec3* points = stackalloc b3Vec3[4];
            points[0] = V3(1.0f, 1.0f, 1.0f);
            points[1] = V3(1.0f, -1.0f, -1.0f);
            points[2] = V3(-1.0f, 1.0f, -1.0f);
            points[3] = V3(-1.0f, -1.0f, 1.0f);
            m_createdHull = b3CreateHull(in *points, 4, 4);
            m_hullA = m_createdHull;
        }
        else
        {
            m_createdHull = b3CreateComplexHull(2.0f);
            m_hullA = m_createdHull;
        }

        m_hullB = m_hullA;
        m_hullType = type;
        m_seed = 12345;
        Search();
    }

    public float RandomFloat()
    {
        m_seed = unchecked(m_seed * 1664525u + 1013904223u);
        return (float)(m_seed >> 8) / 16777216.0f;
    }

    public b3Vec3 RandomDirection()
    {
        b3Vec3 v;
        float lengthSquared;
        do
        {
            // C evaluates the initializer elements in order
            float x = 2.0f * RandomFloat() - 1.0f;
            float y = 2.0f * RandomFloat() - 1.0f;
            float z = 2.0f * RandomFloat() - 1.0f;
            v = V3(x, y, z);
            lengthSquared = b3Dot(v, v);
        }
        while (lengthSquared > 1.0f || lengthSquared < 0.01f);

        return b3Normalize(v);
    }

    // Mirrors the Gauss map test and edge axis of the scalar path in b3ComputeSeparatingAxis,
    // without pruning
    public static EdgeAxis FindBestEdgeAxis(b3HullData* hullA, b3HullData* hullB, b3Transform transformBtoA)
    {
        b3HullHalfEdge* edgesA = b3GetHullEdges(hullA);
        b3Plane* planesA = b3GetHullPlanes(hullA);
        b3Vec3* pointsA = b3GetHullPoints(hullA);
        b3HullHalfEdge* edgesB = b3GetHullEdges(hullB);
        b3Plane* planesB = b3GetHullPlanes(hullB);
        b3Vec3* pointsB = b3GetHullPoints(hullB);

        const float eps = -0.0001f;
        float squaredTolerance = B3_PARALLEL_EDGE_TOL * B3_PARALLEL_EDGE_TOL;

        EdgeAxis best = new EdgeAxis { normal = b3Vec3_zero, separation = -FLT_MAX, edgeA = B3_NULL_INDEX, edgeB = B3_NULL_INDEX };

        for (int j = 0; j < hullB->edgeCount; j += 2)
        {
            // B face normals and vertices in frame A, negated
            b3Vec3 C = b3Neg(b3RotateVector(transformBtoA.q, planesB[edgesB[j].face].normal));
            b3Vec3 D = b3Neg(b3RotateVector(transformBtoA.q, planesB[edgesB[j + 1].face].normal));
            b3Vec3 bv0 = b3Neg(b3TransformPoint(transformBtoA, pointsB[edgesB[j].origin]));
            b3Vec3 bv1 = b3Neg(b3TransformPoint(transformBtoA, pointsB[edgesB[j + 1].origin]));
            b3Vec3 DC = b3Sub(bv1, bv0);

            for (int i = 0; i < hullA->edgeCount; i += 2)
            {
                b3Vec3 n0 = planesA[edgesA[i].face].normal;
                b3Vec3 n1 = planesA[edgesA[i + 1].face].normal;
                b3Vec3 av0 = pointsA[edgesA[i].origin];
                b3Vec3 edge = b3Sub(pointsA[edgesA[i + 1].origin], av0);

                float CBA = b3Dot(C, edge);
                float DBA = b3Dot(D, edge);
                float ADC = b3Dot(n0, DC);
                float BDC = b3Dot(n1, DC);
                if (CBA * DBA >= eps || ADC * BDC >= eps || CBA * BDC >= eps)
                {
                    continue;
                }

                if (b3MaxFloat(CBA * CBA, DBA * DBA) <= squaredTolerance * b3Dot(edge, edge))
                {
                    continue;
                }

                float t = -CBA / (DBA - CBA);
                b3Vec3 normal = b3Normalize(b3MulAdd(C, t, b3Sub(D, C)));
                float separation = -b3Dot(normal, b3Add(av0, bv0));
                if (separation > best.separation)
                {
                    best = new EdgeAxis { normal = normal, separation = separation, edgeA = i, edgeB = j };
                }
            }
        }

        return best;
    }

    // The peak of dot(n, d) over the great circle through u and v, and whether it lies on the arc
    public static Arc MakeArc(b3Vec3 u, b3Vec3 v, b3Vec3 d, float separationU, float separationV)
    {
        Arc arc = default;
        arc.u = u;
        arc.v = v;
        arc.a = b3Dot(u, d);
        arc.b = b3Dot(v, d);
        arc.c = b3Dot(u, v);
        arc.inside = arc.a >= arc.c * arc.b && arc.b >= arc.c * arc.a;
        arc.separationU = separationU;
        arc.separationV = separationV;

        b3Vec3 axis = b3Normalize(b3Cross(u, v));
        b3Vec3 inPlane = b3MulSub(d, b3Dot(d, axis), axis);
        arc.peak = b3LengthSquared(inPlane) > 1.0e-12f ? b3Normalize(inPlane) : u;

        float arcAngle = MathF.Acos(b3ClampFloat(arc.c, -1.0f, 1.0f));
        float angleU = MathF.Acos(b3ClampFloat(b3Dot(u, arc.peak), -1.0f, 1.0f));
        float angleV = MathF.Acos(b3ClampFloat(b3Dot(v, arc.peak), -1.0f, 1.0f));
        float nearest = b3MinFloat(angleU, angleV) * 180.0f / B3_PI;
        arc.outsideDegrees = (angleU <= arcAngle && angleV <= arcAngle) ? -nearest : nearest;
        return arc;
    }

    // C: optional pointer outputs, the search ignores them
    public float MaxSeparation(b3Transform transformBtoA, out float faceSeparationA, out float faceSeparationB, out EdgeAxis edgeAxis)
    {
        float separationA = -FLT_MAX;
        for (int i = 0; i < m_hullA->faceCount; ++i)
        {
            separationA = b3MaxFloat(separationA, HullCulling.FaceSeparationA(m_hullA, m_hullB, transformBtoA, i));
        }

        float separationB = -FLT_MAX;
        for (int i = 0; i < m_hullB->faceCount; ++i)
        {
            separationB = b3MaxFloat(separationB, HullCulling.FaceSeparationB(m_hullA, m_hullB, transformBtoA, i));
        }

        EdgeAxis edge = FindBestEdgeAxis(m_hullA, m_hullB, transformBtoA);

        faceSeparationA = separationA;
        faceSeparationB = separationB;
        edgeAxis = edge;

        return b3MaxFloat(edge.separation, b3MaxFloat(separationA, separationB));
    }

    // Random poses placed just into contact until an edge axis wins with an edge outside its wedge
    public void Search()
    {
        m_searchFound = false;
        m_searchCount = 0;

        for (int trial = 0; trial < 500 && m_searchFound == false; ++trial)
        {
            m_searchCount += 1;

            b3Vec3 direction = RandomDirection();
            b3Vec3 axis = RandomDirection();
            float angle = 2.0f * B3_PI * RandomFloat();
            b3Quat rotation = b3MakeQuatFromAxisAngle(axis, angle);

            // Bisect on the center distance to reach a slight overlap
            float target = -0.02f * b3GetLengthUnitsPerMeter();
            float lower = 0.0f;
            float upper = 1.1f * (b3Length(b3AABB_Extents(m_hullA->aabb)) + b3Length(b3AABB_Extents(m_hullB->aabb)));
            for (int iteration = 0; iteration < 24; ++iteration)
            {
                float mid = 0.5f * (lower + upper);
                b3Transform transform = T(b3MulSV(mid, direction), rotation);
                if (MaxSeparation(transform, out _, out _, out _) < target)
                {
                    lower = mid;
                }
                else
                {
                    upper = mid;
                }
            }

            m_transformB = T(m_transformA.p + b3MulSV(upper, direction), rotation);
            Compute();

            // Only accept clear examples, well outside the wedge with a clear edge win
            float margin = m_edge.separation - b3MaxFloat(m_faceSeparationA, m_faceSeparationB);
            float outside = b3MaxFloat(m_arcA.outsideDegrees, m_arcB.outsideDegrees);
            m_searchFound = m_edgeWins && outside >= 10.0f && margin >= 0.02f * b3GetLengthUnitsPerMeter();
        }
    }

    public void Compute()
    {
        b3Transform transformBtoA = b3InvMulWorldTransforms(m_transformA, m_transformB);
        MaxSeparation(transformBtoA, out m_faceSeparationA, out m_faceSeparationB, out m_edge);
        m_edgeWins = m_edge.edgeA != B3_NULL_INDEX && m_edge.separation > b3MaxFloat(m_faceSeparationA, m_faceSeparationB);

        m_centerOffset = b3Sub(b3TransformPoint(transformBtoA, m_hullB->center), m_hullA->center);
        m_radius = m_hullA->innerRadius + m_hullB->innerRadius;

        if (m_edge.edgeA == B3_NULL_INDEX)
        {
            return;
        }

        b3HullHalfEdge* edgesA = b3GetHullEdges(m_hullA);
        b3Plane* planesA = b3GetHullPlanes(m_hullA);
        int faceA1 = edgesA[m_edge.edgeA].face;
        int faceA2 = edgesA[m_edge.edgeA + 1].face;
        m_arcA = MakeArc(planesA[faceA1].normal, planesA[faceA2].normal, m_centerOffset,
                         HullCulling.FaceSeparationA(m_hullA, m_hullB, transformBtoA, faceA1),
                         HullCulling.FaceSeparationA(m_hullA, m_hullB, transformBtoA, faceA2));

        b3HullHalfEdge* edgesB = b3GetHullEdges(m_hullB);
        b3Plane* planesB = b3GetHullPlanes(m_hullB);
        int faceB1 = edgesB[m_edge.edgeB].face;
        int faceB2 = edgesB[m_edge.edgeB + 1].face;
        b3Vec3 C = b3Neg(b3RotateVector(transformBtoA.q, planesB[faceB1].normal));
        b3Vec3 D = b3Neg(b3RotateVector(transformBtoA.q, planesB[faceB2].normal));
        m_arcB = MakeArc(C, D, m_centerOffset,
                         HullCulling.FaceSeparationB(m_hullA, m_hullB, transformBtoA, faceB1),
                         HullCulling.FaceSeparationB(m_hullA, m_hullB, transformBtoA, faceB2));
    }

    public override bool DrawControls()
    {
        int hullType = m_hullType;
        if (UI.Combo("Hull", ref hullType, s_hullNames, s_hullNames.Length))
        {
            SetHull(hullType);
        }

        if (UI.Button("Find Example"))
        {
            Search();
        }

        TransformGizmo.DrawControls(ref m_showGizmo, ref m_gizmoLocal);

        return true;
    }

    public override void Step()
    {
        Compute();
    }

    public b3Pos GaussPoint(b3Vec3 directionInA)
    {
        return m_gaussCenter + b3MulSV(m_gaussRadius, b3RotateVector(m_transformA.q, directionInA));
    }

    public void DrawGreatArc(b3Vec3 u, b3Vec3 v, Vec4 color, float thickness, OverlayOcclusionMode mode)
    {
        const int segmentCount = 32;
        b3Pos previous = GaussPoint(u);
        for (int i = 1; i <= segmentCount; ++i)
        {
            float s = (float)i / segmentCount;
            b3Pos point = GaussPoint(b3Normalize(b3Add(b3MulSV(1.0f - s, u), b3MulSV(s, v))));
            DrawLineEx(previous, point, color, thickness, OVERLAY_THICKNESS_PIXELS, mode);
            previous = point;
        }
    }

    // The full great circle through the arc, dashed
    public void DrawGreatCircle(b3Vec3 u, b3Vec3 v, Vec4 color)
    {
        b3Vec3 axis = b3Normalize(b3Cross(u, v));
        b3Vec3 w = b3Cross(axis, u);
        const int segmentCount = 96;
        b3CosSin cs = b3ComputeCosSin(2.0f * B3_PI / segmentCount);
        float x1 = 1.0f, y1 = 0.0f;
        b3Pos previous = GaussPoint(u);
        for (int i = 0; i < segmentCount; ++i)
        {
            float x2 = cs.cosine * x1 - cs.sine * y1;
            float y2 = cs.sine * x1 + cs.cosine * y1;
            b3Pos point = GaussPoint(b3Add(b3MulSV(x2, u), b3MulSV(y2, w)));
            DrawLineEx(previous, point, color, 1.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DASHED);
            x1 = x2;
            y1 = y2;
            previous = point;
        }
    }

    public void DrawEdge(b3WorldTransform transform, b3HullData* hull, int edgeIndex, Vec4 color)
    {
        b3HullHalfEdge* edges = b3GetHullEdges(hull);
        b3Vec3* points = b3GetHullPoints(hull);
        b3Pos p1 = b3TransformWorldPoint(transform, points[edges[edgeIndex].origin]);
        b3Pos p2 = b3TransformWorldPoint(transform, points[edges[edgeIndex + 1].origin]);
        DrawLineEx(p1, p2, color, 5.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM);
    }

    public void DrawArcText(string name, in Arc arc, float edgeBound)
    {
        if (arc.inside)
        {
            DrawTextLine("%s edge: d peak inside wedge", name);
        }
        else
        {
            DrawTextLine("%s edge: d peak OUTSIDE wedge by %.1f degrees", name, arc.outsideDegrees);
        }
        DrawTextLine("   sphere bound  u %.3f  v %.3f  n %.3f", arc.a - m_radius, arc.b - m_radius, edgeBound);
        DrawTextLine("   separation    u %.4f  v %.4f  n %.4f", arc.separationU, arc.separationV, m_edge.separation);
    }

    public override void Render()
    {
        DrawHull(m_transformA, in *m_hullA, MakeColor(b3_colorSlateGray));
        DrawHull(m_transformB, in *m_hullB, MakeColor(b3_colorSlateGray));

        b3Pos centerA = b3TransformWorldPoint(m_transformA, m_hullA->center);
        b3Pos centerB = b3TransformWorldPoint(m_transformB, m_hullB->center);
        DrawLine(centerA, centerB, MakeColor(b3_colorWhite));

        DrawTextLine("search: %s after %d poses", m_searchFound ? "found" : "not found", m_searchCount);
        DrawTextLine("best separation: face A %.4f, face B %.4f, edge %.4f -> %s", m_faceSeparationA, m_faceSeparationB,
                     m_edge.separation, m_edgeWins ? "EDGE WINS" : "face wins");

        if (m_edge.edgeA == B3_NULL_INDEX)
        {
            base.Render();
            return;
        }

        Vec4 colorA = MakeColor(b3_colorOrange);
        Vec4 colorB = MakeColor(b3_colorDeepSkyBlue);
        Vec4 colorN = MakeColor(b3_colorGold);
        Vec4 colorPeak = MakeColor(b3_colorMagenta);

        DrawEdge(m_transformA, m_hullA, m_edge.edgeA, colorA);
        DrawEdge(m_transformB, m_hullB, m_edge.edgeB, colorB);

        // Winning axis from the midpoint of edge A
        {
            b3HullHalfEdge* edges = b3GetHullEdges(m_hullA);
            b3Vec3* points = b3GetHullPoints(m_hullA);
            b3Vec3 mid = b3Lerp(points[edges[m_edge.edgeA].origin], points[edges[m_edge.edgeA + 1].origin], 0.5f);
            b3Pos p = b3TransformWorldPoint(m_transformA, mid);
            b3Vec3 n = b3RotateVector(m_transformA.q, m_edge.normal);
            DrawArrowEx(p, p + b3MulSV(1.0f, n), colorN, 3.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM, 0.2f);
        }

        // Gauss map: both arcs cross at the edge axis n. The magenta dots are the peaks of dot(n,
        // d) on each great circle. The peak of an arc is only reachable when it lies on the arc.
        b3Sphere unitSphere = new b3Sphere { center = b3Vec3_zero, radius = m_gaussRadius };
        DrawWireSphere(T(m_gaussCenter, b3Quat_identity), in unitSphere, 24, MakeColor(b3_colorDimGray));

        DrawGreatCircle(m_arcA.u, m_arcA.v, colorA);
        DrawGreatCircle(m_arcB.u, m_arcB.v, colorB);
        DrawGreatArc(m_arcA.u, m_arcA.v, colorA, 5.0f, OVERLAY_OCCLUSION_DIM);
        DrawGreatArc(m_arcB.u, m_arcB.v, colorB, 5.0f, OVERLAY_OCCLUSION_DIM);

        DrawPoint(GaussPoint(m_arcA.u), 8.0f, colorA);
        DrawPoint(GaussPoint(m_arcA.v), 8.0f, colorA);
        DrawPoint(GaussPoint(m_arcB.u), 8.0f, colorB);
        DrawPoint(GaussPoint(m_arcB.v), 8.0f, colorB);
        DrawString3D(GaussPoint(m_arcA.u), colorA, " uA");
        DrawString3D(GaussPoint(m_arcA.v), colorA, " vA");
        DrawString3D(GaussPoint(m_arcB.u), colorB, " uB");
        DrawString3D(GaussPoint(m_arcB.v), colorB, " vB");

        DrawPoint(GaussPoint(m_arcA.peak), 10.0f, colorPeak);
        DrawString3D(GaussPoint(m_arcA.peak), colorPeak, " peak A");
        DrawPoint(GaussPoint(m_arcB.peak), 10.0f, colorPeak);
        DrawString3D(GaussPoint(m_arcB.peak), colorPeak, " peak B");

        DrawPoint(GaussPoint(m_edge.normal), 12.0f, colorN);
        DrawString3D(GaussPoint(m_edge.normal), colorN, " n");

        b3Vec3 dHat = b3Normalize(m_centerOffset);
        DrawPoint(GaussPoint(dHat), 10.0f, MakeColor(b3_colorWhite));
        DrawString3D(GaussPoint(dHat), MakeColor(b3_colorWhite), " d");

        float edgeBound = b3Dot(m_edge.normal, m_centerOffset) - m_radius;
        DrawTextLine("|d| - rA - rB = %.3f", b3Length(m_centerOffset) - m_radius);
        DrawArcText("A", m_arcA, edgeBound);
        DrawArcText("B", m_arcB, edgeBound);

        base.Render();
    }

    public static Sample Create(SampleContext context)
    {
        return new EdgeAxisWedge(context);
    }

    public b3HullData* m_hullA;
    public b3HullData* m_hullB;
    public EdgeAxis m_edge;
    public Arc m_arcA;
    public Arc m_arcB;
    public b3Vec3 m_centerOffset;
    public b3Pos m_gaussCenter;
    public float m_gaussRadius;
    public float m_radius;
    public float m_faceSeparationA;
    public float m_faceSeparationB;
    public uint m_seed;
    public int m_searchCount;
    public bool m_searchFound;
    public bool m_edgeWins;
    public b3BoxHull* m_box;
    public b3HullData* m_createdHull;
    public int m_hullType;
}

public unsafe class TriangleAndHull : TriangleManifold
{
    public static Sample Create(SampleContext sampleContext)
    {
        return new TriangleAndHull(sampleContext);
    }

    public TriangleAndHull(SampleContext sampleContext) : base(sampleContext)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 30.0f, 3.0f, b3Pos_zero);
        }

        // m_triangle[0] = { 1.00000000, 0, 1.00000000 };
        // m_triangle[1] = { 1.00000000, 0, 0.00000000 };
        // m_triangle[2] = { 0.00000000, 0, 0.00000000 };

        // Deep overlap where the hull face normal crosses the triangle edge, so SAT tries the edge pair,
        // but the edge closest points fall outside the segments. Only the hull face clip keeps a contact,
        // GJK sees overlap and returns nothing.
        m_triangle[0] = V3(0.259390f, -0.178787f, -0.292602f);
        m_triangle[1] = V3(0.861452f, 0.228978f, 0.393873f);
        m_triangle[2] = V3(-0.539058f, 0.127502f, 0.225728f);

        // m_hull points into the box, so the box lives in native memory where it does not move
        m_boxHull = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));
        *m_boxHull = b3MakeBoxHull(0.4f, 0.2f, 0.4f);

        m_transformA = b3WorldTransform_identity;
        m_transformB = b3WorldTransform_identity;
        // m_transformB.p = { -2.16650009f, 0.912535489f, 0.00000000f };

        /*
         *		separation	-0.0415397286	float
        type	2 '\x2'	unsigned char
        indexA	0 '\0'	unsigned char
        indexB	1 '\x1'	unsigned char
        hit	1 '\x1'	unsigned char

         */

        m_satCache = new b3SATCache
        {
            separation = -0.0107582733f,
            type = 1,
            indexA = 0,
            indexB = 4,
        };

        m_satCache = default;
        m_useCache = false;
        m_cylinder = b3CreateCylinder(0.4f, 0.05f, 0.0f, 6);
        m_hull = &m_boxHull->_base;
    }

    public override void Dispose()
    {
        b3DestroyHull(m_cylinder);
        m_cylinder = null;
        NativeMemory.Free(m_boxHull);
        m_boxHull = null;
        base.Dispose();
    }

    public override void Render()
    {
        DrawHull(m_transformB, in *m_hull, MakeColor(b3_colorGreen));

        b3WorldTransform xf;
        xf.p = b3TransformWorldPoint(m_transformB, m_hull->center);
        xf.q = m_transformB.q;
        DrawAxes(xf, 0.1f);

        base.Render();
    }

    public override void Step()
    {
        if (m_useCache == true)
        {
            if (m_manualFeature == 1)
            {
                m_satCache.type = (byte)b3_manualFaceAxisA;
            }
            else if (m_manualFeature == 2)
            {
                m_satCache.type = (byte)b3_manualFaceAxisB;
            }
            else if (m_manualFeature == 3)
            {
                m_satCache.type = (byte)b3_manualEdgePairAxis;
            }
        }
        else
        {
            m_satCache = default;
        }

        b3Transform xf = b3InvMulWorldTransforms(m_transformB, m_transformA);
        b3Vec3* localTriangle = stackalloc b3Vec3[3];
        localTriangle[0] = b3TransformPoint(xf, m_triangle[0]);
        localTriangle[1] = b3TransformPoint(xf, m_triangle[1]);
        localTriangle[2] = b3TransformPoint(xf, m_triangle[2]);

        fixed (b3LocalManifold* manifold = &m_manifold)
        fixed (b3SATCache* cache = &m_satCache)
        {
            b3CollideTriangleAndHull(manifold, m_pointCapacity, localTriangle[0], localTriangle[1], localTriangle[2], in *m_hull,
                                     cache, true);
        }
    }

    public b3BoxHull* m_boxHull;
    public b3HullData* m_cylinder;
    public b3HullData* m_hull;
}

// Minimal meshes that each show one kind of ghost collision and how ghost handling treats it.
// Contacts are computed fresh every step with the same triangle pipeline the world uses, so a
// breakpoint in the mesh collide function stops on this scene. Derive per shape type.
public sealed class GhostMesh
{
    public List<b3Vec3> vertices = new();
    public List<int> indices = new();
}

public delegate void GhostMeshBuildFcn(List<GhostMesh> meshes);

// C: struct GhostScene (not the shared Box3DSamples.GhostScene enum of ghost_collisions)
public struct GhostScene
{
    public string name;
    public string ghost;
    public string handling;
    public GhostMeshBuildFcn build;

    // Interpreted by the derived sample, for example box half extents
    public b3Vec3 extents;

    public b3Vec3 position;

    // Degrees, applied as yaw * pitch * roll
    public b3Vec3 angles;

    public bool speculative;

    public GhostScene(string name, string ghost, string handling, GhostMeshBuildFcn build, b3Vec3 extents, b3Vec3 position,
                      b3Vec3 angles, bool speculative)
    {
        this.name = name;
        this.ghost = ghost;
        this.handling = handling;
        this.build = build;
        this.extents = extents;
        this.position = position;
        this.angles = angles;
        this.speculative = speculative;
    }
}

public abstract unsafe class GhostManifold : Sample
{
    public const int m_maxScenes = 20;
    public const int m_manifoldCapacity = 32;
    public const int m_triangleCapacity = 64;
    public const int m_trianglePointCapacity = 64;

    public enum EdgeType
    {
        e_boundaryEdge,
        e_flatEdge,
        e_convexEdge,
        e_concaveEdge,
    }

    public sealed class MeshView
    {
        public GhostMesh source = new();
        public EdgeType[] edgeTypes = Array.Empty<EdgeType>();

        // By engine triangle index, which differs from the source order
        public b3Vec3[] triangleCenters = Array.Empty<b3Vec3>();
        public b3MeshData* data;
    }

    // C: struct TriangleResult { b3LocalManifold manifold; b3LocalManifoldPoint points[64]; }. The manifolds are in
    // m_triangleManifolds and their points in native memory, m_trianglePointCapacity per manifold.

    public struct TriangleQuery
    {
        public b3Vec3 a, b, c;
    }

    // C: the query callbacks get the sample itself, here the arrays they fill
    struct CenterContext
    {
        public b3Vec3* centers;
        public int count;
    }

    struct CollectContext
    {
        public TriangleQuery* triangles;
        public int* indices;
        public int count;
    }

    static readonly string[] s_featureNames = { "none", "tri face", "hull face", "edge1", "edge2",
                                                "edge3", "vertex1", "vertex2", "vertex3" };

    protected GhostManifold(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(30.0f, 25.0f, 4.0f, V3(0.0f, 0.3f, 0.0f));
        }

        m_scenes = Array.Empty<GhostScene>();
        m_sceneCount = 0;
        m_sceneIndex = 0;
        m_handleGhosts = true;
        m_speculative = true;
        m_drawTriangleManifolds = false;
        m_drawTriangleIndices = false;
        m_drawVertexIndices = false;
        m_cullDistance = 0.5f;
        m_showGizmo = false;
        m_gizmoLocal = false;
        m_transform = b3WorldTransform_identity;
        m_manifoldCount = 0;
        m_triangleManifoldCount = 0;

        m_trianglePoints = (b3LocalManifoldPoint*)NativeMemory.AllocZeroed(
            (nuint)(m_triangleCapacity * m_trianglePointCapacity * sizeof(b3LocalManifoldPoint)));
    }

    public override void Dispose()
    {
        DestroyMeshes();
        NativeMemory.Free(m_trianglePoints);
        m_trianglePoints = null;
        base.Dispose();
    }

    // Derived samples call this from their constructor
    public void SetScenes(GhostScene[] scenes, int count)
    {
        m_scenes = scenes;
        m_sceneCount = count;

        int nameCount = b3MinInt(m_sceneCount, m_maxScenes);
        m_sceneNames = new string[nameCount];
        for (int i = 0; i < nameCount; ++i)
        {
            m_sceneNames[i] = m_scenes[i].name;
        }

        LoadScene(0);
    }

    public abstract void CreateShape(in GhostScene scene);

    public abstract int CollideMesh(b3Manifold* manifolds, int capacity, in b3Mesh mesh, b3Transform transformBtoA, bool speculative,
                                    bool handleGhosts);

    // Triangle in the shape frame, before any ghost handling
    public abstract void CollideTriangle(b3LocalManifold* manifold, int capacity, b3Vec3* triangle, bool speculative);

    public abstract void DrawShape(b3WorldTransform transform);

    public abstract b3AABB ComputeShapeBounds(b3Transform transform);

    public void DestroyMeshes()
    {
        foreach (MeshView mesh in m_meshes)
        {
            b3DestroyMesh(mesh.data);
        }
        m_meshes.Clear();
    }

    public void LoadScene(int index)
    {
        DestroyMeshes();

        m_sceneIndex = index;
        ref GhostScene scene = ref m_scenes[index];

        List<GhostMesh> sources = new();
        scene.build(sources);

        foreach (GhostMesh source in sources)
        {
            b3Vec3[] vertices = source.vertices.ToArray();
            int[] indices = source.indices.ToArray();

            MeshView mesh = new MeshView();
            mesh.source = source;

            b3MeshDef meshDef = default;
            fixed (b3Vec3* vertexPointer = vertices)
            fixed (int* indexPointer = indices)
            {
                meshDef.vertices = vertexPointer;
                meshDef.indices = indexPointer;
                meshDef.vertexCount = vertices.Length;
                meshDef.triangleCount = indices.Length / 3;
                meshDef.weldVertices = true;
                meshDef.weldTolerance = 0.001f;
                meshDef.identifyEdges = true;

                mesh.data = b3CreateMesh(in meshDef, ref Unsafe.NullRef<int>(), 0);
            }
            ClassifyEdges(mesh);

            b3AABB bounds = AABB(vertices[0], vertices[0]);
            foreach (b3Vec3 vertex in vertices)
            {
                bounds.lowerBound = b3Min(bounds.lowerBound, vertex);
                bounds.upperBound = b3Max(bounds.upperBound, vertex);
            }

            b3Vec3 margin = V3(0.1f, 0.1f, 0.1f);
            bounds.lowerBound = b3Sub(bounds.lowerBound, margin);
            bounds.upperBound = b3Add(bounds.upperBound, margin);

            mesh.triangleCenters = new b3Vec3[meshDef.triangleCount];
            b3Mesh query = new b3Mesh { data = mesh.data, scale = b3Vec3_one };
            fixed (b3Vec3* centers = mesh.triangleCenters)
            {
                CenterContext centerContext = new CenterContext { centers = centers, count = mesh.triangleCenters.Length };
#if WEB
                b3QueryMesh(in query, bounds, (IntPtr)(void*)(delegate* unmanaged<b3Vec3*, b3Vec3*, b3Vec3*, int, void*, byte>)&StoreTriangleCenter,
#else
                b3QueryMesh(in query, bounds, (IntPtr)(delegate* unmanaged<b3Vec3, b3Vec3, b3Vec3, int, void*, byte>)&StoreTriangleCenter,
#endif
                            &centerContext);
            }
            m_meshes.Add(mesh);
        }

        ResetPose();
        m_speculative = scene.speculative;
        CreateShape(scene);
    }

    public void ResetPose()
    {
        ref GhostScene scene = ref m_scenes[m_sceneIndex];
        float toRadians = B3_PI / 180.0f;
        b3Quat qx = b3MakeQuatFromAxisAngle(b3Vec3_axisX, scene.angles.x * toRadians);
        b3Quat qy = b3MakeQuatFromAxisAngle(b3Vec3_axisY, scene.angles.y * toRadians);
        b3Quat qz = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, scene.angles.z * toRadians);
        m_transform.q = b3MulQuat(qy, b3MulQuat(qx, qz));
        m_transform.p = b3OffsetPos(b3Pos_zero, scene.position);
    }

    // Matches edges by vertex index, so a t-junction or a seam between meshes is a boundary edge,
    // as in the mesh builder
    public static void ClassifyEdges(MeshView mesh)
    {
        List<b3Vec3> v = mesh.source.vertices;
        List<int> idx = mesh.source.indices;
        int triangleCount = idx.Count / 3;
        mesh.edgeTypes = new EdgeType[3 * triangleCount];
        Array.Fill(mesh.edgeTypes, EdgeType.e_boundaryEdge);

        for (int i = 0; i < triangleCount; ++i)
        {
            int t = 3 * i;
            b3Vec3 normal = b3Normalize(b3Cross(b3Sub(v[idx[t + 1]], v[idx[t]]), b3Sub(v[idx[t + 2]], v[idx[t]])));

            for (int k = 0; k < 3; ++k)
            {
                int a = idx[t + k];
                int b = idx[t + (k < 2 ? k + 1 : 0)];

                for (int j = 0; j < triangleCount; ++j)
                {
                    int u = 3 * j;
                    for (int m = 0; m < 3 && j != i; ++m)
                    {
                        if (idx[u + m] != b || idx[u + (m < 2 ? m + 1 : 0)] != a)
                        {
                            continue;
                        }

                        int opposite = idx[u + (m > 0 ? m - 1 : 2)];
                        float distance = b3Dot(normal, b3Sub(v[opposite], v[a]));
                        float tolerance = 0.001f;
                        EdgeType type = distance < -tolerance
                                            ? EdgeType.e_convexEdge
                                            : (distance > tolerance ? EdgeType.e_concaveEdge : EdgeType.e_flatEdge);
                        mesh.edgeTypes[3 * i + k] = type;
                    }
                }
            }
        }
    }

    // C: bool b3MeshQueryFcn( b3Vec3 a, b3Vec3 b, b3Vec3 c, int triangleIndex, void* context ), bool is one byte
    [UnmanagedCallersOnly]
#if WEB
    static byte StoreTriangleCenter(b3Vec3* aWebPtr, b3Vec3* bWebPtr, b3Vec3* cWebPtr, int triangleIndex, void* context)
    {
        b3Vec3 a = *aWebPtr;
        b3Vec3 b = *bWebPtr;
        b3Vec3 c = *cWebPtr;
#else
    static byte StoreTriangleCenter(b3Vec3 a, b3Vec3 b, b3Vec3 c, int triangleIndex, void* context)
    {
#endif
        CenterContext* centers = (CenterContext*)context;
        if (triangleIndex < centers->count)
        {
            centers->centers[triangleIndex] = b3MulSV(1.0f / 3.0f, b3Add(a, b3Add(b, c)));
        }
        return 1;
    }

    [UnmanagedCallersOnly]
#if WEB
    static byte CollectTriangle(b3Vec3* aWebPtr, b3Vec3* bWebPtr, b3Vec3* cWebPtr, int triangleIndex, void* context)
    {
        b3Vec3 a = *aWebPtr;
        b3Vec3 b = *bWebPtr;
        b3Vec3 c = *cWebPtr;
#else
    static byte CollectTriangle(b3Vec3 a, b3Vec3 b, b3Vec3 c, int triangleIndex, void* context)
    {
#endif
        CollectContext* self = (CollectContext*)context;
        if (self->count == m_triangleCapacity)
        {
            return 0;
        }

        self->triangles[self->count] = new TriangleQuery { a = a, b = b, c = c };
        self->indices[self->count] = triangleIndex;
        self->count += 1;
        return 1;
    }

    public override void Step()
    {
        // Mesh frame is the world frame
        b3Transform transformBtoA = b3InvMulWorldTransforms(b3WorldTransform_identity, m_transform);

        m_manifoldCount = 0;
        fixed (b3Manifold* manifolds = m_manifolds)
        {
            for (int i = 0; i < m_meshes.Count; ++i)
            {
                b3Mesh mesh = new b3Mesh { data = m_meshes[i].data, scale = b3Vec3_one };
                int count = CollideMesh(manifolds + m_manifoldCount, m_manifoldCapacity - m_manifoldCount, in mesh, transformBtoA,
                                        m_speculative, m_handleGhosts);
                for (int j = 0; j < count; ++j)
                {
                    m_manifoldMesh[m_manifoldCount + j] = i;
                }
                m_manifoldCount += count;
            }
        }

        m_triangleManifoldCount = 0;
        if (m_drawTriangleManifolds == false)
        {
            return;
        }

        b3AABB bounds = ComputeShapeBounds(transformBtoA);
        float margin = B3_SPECULATIVE_DISTANCE;
        bounds.lowerBound = b3Sub(bounds.lowerBound, V3(margin, margin, margin));
        bounds.upperBound = b3Add(bounds.upperBound, V3(margin, margin, margin));

        b3Transform transformAtoB = b3InvMulWorldTransforms(m_transform, b3WorldTransform_identity);
        b3Vec3* triangle = stackalloc b3Vec3[3];
        foreach (MeshView drawMesh in m_meshes)
        {
            b3Mesh mesh = new b3Mesh { data = drawMesh.data, scale = b3Vec3_one };
            int @base = m_triangleManifoldCount;
            fixed (TriangleQuery* queryTriangles = m_queryTriangles)
            fixed (int* queryIndices = m_queryIndices)
            {
                CollectContext collect = new CollectContext { triangles = queryTriangles, indices = queryIndices, count = m_triangleManifoldCount };
#if WEB
                b3QueryMesh(in mesh, bounds, (IntPtr)(void*)(delegate* unmanaged<b3Vec3*, b3Vec3*, b3Vec3*, int, void*, byte>)&CollectTriangle,
#else
                b3QueryMesh(in mesh, bounds, (IntPtr)(delegate* unmanaged<b3Vec3, b3Vec3, b3Vec3, int, void*, byte>)&CollectTriangle,
#endif
                            &collect);
                m_triangleManifoldCount = collect.count;
            }

            for (int i = @base; i < m_triangleManifoldCount; ++i)
            {
                ref TriangleQuery query = ref m_queryTriangles[i];
                triangle[0] = b3TransformPoint(transformAtoB, query.a);
                triangle[1] = b3TransformPoint(transformAtoB, query.b);
                triangle[2] = b3TransformPoint(transformAtoB, query.c);

                ref b3LocalManifold tm = ref m_triangleManifolds[i];
                tm = default;
                tm.points = m_trianglePoints + i * m_trianglePointCapacity;
                fixed (b3LocalManifold* manifold = &tm)
                {
                    CollideTriangle(manifold, m_trianglePointCapacity, triangle, m_speculative);
                }
                tm.triangleIndex = m_queryIndices[i];
            }
        }
    }

    public override void Render()
    {
        // C: drawn by DrawSampleWindows, see TransformGizmo
        if (m_showGizmo)
        {
            m_gizmo.Draw(m_camera, m_transform, m_gizmoLocal, m_context.mouseX, m_context.mouseY);
        }

        ref GhostScene scene = ref m_scenes[m_sceneIndex];
        DrawTextLine("%s", scene.name);
        DrawTextLine("ghost: %s", scene.ghost);
        DrawTextLine("handling: %s", scene.handling);
        DrawTextLine("manifolds: %d", m_manifoldCount);

        DrawGroundGrid(80);

        Vec4* edgeColors = stackalloc Vec4[4];
        edgeColors[0] = MakeColor(b3_colorRed);
        edgeColors[1] = MakeColor(b3_colorGray);
        edgeColors[2] = MakeColor(b3_colorOrange);
        edgeColors[3] = MakeColor(b3_colorDodgerBlue);

        Vec4* faceColors = stackalloc Vec4[2];
        faceColors[0] = MakeColor(b3_colorDarkSlateGray);
        faceColors[1] = MakeColor(b3_colorDarkOliveGreen);

        b3Vec3* corners = stackalloc b3Vec3[3];
        for (int i = 0; i < m_meshes.Count; ++i)
        {
            MeshView mesh = m_meshes[i];
            List<b3Vec3> v = mesh.source.vertices;
            List<int> idx = mesh.source.indices;
            int triangleCount = idx.Count / 3;

            for (int t = 0; t < triangleCount; ++t)
            {
                b3Vec3 a = v[idx[3 * t]], b = v[idx[3 * t + 1]], c = v[idx[3 * t + 2]];
                DrawTriangle(b3WorldTransform_identity, a, b, c, faceColors[i & 1]);

                corners[0] = a;
                corners[1] = b;
                corners[2] = c;
                for (int k = 0; k < 3; ++k)
                {
                    b3Pos p1 = b3OffsetPos(b3Pos_zero, corners[k]);
                    b3Pos p2 = b3OffsetPos(b3Pos_zero, corners[k < 2 ? k + 1 : 0]);
                    DrawLine(p1, p2, edgeColors[(int)mesh.edgeTypes[3 * t + k]]);
                }
            }
        }

        if (m_drawTriangleIndices)
        {
            bool multipleMeshes = m_meshes.Count > 1;
            for (int i = 0; i < m_meshes.Count; ++i)
            {
                b3Vec3[] centers = m_meshes[i].triangleCenters;
                for (int t = 0; t < centers.Length; ++t)
                {
                    b3Pos center = b3OffsetPos(b3Pos_zero, centers[t]);
                    if (multipleMeshes)
                    {
                        DrawString3D(center, MakeColor(b3_colorLightGray), CFormat.Format("m%d t%d", i, t));
                    }
                    else
                    {
                        DrawString3D(center, MakeColor(b3_colorLightGray), CFormat.Format("t%d", t));
                    }
                }
            }
        }

        if (m_drawVertexIndices)
        {
            bool multipleMeshes = m_meshes.Count > 1;
            for (int i = 0; i < m_meshes.Count; ++i)
            {
                // Welded engine vertices, which differ from the source vertices
                b3MeshData* data = m_meshes[i].data;
                b3Vec3* vertices = b3GetMeshVertices(data);
                for (int v = 0; v < data->vertexCount; ++v)
                {
                    b3Pos point = b3OffsetPos(b3Pos_zero, vertices[v]);
                    if (multipleMeshes)
                    {
                        DrawString3D(point, MakeColor(b3_colorAquamarine), CFormat.Format("m%d v%d", i, v));
                    }
                    else
                    {
                        DrawString3D(point, MakeColor(b3_colorAquamarine), CFormat.Format("v%d", v));
                    }
                }
            }
        }

        DrawShape(m_transform);

        float length = 0.3f * b3GetLengthUnitsPerMeter();
        for (int i = 0; i < m_manifoldCount; ++i)
        {
            b3Vec3 offset = V3(0.0f, 0.01f * i, 0.0f);
            ref b3Manifold manifold = ref m_manifolds[i];
            for (int j = 0; j < manifold.pointCount; ++j)
            {
                ref b3ManifoldPoint mp = ref manifold.points[j];
                if (mp.separation > 0.01f * m_cullDistance)
                {
                    continue;
                }
                b3Pos point = b3OffsetPos(b3Pos_zero, mp.anchorA);
                point = b3OffsetPos(point, offset);
                Vec4 color = mp.separation > 0.0f ? MakeColor(b3_colorWhite) : MakeColor(b3_colorYellow);
                DrawArrow(point, point + length * manifold.normal, color);
                DrawPoint(point, 8.0f, color);
                DrawString3D(point, MakeColor(b3_colorWhite), CFormat.Format("  %.1f mm", 1000.0f * mp.separation));
            }

            DrawTextLine("  mesh %d normal (%.3f %.3f %.3f) points %d", m_manifoldMesh[i], manifold.normal.x, manifold.normal.y,
                         manifold.normal.z, manifold.pointCount);
        }

        if (m_drawTriangleManifolds)
        {
            b3Matrix3 rotation = b3MakeMatrixFromQuat(m_transform.q);

            for (int i = 0; i < m_triangleManifoldCount; ++i)
            {
                ref b3LocalManifold manifold = ref m_triangleManifolds[i];
                if (manifold.pointCount == 0)
                {
                    continue;
                }

                b3Vec3 normal = b3MulMV(rotation, manifold.normal);
                for (int j = 0; j < manifold.pointCount; ++j)
                {
                    b3Pos point = b3TransformWorldPoint(m_transform, manifold.points[j].point);
                    DrawArrow(point, point + 0.5f * length * normal, MakeColor(b3_colorOrange));
                }

                b3Pos labelPoint = b3TransformWorldPoint(m_transform, manifold.points[0].point);
                DrawString3D(labelPoint + 0.5f * length * normal, MakeColor(b3_colorOrange),
                             CFormat.Format(" t%d %s", manifold.triangleIndex, s_featureNames[(int)manifold.feature]));
            }
        }

        DrawAxes(b3WorldTransform_identity, 0.25f);
    }

    public override bool HasSolverControls()
    {
        return false;
    }

    public override bool HasProfile()
    {
        return false;
    }

    public override bool DrawControls()
    {
        int count = b3MinInt(m_sceneCount, m_maxScenes);

        UI.PushItemWidth(220.0f);
        int index = m_sceneIndex;
        if (UI.Combo("Scene", ref index, m_sceneNames, count))
        {
            LoadScene(index);
        }
        UI.PopItemWidth();

        UI.Checkbox("Ghost Handling", ref m_handleGhosts);
        UI.Checkbox("Speculative", ref m_speculative);
        UI.Checkbox("Triangle Manifolds", ref m_drawTriangleManifolds);
        UI.Checkbox("Triangle Indices", ref m_drawTriangleIndices);
        UI.Checkbox("Vertex Indices", ref m_drawVertexIndices);
        UI.SliderFloat("Cull Distance", ref m_cullDistance, 0.0f, 200.0f, "%0.1f cm");
        if (UI.Button("Reset Pose"))
        {
            ResetPose();
        }

        TransformGizmo.DrawControls(ref m_showGizmo, ref m_gizmoLocal);

        UI.TextColored(new UIColor(1.0f, 0.0f, 0.0f, 1.0f), "boundary");
        UI.SameLine();
        UI.TextColored(new UIColor(0.5f, 0.5f, 0.5f, 1.0f), "flat");
        UI.SameLine();
        UI.TextColored(new UIColor(1.0f, 0.65f, 0.0f, 1.0f), "convex");
        UI.SameLine();
        UI.TextColored(new UIColor(0.12f, 0.56f, 1.0f, 1.0f), "concave");
        return true;
    }

    public override void Keyboard(int key, int action, int modifiers)
    {
        if (key == KEY_G && action == ACTION_PRESS && modifiers == 0)
        {
            m_showGizmo = !m_showGizmo;
        }
    }

    // The gizmo moves the shape, so keep the picking in Sample off
    public override void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (m_showGizmo)
        {
            m_gizmo.MouseDown(m_camera, p, button, modifiers, m_transform, m_gizmoLocal);
        }
    }

    public override void MouseMove(b3Vec2 p)
    {
        base.MouseMove(p);
        if (m_showGizmo)
        {
            m_gizmo.MouseMove(m_camera, p, ref m_transform);
        }
        else
        {
            m_gizmo.MouseUp();
        }
    }

    public override void MouseUp(b3Vec2 p, int button)
    {
        base.MouseUp(p, button);
        m_gizmo.MouseUp();
    }

    public GhostScene[] m_scenes;
    public string[] m_sceneNames = Array.Empty<string>();
    public int m_sceneCount;
    public int m_sceneIndex;
    public List<MeshView> m_meshes = new();

    public b3WorldTransform m_transform;
    public bool m_handleGhosts;
    public float m_cullDistance;
    public bool m_speculative;
    public bool m_drawTriangleManifolds;
    public bool m_drawTriangleIndices;
    public bool m_drawVertexIndices;
    public bool m_showGizmo;
    public bool m_gizmoLocal;
    public readonly TransformGizmo m_gizmo = new TransformGizmo();

    public b3Manifold[] m_manifolds = new b3Manifold[m_manifoldCapacity];
    public int[] m_manifoldMesh = new int[m_manifoldCapacity];
    public int m_manifoldCount;

    public TriangleQuery[] m_queryTriangles = new TriangleQuery[m_triangleCapacity];
    public int[] m_queryIndices = new int[m_triangleCapacity];
    public b3LocalManifold[] m_triangleManifolds = new b3LocalManifold[m_triangleCapacity];
    public b3LocalManifoldPoint* m_trianglePoints;
    public int m_triangleManifoldCount;
}

// The C file-static mesh builders and scene tables
public static class GhostBuilders
{
    // Most surfaces in these scenes face up, so wind each triangle upward unless told otherwise
    public static void AddGhostTriangle(GhostMesh mesh, int a, int b, int c)
    {
        AddGhostTriangle(mesh, a, b, c, b3Vec3_axisY);
    }

    public static void AddGhostTriangle(GhostMesh mesh, int a, int b, int c, b3Vec3 facing)
    {
        b3Vec3 va = mesh.vertices[a];
        b3Vec3 normal = b3Cross(b3Sub(mesh.vertices[b], va), b3Sub(mesh.vertices[c], va));
        if (b3Dot(normal, facing) < 0.0f)
        {
            int temp = b;
            b = c;
            c = temp;
        }

        mesh.indices.Add(a);
        mesh.indices.Add(b);
        mesh.indices.Add(c);
    }

    // Two triangles sharing the edge x = 0, optionally folded along it
    public static void BuildGhostFold(List<GhostMesh> meshes, float crestHeight, float sideHeight)
    {
        float w = 2.0f, l = 2.0f;
        GhostMesh mesh = new GhostMesh();
        mesh.vertices = [V3(0.0f, crestHeight, -w),
                         V3(0.0f, crestHeight, w),
                         V3(-l, sideHeight, 0.0f),
                         V3(l, sideHeight, 0.0f)];
        AddGhostTriangle(mesh, 0, 1, 2);
        AddGhostTriangle(mesh, 1, 0, 3);
        meshes.Add(mesh);
    }

    public static void BuildGhostFlat(List<GhostMesh> meshes)
    {
        BuildGhostFold(meshes, 0.0f, 0.0f);
    }

    // 15 degree slopes
    public static void BuildGhostCrest(List<GhostMesh> meshes)
    {
        BuildGhostFold(meshes, 2.0f * MathF.Tan(15.0f * B3_PI / 180.0f), 0.0f);
    }

    public static void BuildGhostValley(List<GhostMesh> meshes)
    {
        BuildGhostFold(meshes, 0.0f, 2.0f * MathF.Tan(15.0f * B3_PI / 180.0f));
    }

    // Rotated so the box corner arrives in the middle of a wedge
    public static void BuildGhostFan(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        mesh.vertices.Add(b3Vec3_zero);
        for (int i = 0; i < 6; ++i)
        {
            float angle = (i + 0.5f) * B3_PI / 3.0f;
            mesh.vertices.Add(V3(2.0f * MathF.Cos(angle), 0.0f, 2.0f * MathF.Sin(angle)));
        }

        for (int i = 0; i < 6; ++i)
        {
            AddGhostTriangle(mesh, 0, 1 + i, 1 + (i + 1) % 6);
        }
        meshes.Add(mesh);
    }

    // The right side is split at a vertex in the middle of the left triangle edge
    public static void BuildGhostTJunction(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        mesh.vertices = [V3(0.0f, 0.0f, -2.0f),
                         V3(0.0f, 0.0f, 2.0f),
                         V3(-2.0f, 0.0f, 0.0f),
                         V3(2.0f, 0.0f, 0.0f),
                         b3Vec3_zero];
        AddGhostTriangle(mesh, 0, 1, 2);
        AddGhostTriangle(mesh, 4, 1, 3);
        AddGhostTriangle(mesh, 0, 4, 3);
        meshes.Add(mesh);
    }

    // A 90 degree convex ridge along z, two cells along the ridge
    public static void BuildGhostRidge(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        ReadOnlySpan<b3Vec2> profile = [V2(-1.5f, -1.5f), V2(0.0f, 0.0f), V2(1.5f, -1.5f)];
        ReadOnlySpan<b3Vec3> facings = [V3(-1.0f, 1.0f, 0.0f), V3(1.0f, 1.0f, 0.0f)];
        for (int k = 0; k < 3; ++k)
        {
            for (int i = 0; i < 3; ++i)
            {
                mesh.vertices.Add(V3(profile[i].x, profile[i].y, -1.0f + k));
            }
        }

        for (int k = 0; k < 2; ++k)
        {
            for (int i = 0; i < 2; ++i)
            {
                int a = 3 * k + i;
                int b = a + 1;
                int c = a + 4;
                int d = a + 3;
                AddGhostTriangle(mesh, a, b, c, facings[i]);
                AddGhostTriangle(mesh, a, c, d, facings[i]);
            }
        }
        meshes.Add(mesh);
    }

    // A welded strip with an open boundary along x = 0, like a PEEL slab lying on other ground
    public static void BuildGhostStrip(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        for (int row = 0; row < 5; ++row)
        {
            for (int column = 0; column < 3; ++column)
            {
                mesh.vertices.Add(V3(0.5f * column, 0.0f, -1.0f + 0.5f * row));
            }
        }

        for (int row = 0; row < 4; ++row)
        {
            for (int column = 0; column < 2; ++column)
            {
                int a = 3 * row + column;
                int b = a + 1;
                int c = a + 4;
                int d = a + 3;
                if (((row + column) & 1) != 0)
                {
                    AddGhostTriangle(mesh, a, d, b);
                    AddGhostTriangle(mesh, d, c, b);
                }
                else
                {
                    AddGhostTriangle(mesh, a, d, c);
                    AddGhostTriangle(mesh, c, b, a);
                }
            }
        }
        meshes.Add(mesh);
    }

    // s&box units are inches. Beam top at y = 0 for x > 0, chamfer dropping 1 inch over 1.5 inch for x
    // < 0, 8 inch cells along z with the chamfer quads split like the s&box sample. A side depth in inches
    // adds a vertical face below the chamfer, so the chamfer bottom edge is convex instead of a boundary.
    public static void BuildChamferBeam(List<GhostMesh> meshes, float sideDepth)
    {
        float inch = 0.0254f;
        bool hasSide = sideDepth > 0.0f;
        int rowSize = hasSide ? 4 : 3;
        GhostMesh mesh = new GhostMesh();
        for (int k = 0; k <= 4; ++k)
        {
            float z = 4.0f * (-16.0f + 8.0f * k) * inch;
            mesh.vertices.Add(V3(-1.5f * inch, -1.0f * inch, z));
            mesh.vertices.Add(V3(0.0f, 0.0f, z));
            mesh.vertices.Add(V3(48.0f * inch, 0.0f, z));
            if (hasSide)
            {
                mesh.vertices.Add(V3(-1.5f * inch, (-1.0f - sideDepth) * inch, z));
            }
        }

        for (int k = 0; k < 4; ++k)
        {
            int low0 = rowSize * k, top0 = low0 + 1, far0 = low0 + 2;
            int low1 = low0 + rowSize, top1 = top0 + rowSize, far1 = far0 + rowSize;
            AddGhostTriangle(mesh, low0, low1, top1);
            AddGhostTriangle(mesh, low0, top1, top0);
            AddGhostTriangle(mesh, top0, top1, far1);
            AddGhostTriangle(mesh, top0, far1, far0);

            if (hasSide)
            {
                int side0 = low0 + 3, side1 = low1 + 3;
                b3Vec3 facing = V3(-1.0f, 0.0f, 0.0f);
                AddGhostTriangle(mesh, side0, side1, low1, facing);
                AddGhostTriangle(mesh, side0, low1, low0, facing);
            }
        }
        meshes.Add(mesh);
    }

    public static void BuildGhostChamfer(List<GhostMesh> meshes)
    {
        BuildChamferBeam(meshes, 0.0f);
    }

    public static void BuildGhostChamferExtended(List<GhostMesh> meshes)
    {
        BuildChamferBeam(meshes, 6.0f);
    }

    // A conveyor side rail running along x, from the Conveyor Circuit sample. The upper half of the inner
    // wall facing -z and the 8 cm rail top meet at a convex edge, two cells along x so the vertex at x = 0
    // is interior. Quad diagonals alternate as in the conveyor mesh.
    public static void BuildGhostRail(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        ReadOnlySpan<b3Vec2> section = [V2(0.0f, 0.175f), V2(0.0f, 0.35f), V2(0.08f, 0.35f)];
        for (int row = 0; row < 3; ++row)
        {
            for (int column = 0; column < 3; ++column)
            {
                mesh.vertices.Add(V3(-0.25f + 0.25f * column, section[row].y, section[row].x));
            }
        }

        ReadOnlySpan<b3Vec3> facings = [V3(0.0f, 0.0f, -1.0f), b3Vec3_axisY];
        for (int row = 0; row < 2; ++row)
        {
            for (int column = 0; column < 2; ++column)
            {
                int a = 3 * row + column;
                int b = a + 1;
                int c = a + 4;
                int d = a + 3;
                if (((row + column) & 1) != 0)
                {
                    AddGhostTriangle(mesh, a, d, b, facings[row]);
                    AddGhostTriangle(mesh, d, c, b, facings[row]);
                }
                else
                {
                    AddGhostTriangle(mesh, a, d, c, facings[row]);
                    AddGhostTriangle(mesh, c, b, a, facings[row]);
                }
            }
        }
        meshes.Add(mesh);
    }

    // A 35 degree ridge along x that runs into a wall rising toward x = 1, so the ridge end at the origin
    // is a saddle vertex, convex across the ridge and concave along it. The ridge sags 4 mm toward x = -2.
    public static void BuildGhostSaddleRidge(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        ReadOnlySpan<float> xs = [-2.0f, 0.0f, 1.0f];
        ReadOnlySpan<float> crests = [-0.004f, 0.0f, 0.3f];
        ReadOnlySpan<float> sides = [-0.7f, -0.7f, -0.4f];
        for (int i = 0; i < 3; ++i)
        {
            mesh.vertices.Add(V3(xs[i], sides[i], -1.0f));
            mesh.vertices.Add(V3(xs[i], crests[i], 0.0f));
            mesh.vertices.Add(V3(xs[i], sides[i], 1.0f));
        }

        for (int i = 0; i < 2; ++i)
        {
            for (int k = 0; k < 2; ++k)
            {
                int a = 3 * i + k;
                int b = a + 1;
                int c = a + 3;
                int d = a + 4;
                AddGhostTriangle(mesh, a, b, c);
                AddGhostTriangle(mesh, c, b, d);
            }
        }
        meshes.Add(mesh);
    }

    // The ghost oracle wave, 3 m square with 25 cm cells
    public static unsafe void BuildGhostWave(List<GhostMesh> meshes)
    {
        b3MeshData* data = CreateOracleMesh(e_oracleWave);
        b3Vec3* vertices = b3GetMeshVertices(data);
        b3MeshTriangle* triangles = b3GetMeshTriangles(data);

        GhostMesh mesh = new GhostMesh();
        for (int i = 0; i < data->vertexCount; ++i)
        {
            mesh.vertices.Add(vertices[i]);
        }
        for (int i = 0; i < data->triangleCount; ++i)
        {
            mesh.indices.Add(triangles[i].index1);
            mesh.indices.Add(triangles[i].index2);
            mesh.indices.Add(triangles[i].index3);
        }

        b3DestroyMesh(data);
        meshes.Add(mesh);
    }

    // A flat floor for x > 0 meeting a 10 degree ramp at the concave edge x = 0
    public static void BuildGhostRamp(List<GhostMesh> meshes)
    {
        GhostMesh mesh = new GhostMesh();
        mesh.vertices = [V3(0.0f, 0.0f, -2.0f),
                         V3(0.0f, 0.0f, 2.0f),
                         V3(-2.0f, 2.0f * MathF.Tan(10.0f * B3_PI / 180.0f), 0.0f),
                         V3(2.0f, 0.0f, 0.0f)];
        AddGhostTriangle(mesh, 0, 1, 2);
        AddGhostTriangle(mesh, 1, 0, 3);
        meshes.Add(mesh);
    }

    // A hub whose six spokes alternate 8 degree ridges and 32 degree gullies, so every fan triangle has a
    // concave edge and the mesh flags the hub concave. Every spoke still runs downhill, so the hub is the
    // closest point for a body resting on it.
    public static void BuildGhostSaddle(List<GhostMesh> meshes)
    {
        float radius = 1.5f;
        float toRadians = B3_PI / 180.0f;
        float hubHeight = radius * MathF.Tan(32.0f * toRadians);

        GhostMesh mesh = new GhostMesh();
        mesh.vertices.Add(V3(0.0f, hubHeight, 0.0f));
        for (int i = 0; i < 6; ++i)
        {
            float angle = i * B3_PI / 3.0f;
            float drop = (i & 1) != 0 ? 32.0f : 8.0f;
            mesh.vertices.Add(V3(radius * MathF.Cos(angle), hubHeight - radius * MathF.Tan(drop * toRadians), radius * MathF.Sin(angle)));
        }

        for (int i = 0; i < 6; ++i)
        {
            AddGhostTriangle(mesh, 0, 1 + i, 1 + (i + 1) % 6);
        }
        meshes.Add(mesh);
    }

    public const float s_inch = 0.0254f;

    public static readonly GhostScene[] s_hullGhostScenes =
    {
        new GhostScene(
            "Flat edge, side face",
            "box 1 cm deep, leading face 5 mm past the shared edge, the right triangle picks the box " +
            "side face",
            "flat edge, the hull face snaps to the triangle normal",
            BuildGhostFlat,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.495f, 0.49f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
        new GhostScene(
            "Flat edge, corner",
            "box yawed 45 degrees, a corner 1 mm deep stops 1 mm short of the shared edge, edge pair " +
            "normal",
            "flat edge, snap to the triangle face, which has no points here",
            BuildGhostFlat,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.708f, 0.499f, 0.0f),
            V3(0.0f, 45.0f, 0.0f),
            true),
        new GhostScene(
            "Flat vertex",
            "the corner stops 3 mm short of the fan center, triangles ahead see the center vertex and " +
            "the box side faces",
            "flat vertex and edges, snap",
            BuildGhostFan,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.71f, 0.499f, 0.0f),
            V3(0.0f, 45.0f, 0.0f),
            true),
        new GhostScene(
            "Convex edge",
            "box on the right slope tilted 8 degrees, the left triangle crest edge gives a normal past " +
            "the right slope",
            "convex edge, the normal is outside the edge cone so the left triangle skips and the right " +
            "one owns the contact",
            BuildGhostCrest,
            V3(0.5f, 0.5f, 0.5f),
            V3(0.57f, 0.959f, 0.0f),
            V3(0.0f, 0.0f, -8.0f),
            true),
        new GhostScene(
            "Concave edge",
            "box on the left slope tilted 20 degrees, its corner in the fold, the right triangle picks " +
            "the box side face",
            "concave edge, snap to the triangle face",
            BuildGhostValley,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.3f, 0.64f, 0.0f),
            V3(0.0f, 0.0f, -20.0f),
            true),
        new GhostScene(
            "Concave edge, deep",
            "box on the left slope tilted 18 degrees and 2 cm deep, the right triangle picks the box side " +
            "face 11 mm deep",
            "concave edge, snap to the triangle face, which has no points here, so the left triangle owns " +
            "the contact",
            BuildGhostValley,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.314f, 0.61f, 0.0f),
            V3(0.0f, 0.0f, -18.0f),
            true),
        new GhostScene(
            "Ridge, deep",
            "box corner jammed on a 90 degree ridge, the apex is 3 cm inside the box, 28 mm into the left " +
            "slope and 34 mm into the right",
            "deep, the right triangle picks an edge pair, a convex skip that snaps when deep, and its face " +
            "contact is empty. The left triangles snap to their own face, which pushes the box off the apex",
            BuildGhostRidge,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.564f, 0.579f, -0.016f),
            V3(-32.0f, -20.0f, 8.0f),
            true),
        new GhostScene(
            "T-junction",
            "a vertex in the middle of the left triangle edge, the left edge matches neither right edge " +
            "so all three are boundary edges",
            "unsupported, the mesh must be welded. Boundary edges are 90 degree convex edges, so the " +
            "T-junction vertex admits the box side face normal",
            BuildGhostTJunction,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.708f, 0.499f, 0.3f),
            V3(0.0f, 45.0f, 0.0f),
            true),
        new GhostScene(
            "Open boundary",
            "box hanging over the open edge of a welded strip, yawed 5 degrees and 1 cm deep, its leading " +
            "face 5 mm past the row edge at the boundary vertex",
            "boundary edge, a 90 degree convex edge. The normal leans over the next row triangle at the " +
            "boundary vertex, so it snaps to the triangle face",
            BuildGhostStrip,
            V3(0.5f, 0.5f, 0.5f),
            V3(-0.25f, 0.49f, 0.019f),
            V3(0.0f, 5.0f, 0.0f),
            true),
        new GhostScene(
            "Chamfer",
            "none without handling, SAT picks the box bottom for the chamfer triangles, 0.07 inch deep",
            "causes the ghost, the deepest point is on a flat chamfer vertex or diagonal next to the " +
            "convex top edge so the " +
            "hull face snaps to the 34 degree chamfer normal (ghost plan step 2c)",
            BuildGhostChamfer,
            V3(16.0f * s_inch, 36.0f * s_inch, 16.0f * s_inch),
            V3(4.0f * s_inch, 36.0f * s_inch - 0.073f * s_inch, 3.0f * s_inch),
            V3(0.0f, 0.0f, 0.0f),
            false),
        new GhostScene(
            "Chamfer extended",
            "the chamfer scene with 6 inches of vertical beam side below the chamfer, 0.07 inch deep",
            "the chamfer bottom edge is convex instead of a boundary",
            BuildGhostChamferExtended,
            V3(16.0f * s_inch, 36.0f * s_inch, 16.0f * s_inch),
            V3(4.0f * s_inch, 36.0f * s_inch - 0.073f * s_inch, 3.0f * s_inch),
            V3(0.0f, 0.0f, 0.0f),
            false),
        new GhostScene(
            "Rail edge",
            "box pitched 60 degrees across the rail, its face cuts the convex rail edge 7 cm past the x = 0 " +
            "vertex, the real contact is edge on edge and perpendicular to the rail",
            "the edge pair is shallower than the hull face and the hull face normal crosses the rail edge, so " +
            "SAT takes the edge pair. Without that the hull face is admitted at a rail edge vertex and leans 60 " +
            "degrees along the rail.",
            BuildGhostRail,
            V3(0.4f, 0.2f, 0.4f),
            V3(0.1f, 0.77f, -0.15f),
            V3(-15.0f, 0.0f, 60.0f),
            true),
        new GhostScene(
            "Saddle ridge",
            "box resting flat on a ridge, its footprint covers the saddle where the ridge meets a wall, the " +
            "saddle is 4 mm deep and the ridge under the box sags to 2 mm",
            "the deepest points within linear slop span the ridge edge, which admits the up normal. Taking " +
            "only the deepest point picks the saddle vertex, whose cone rejects up, and snaps to the 35 degree " +
            "slope",
            BuildGhostSaddleRidge,
            V3(0.46f, 0.1f, 0.5f),
            V3(-0.44f, 0.096f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
        new GhostScene(
            "Open boundary, snapped neighbors",
            "box rolled 44 degrees over the open edge of the strip, its low edge crosses the boundary 1.6 mm " +
            "up. Its own triangle gives a face contact and the neighbor triangles pick a box side face",
            "the neighbors snap to the strip normal and join the face cluster with points 19 to 21 cm up the " +
            "box side, so the cluster reduction keeps those over the touching point unless the deepest point " +
            "is put back",
            BuildGhostStrip,
            V3(0.145f, 0.225f, 0.155f),
            V3(-0.071f, 0.26f, 0.023f),
            V3(5.0f, -23.0f, 44.0f),
            true),
        new GhostScene(
            "Open boundary, rolled",
            "box rolled 40 degrees over the open edge of the strip, its low edge 4 mm from the boundary. The " +
            "edge axis wins SAT by 0.1 mm but the box bottom face is kept for its points, leaning 12 degrees " +
            "along the boundary edge",
            "the leaning face snaps to the strip normal, whose clip reaches 29 cm up the box face. A boundary " +
            "edge has no neighbor, so the GJK contact at the edge replaces the snapped clip with one point " +
            "and the edge normal",
            BuildGhostStrip,
            V3(0.2f, 0.1f, 0.2f),
            V3(0.0f, 0.184f, 0.25f),
            V3(-15.0f, 0.0f, 40.0f),
            true),
        new GhostScene(
            "Rail end",
            "box rolled 30 degrees against the open end of the rail, its corner edge 4 mm from the wall end " +
            "edge, SAT picks a box face whose normal is not perpendicular to that edge",
            "the face normal fails the edge test and snaps to the wall face, whose clip is empty beside the " +
            "rail. A boundary edge has no neighbor to take the contact, so the GJK normal at the edge " +
            "replaces it",
            BuildGhostRail,
            V3(0.2f, 0.2f, 0.2f),
            V3(0.527f, 0.3f, 0.0f),
            V3(0.0f, 0.0f, -30.0f),
            true),
        new GhostScene(
            "Wave, resting cull",
            "box on a wave resting within 1 degree of one triangle 12 mm away, the closest triangles are 7 mm " +
            "away, tilted about 5 degrees and below the lowest box corner along the resting normal",
            "the closest triangles snap to their own faces. The resting cull only drops triangles farther " +
            "than the resting contact, otherwise these drop and the only contact left is 5 mm too far",
            BuildGhostWave,
            V3(0.35f, 0.17f, 0.15f),
            V3(0.532f, 0.198f, -1.175f),
            V3(-3.0f, 77.0f, -6.0f),
            true),
    };

    // Sphere radius in the x extent
    public static readonly GhostScene[] s_sphereGhostScenes =
    {
        new GhostScene(
            "Flat edge",
            "sphere 1 mm deep over the left triangle, 5 cm from the shared edge, the right triangle sees the edge " +
            "and tilts its normal 5.7 degrees",
            "flat edge, the normal leans over the left triangle and a sphere off the face cannot snap, so the " +
            "right triangle drops it",
            BuildGhostFlat,
            V3(0.5f, 0.5f, 0.5f),
            V3(0.0f, 0.499f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
        new GhostScene(
            "Flat vertex",
            "sphere 1 mm deep, 5 cm from the fan center inside one wedge, the other triangles see the center vertex " +
            "or a spoke and tilt their normals 5.7 degrees",
            "flat vertex and edges, the normal is not the face normal, so they drop it",
            BuildGhostFan,
            V3(0.5f, 0.5f, 0.5f),
            V3(0.0f, 0.499f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
        new GhostScene(
            "Convex edge",
            "sphere 1 mm deep on the right slope 5 cm below the crest, the left triangle sees the crest edge and " +
            "gives a normal 5.7 degrees past the right slope",
            "convex edge, the normal is outside the edge cone so the left triangle skips and the right one owns " +
            "the contact",
            BuildGhostCrest,
            V3(0.5f, 0.5f, 0.5f),
            V3(0.1774f, 1.005f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
        new GhostScene(
            "Concave edge",
            "sphere 1 mm deep on the floor 10 cm from a 10 degree ramp, the ramp triangle sees the crease edge 9 mm " +
            "away and tilts its normal 11.3 degrees away from the ramp",
            "concave edge, the normal is neither face normal so it snaps, and a sphere off the face cannot snap, so " +
            "the ramp triangle drops it",
            BuildGhostRamp,
            V3(0.5f, 0.5f, 0.5f),
            V3(0.1f, 0.499f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
        new GhostScene(
            "Saddle vertex",
            "none, sphere 1 mm deep on the hub. The spokes alternate 8 degree ridges and 32 degree gullies, so " +
            "every fan triangle has a concave edge, yet the hub is the closest point",
            "the edge tests of every triangle reject the vertical normal across its gully. The normal is in the hub " +
            "fan cone, so every triangle keeps it",
            BuildGhostSaddle,
            V3(0.5f, 0.5f, 0.5f),
            V3(0.0f, 1.4363f, 0.0f),
            V3(0.0f, 0.0f, 0.0f),
            true),
    };
}

public unsafe class HullGhostManifold : GhostManifold
{
    public HullGhostManifold(SampleContext context) : base(context)
    {
        // Native memory: the box hull data is read past its base by the collide functions
        m_box = (b3BoxHull*)NativeMemory.AllocZeroed((nuint)sizeof(b3BoxHull));
        *m_box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        SetScenes(s_hullGhostScenes, s_hullGhostScenes.Length);
    }

    public override void Dispose()
    {
        NativeMemory.Free(m_box);
        m_box = null;
        base.Dispose();
    }

    public override void CreateShape(in GhostScene scene)
    {
        *m_box = b3MakeBoxHull(scene.extents.x, scene.extents.y, scene.extents.z);
    }

    public override int CollideMesh(b3Manifold* manifolds, int capacity, in b3Mesh mesh, b3Transform transformBtoA, bool speculative,
                                    bool handleGhosts)
    {
        return b3CollideMeshAndHull(manifolds, capacity, in mesh, in m_box->_base, transformBtoA, speculative, handleGhosts);
    }

    public override void CollideTriangle(b3LocalManifold* manifold, int capacity, b3Vec3* triangle, bool speculative)
    {
        b3SATCache cache = default;
        b3CollideTriangleAndHull(manifold, capacity, triangle[0], triangle[1], triangle[2], in m_box->_base, &cache, speculative);
    }

    public override void DrawShape(b3WorldTransform transform)
    {
        DrawHull(transform, in m_box->_base, MakeColor(b3_colorGreen));
    }

    public override b3AABB ComputeShapeBounds(b3Transform transform)
    {
        return b3ComputeHullAABB(in m_box->_base, transform);
    }

    public static Sample Create(SampleContext context)
    {
        return new HullGhostManifold(context);
    }

    public b3BoxHull* m_box;
}

public unsafe class SphereGhostManifold : GhostManifold
{
    public SphereGhostManifold(SampleContext context) : base(context)
    {
        m_sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.5f };
        SetScenes(s_sphereGhostScenes, s_sphereGhostScenes.Length);
    }

    public override void CreateShape(in GhostScene scene)
    {
        m_sphere = new b3Sphere { center = b3Vec3_zero, radius = scene.extents.x };
    }

    public override int CollideMesh(b3Manifold* manifolds, int capacity, in b3Mesh mesh, b3Transform transformBtoA, bool speculative,
                                    bool handleGhosts)
    {
        return b3CollideMeshAndSphere(manifolds, capacity, in mesh, in m_sphere, transformBtoA, speculative, handleGhosts);
    }

    public override void CollideTriangle(b3LocalManifold* manifold, int capacity, b3Vec3* triangle, bool speculative)
    {
        b3CollideTriangleAndSphere(manifold, capacity, in *triangle, in m_sphere);
    }

    public override void DrawShape(b3WorldTransform transform)
    {
        DrawWireSphere(transform, in m_sphere, 32, MakeColor(b3_colorGreen));
    }

    public override b3AABB ComputeShapeBounds(b3Transform transform)
    {
        b3Vec3 center = b3TransformPoint(transform, m_sphere.center);
        b3Vec3 extent = V3(m_sphere.radius, m_sphere.radius, m_sphere.radius);
        return AABB(b3Sub(center, extent), b3Add(center, extent));
    }

    public static Sample Create(SampleContext context)
    {
        return new SphereGhostManifold(context);
    }

    public b3Sphere m_sphere;
}

/// Separated poses judged against the union of the triangles, see shared/ghost_oracle.h. Pose N of a scene
// is the pose N the MeshGhostOracle unit test runs, so a failure index from the test replays here.
public unsafe class GhostOracle : Sample
{
    public GhostOracle(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(30.0f, 25.0f, 5.0f, V3(0.0f, 0.2f, 0.0f));
        }

        // The poses are large (the triangle union and two judged results), native memory keeps them off the GC heap
        m_pose = (OraclePose*)NativeMemory.AllocZeroed((nuint)sizeof(OraclePose));
        m_searchPose = (OraclePose*)NativeMemory.AllocZeroed((nuint)sizeof(OraclePose));

        m_scene = (int)e_oracleFlat;
        m_poseIndex = 0;
        m_handleGhosts = true;
        m_mesh = null;
        m_valid = false;
        m_scanned = false;
        m_searching = false;
        m_status = "";
        LoadScene((int)e_oracleFlat);
    }

    public override void Dispose()
    {
        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
            m_mesh = null;
        }

        NativeMemory.Free(m_pose);
        NativeMemory.Free(m_searchPose);
        m_pose = null;
        m_searchPose = null;
        base.Dispose();
    }

    public void LoadScene(int scene)
    {
        if (m_mesh != null)
        {
            b3DestroyMesh(m_mesh);
        }

        m_scene = scene;
        m_mesh = CreateOracleMesh((OracleScene)scene);
        m_scanned = false;
        m_searching = false;
        Evaluate();
    }

    public void Evaluate()
    {
        m_valid = EvaluateOraclePose(ref *m_pose, m_mesh, (OracleScene)m_scene, m_poseIndex);
    }

    public ref OracleResult Shown()
    {
        return ref m_handleGhosts ? ref m_pose->handled : ref m_pose->raw;
    }

    public void StartSearch(bool ghost)
    {
        m_searching = true;
        m_searchGhost = ghost;
        m_searchStart = m_poseIndex;
        m_searchIndex = m_poseIndex + 1;
    }

    // A pose costs up to 21 GJK sweeps of the mesh and most searches find nothing, so the search takes
    // a time slice per frame
    public void UpdateSearch()
    {
        ulong ticks = b3GetTicks();
        int end = m_searchStart + m_searchCount;
        while (m_searchIndex <= end && b3GetMilliseconds(ticks) < 8.0f)
        {
            int index = m_searchIndex;
            m_searchIndex += 1;

            if (EvaluateOraclePose(ref *m_searchPose, m_mesh, (OracleScene)m_scene, index) == false)
            {
                continue;
            }

            ref OracleResult result = ref m_handleGhosts ? ref m_searchPose->handled : ref m_searchPose->raw;
            bool found = m_searchGhost ? result.ghostCount > 0 : IsOracleCullingMiss(in *m_searchPose);
            if (found)
            {
                *m_pose = *m_searchPose;
                m_poseIndex = index;
                m_valid = true;
                m_searching = false;
                m_status = CFormat.Format("found pose %d", index);
                return;
            }
        }

        if (m_searchIndex > end)
        {
            m_searching = false;
            m_status = CFormat.Format("none in poses %d to %d", m_searchStart + 1, end);
        }
        else
        {
            m_status = CFormat.Format("searching poses %d to %d, at %d", m_searchStart + 1, end, m_searchIndex);
        }
    }

    public void CancelSearch()
    {
        m_searching = false;
        m_status = "";
    }

    public override void Step()
    {
        if (m_searching)
        {
            UpdateSearch();
        }
    }

    public override bool FocusBounds(out b3AABB bounds)
    {
        if (m_valid == false)
        {
            bounds = default;
            return false;
        }

        bounds = b3ComputeHullAABB(in m_pose->box._base, m_pose->transform);
        return true;
    }

    public override void Render()
    {
        ref OracleResult result = ref Shown();
        ref OracleReference reference = ref m_pose->reference;

        DrawTextLine("%s, pose %d, ghost handling %s", g_oracleSceneNames[m_scene], m_poseIndex, m_handleGhosts ? "on" : "off");
        if (m_valid == false)
        {
            DrawTextLine("no separated pose at this index");
        }
        else
        {
            DrawTextLine("distance %.2f mm", 1000.0f * reference.distance);
            DrawTextLine("ghost manifolds %d", result.ghostCount);
            if (result.missed)
            {
                bool cullingMiss = m_handleGhosts && IsOracleCullingMiss(in *m_pose);
                DrawTextLine("closest pair missed%s", cullingMiss ? ", by ghost handling" : "");
            }
        }

        if (m_scanned)
        {
            DrawTextLine("scan of %d poses: %d separated, ghost poses %d unhandled and %d handled, %d misses by handling",
                         ORACLE_SCAN_POSES, m_scan.validCount, m_scan.rawGhostPoses, m_scan.ghostPoses, m_scan.missedPoses);
        }

        if (m_status.Length != 0)
        {
            DrawTextLine("%s", m_status);
        }

        b3Vec3* vertices = b3GetMeshVertices(m_mesh);
        b3MeshTriangle* triangles = b3GetMeshTriangles(m_mesh);
        b3Vec3* corners = stackalloc b3Vec3[3];
        for (int i = 0; i < m_mesh->triangleCount; ++i)
        {
            b3Vec3 a = vertices[triangles[i].index1];
            b3Vec3 b = vertices[triangles[i].index2];
            b3Vec3 c = vertices[triangles[i].index3];
            DrawTriangle(b3WorldTransform_identity, a, b, c, MakeColor(b3_colorDarkSlateGray));

            corners[0] = a;
            corners[1] = b;
            corners[2] = c;
            for (int k = 0; k < 3; ++k)
            {
                DrawLine(b3OffsetPos(b3Pos_zero, corners[k]), b3OffsetPos(b3Pos_zero, corners[k < 2 ? k + 1 : 0]),
                         MakeColor(b3_colorGray));
            }
        }

        DrawAxes(b3WorldTransform_identity, 0.25f);

        if (m_valid == false)
        {
            return;
        }

        b3WorldTransform transform = T(b3OffsetPos(b3Pos_zero, m_pose->transform.p), m_pose->transform.q);
        DrawHull(transform, in m_pose->box._base, MakeColor(b3_colorGreen));

        float speculativeDistance = B3_SPECULATIVE_DISTANCE;
        for (int i = 0; i < reference.pairCount; ++i)
        {
            ref OraclePair pair = ref reference.pairs[i];
            if (pair.distance > speculativeDistance)
            {
                continue;
            }

            b3Pos meshPoint = b3OffsetPos(b3Pos_zero, pair.meshPoint);
            b3Pos hullPoint = b3OffsetPos(b3Pos_zero, pair.hullPoint);
            if (pair.owned)
            {
                DrawLineEx(meshPoint, hullPoint, MakeColor(m_ownedColor), 3.0f, OVERLAY_THICKNESS_PIXELS, OVERLAY_OCCLUSION_DIM);
                DrawPoint(meshPoint, 8.0f, MakeColor(m_ownedColor));
            }
            else
            {
                DrawLine(meshPoint, hullPoint, MakeColor(m_dominatedColor));
            }
        }

        DrawPoint(b3OffsetPos(b3Pos_zero, reference.closestMeshPoint), 12.0f, MakeColor(b3_colorWhite));

        float length = 0.15f * b3GetLengthUnitsPerMeter();
        for (int i = 0; i < result.pointCount; ++i)
        {
            ref OraclePoint point = ref result.points[i];
            b3Pos origin = b3OffsetPos(b3Pos_zero, point.meshPoint);
            Vec4 color = MakeColor(m_verdictColors[(int)point.verdict]);
            DrawArrow(origin, b3OffsetPos(origin, b3MulSV(length, point.normal)), color);
            DrawPoint(origin, 8.0f, color);
            DrawString3D(origin, color, CFormat.Format("  t%d %.1f mm", point.triangleIndex, 1000.0f * point.separation));
        }
    }

    public override bool HasSolverControls()
    {
        return false;
    }

    public override bool HasProfile()
    {
        return false;
    }

    public static void Legend(b3HexColor hexColor, string label)
    {
        Vec4 color = MakeColor(hexColor);
        UI.TextColored(MakeVec4(color.x, color.y, color.z, 1.0f), "%s", label);
    }

    public override bool DrawControls()
    {
        UI.PushItemWidth(160.0f);
        int scene = m_scene;
        if (UI.Combo("Scene", ref scene, g_oracleSceneNames, (int)e_oracleSceneCount))
        {
            m_status = "";
            LoadScene(scene);
        }

        if (UI.InputInt("Pose", ref m_poseIndex))
        {
            m_poseIndex = b3MaxInt(m_poseIndex, 0);
            CancelSearch();
            Evaluate();
        }
        UI.PopItemWidth();

        // The search judges the shown result, so it does not survive a switch
        if (UI.Checkbox("Ghost Handling", ref m_handleGhosts))
        {
            CancelSearch();
        }

        if (m_searching)
        {
            if (UI.Button("Cancel Search"))
            {
                CancelSearch();
            }
        }
        else
        {
            if (UI.Button("Next Ghost"))
            {
                StartSearch(true);
            }
            UI.SameLine();
            if (UI.Button("Next Miss"))
            {
                StartSearch(false);
            }
        }

        if (UI.Button("Scan"))
        {
            m_scan = ScanGhostOracle(m_mesh, (OracleScene)m_scene, ORACLE_SCAN_POSES);
            m_scanned = true;
        }
        UI.SameLine();
        if (UI.Button("Frame"))
        {
            SampleHost.FrameSelection(m_context);
        }

        Legend(m_ownedColor, "union contact");
        UI.SameLine();
        Legend(m_dominatedColor, "dominated pair");
        Legend(m_verdictColors[(int)e_oracleFace], "face");
        UI.SameLine();
        Legend(m_verdictColors[(int)e_oracleFeature], "edge or vertex");
        UI.SameLine();
        Legend(m_verdictColors[(int)e_oracleShared], "shared");
        UI.SameLine();
        Legend(m_verdictColors[(int)e_oracleGhost], "ghost");
        return true;
    }

    public static Sample Create(SampleContext context)
    {
        return new GhostOracle(context);
    }

    public const int m_searchCount = 5000;
    public const b3HexColor m_ownedColor = b3_colorLimeGreen;
    public const b3HexColor m_dominatedColor = b3_colorDimGray;

    // Indexed by OracleVerdict
    public static readonly b3HexColor[] m_verdictColors = { b3_colorDodgerBlue, b3_colorCyan, b3_colorSilver, b3_colorRed };

    public b3MeshData* m_mesh;
    public int m_scene;
    public int m_poseIndex;
    public bool m_handleGhosts;
    public bool m_valid;
    public OraclePose* m_pose;

    public bool m_scanned;
    public OracleScan m_scan;

    public bool m_searching;
    public bool m_searchGhost;
    public int m_searchStart;
    public int m_searchIndex;
    public OraclePose* m_searchPose;
    public string m_status;
}

static class SampleManifoldRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Manifold", "Sphere vs Sphere", SphereAndSphere.Create);
        SampleRegistry.RegisterSample("Manifold", "Capsule vs Sphere", CapsuleAndSphere.Create);
        SampleRegistry.RegisterSample("Manifold", "Hull vs Sphere", HullAndSphere.Create);
        SampleRegistry.RegisterSample("Manifold", "Triangle vs Sphere", TriangleAndSphere.Create);
        SampleRegistry.RegisterSample("Manifold", "Capsule vs Capsule", CapsuleAndCapsule.Create);
        SampleRegistry.RegisterSample("Manifold", "Capsule vs Hull", CapsuleAndHull.Create);
        SampleRegistry.RegisterSample("Manifold", "Triangle vs Capsule", TriangleAndCapsule.Create);
        SampleRegistry.RegisterSample("Manifold", "Hull vs Hull", HullAndHull.Create);
        SampleRegistry.RegisterSample("Manifold", "Hull Culling", HullCulling.Create);
        SampleRegistry.RegisterSample("Manifold", "Edge Axis Wedge", EdgeAxisWedge.Create);
        SampleRegistry.RegisterSample("Manifold", "Triangle vs Hull", TriangleAndHull.Create);
        SampleRegistry.RegisterSample("Manifold", "Hull Ghost Manifold", HullGhostManifold.Create);
        SampleRegistry.RegisterSample("Manifold", "Sphere Ghost Manifold", SphereGhostManifold.Create);
        SampleRegistry.RegisterSample("Manifold", "Ghost Oracle", GhostOracle.Create);
    }
#pragma warning restore CA2255
}
