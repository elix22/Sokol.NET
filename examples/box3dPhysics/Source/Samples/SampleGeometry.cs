// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_geometry.cpp
using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Geometry;

public unsafe class BoxHull : Sample
{
    public BoxHull(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 5.0f, b3Pos_zero);
        }

        m_hull = null;

        m_halfWidths = V3(1.0f, 0.5f, 0.25f);
        m_postScale = V3(1.0f, 1.0f, 1.0f);
        m_rotation = V3(0.0f, 0.0f, 0.0f);
        m_transform = b3Transform_identity;

        UpdateRotation();
        CreateHulls(m_halfWidths, m_transform, m_postScale);
    }

    public override void Dispose()
    {
        b3DestroyHull(m_hull);
        m_hull = null;
        base.Dispose();
    }

    void UpdateRotation()
    {
        b3Quat qx = b3MakeQuatFromAxisAngle(b3Vec3_axisX, B3_DEG_TO_RAD * m_rotation.x);
        b3Quat qy = b3MakeQuatFromAxisAngle(b3Vec3_axisY, B3_DEG_TO_RAD * m_rotation.y);
        b3Quat qz = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, B3_DEG_TO_RAD * m_rotation.z);

        m_transform.q = b3MulQuat(qz, b3MulQuat(qy, qx));
    }

    void CreateHulls(b3Vec3 h, b3Transform transform, b3Vec3 postScale)
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }

        b3Vec3 scale = b3SafeScale(postScale);
        b3Vec3* points = stackalloc b3Vec3[8];

        points[0] = scale * b3TransformPoint(transform, V3(h.x, h.y, h.z));
        points[1] = scale * b3TransformPoint(transform, V3(h.x, h.y, -h.z));
        points[2] = scale * b3TransformPoint(transform, V3(h.x, -h.y, h.z));
        points[3] = scale * b3TransformPoint(transform, V3(h.x, -h.y, -h.z));
        points[4] = scale * b3TransformPoint(transform, V3(-h.x, h.y, h.z));
        points[5] = scale * b3TransformPoint(transform, V3(-h.x, h.y, -h.z));
        points[6] = scale * b3TransformPoint(transform, V3(-h.x, -h.y, h.z));
        points[7] = scale * b3TransformPoint(transform, V3(-h.x, -h.y, -h.z));

        m_hull = b3CreateHull(in points[0], 8, 8);
        m_box = b3MakeScaledBoxHull(h, transform, postScale);
    }

    public override bool HasSolverControls() => false;

    // C: ImGui::SliderFloat3( "h", &v.x, ... ) edits three floats on one row. The UI facade has no SliderFloat3,
    // so each vector is three sliders labelled "<name>.x/.y/.z" that report a change like SliderFloat3 does.
    static bool SliderFloat3(string label, ref b3Vec3 v, float min, float max, string format)
    {
        bool changed = false;
        changed |= UI.SliderFloat(label + ".x", ref v.x, min, max, format);
        changed |= UI.SliderFloat(label + ".y", ref v.y, min, max, format);
        changed |= UI.SliderFloat(label + ".z", ref v.z, min, max, format);
        return changed;
    }

    public override bool DrawControls()
    {
        float fontSize = UI.GetFontSize();
        UI.PushItemWidth(10.0f * fontSize);

        if (SliderFloat3("h", ref m_halfWidths, 0.1f, 2.0f, "%.1f"))
        {
            CreateHulls(m_halfWidths, m_transform, m_postScale);
        }

        if (SliderFloat3("c", ref m_transform.p, -2.0f, 2.0f, "%.1f"))
        {
            CreateHulls(m_halfWidths, m_transform, m_postScale);
        }

        if (SliderFloat3("r", ref m_rotation, -180.0f, 180.0f, "%.0f"))
        {
            UpdateRotation();
            CreateHulls(m_halfWidths, m_transform, m_postScale);
        }

        if (SliderFloat3("s", ref m_postScale, -2.0f, 2.0f, "%.1f"))
        {
            CreateHulls(m_halfWidths, m_transform, m_postScale);
        }

        if (UI.Button("Refresh"))
        {
            CreateHulls(m_halfWidths, m_transform, m_postScale);
        }

        UI.PopItemWidth();

        return true;
    }

    public override void Render()
    {
        // Thin scales make hull creation fail
        if (m_hull != null)
        {
            DrawHull(b3WorldTransform_identity, in *m_hull, MakeColor(b3_colorYellow));
        }

        DrawHull(b3WorldTransform_identity, in m_box._base, MakeColor(b3_colorCyan));

        DrawAxes(b3WorldTransform_identity, 1.0f);

        base.Render();
    }

    b3Vec3 m_halfWidths;
    b3Vec3 m_rotation;
    b3Transform m_transform;
    b3Vec3 m_postScale;
    b3BoxHull m_box;
    b3HullData* m_hull;
}

public unsafe class Hull : Sample
{
    // C initializes b3Vec3 from double literals, so each value is rounded double -> float exactly like the C.
    static b3Vec3 D(double x, double y, double z) => V3((float)x, (float)y, (float)z);

    public Hull(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 5.0f, b3Pos_zero);
        }

        m_hull = null;

        // this fails because it generates too many edges
        b3Vec3[] points = {
            D( -3.9866004, 75.4595108, 28.3783073 ),   D( -13.1079493, 73.080368, 28.296587 ),
            D( -18.6611958, 72.0040894, 16.9292431 ),  D( 4.82537603, 79.2908554, 22.2369995 ),
            D( -12.7315464, 79.2187576, 2.94275379 ),  D( -21.806488, 78.7758865, 0.985544085 ),
            D( -27.7619209, 73.3481522, 11.9647141 ),  D( -22.3994541, 72.2203826, 21.4116211 ),
            D( -25.3797474, 76.7417755, 27.9124985 ),  D( -22.7552319, 77.0559006, 29.4733639 ),
            D( -6.81736374, 78.3484726, 36.8649979 ),  D( 3.62397718, 85.5270843, 29.2077713 ),
            D( 7.90363788, 84.121231, 18.2612896 ),    D( -12.3809223, 84.5280533, -0.43230924 ),
            D( 5.83599472, 95.2908325, 4.4423275 ),    D( -22.5541401, 89.9094467, -4.87791252 ),
            D( -43.9060402, 78.5287094, 1.32877088 ),  D( -42.6015129, 76.7829742, 7.67437983 ),
            D( -25.735527, 78.1218796, 27.908411 ),    D( -23.5183544, 77.6326675, 29.1178799 ),
            D( 2.0977366, 100.430191, 34.3929482 ),    D( 1.09743047, 103.952553, 35.5656395 ),
            D( 8.50175952, 96.0529861, 8.73674774 ),   D( 2.52570295, 103.303696, 32.2314339 ),
            D( -20.099781, 89.4923248, -4.15468454 ),  D( 2.8092947, 123.516098, -1.12693477 ),
            D( -43.9318161, 79.1106186, 1.39006138 ),  D( -23.358511, 90.9599686, -4.25683546 ),
            D( 2.10804915, 123.603645, -1.38435471 ),  D( -44.1329117, 78.7192383, 1.54941654 ),
            D( -42.4365158, 77.725357, 8.14835929 ),   D( -43.204792, 77.5811691, 7.14319515 ),
            D( -44.17416, 78.7810363, 2.50146222 ),    D( -32.8975143, 99.1221771, 7.55588436 ),
            D( -0.624746263, 110.070351, 32.7381058 ), D( 0.00431228895, 109.14341, 33.6411133 ),
            D( -0.58865279, 122.980537, 16.6554794 ),  D( 2.18539238, 124.324593, -0.620266676 ),
            D( -1.02177501, 123.881721, 16.8230057 ),  D( 1.9842999, 124.571777, -0.321986318 ),
            D( 1.86570692, 124.365791, -0.599836588 ), D( -43.591507, 78.1373291, 6.1135149 ),
            D( -43.8235397, 79.2239074, 3.48619604 ),  D( -43.591507, 78.50811, 5.54555655 ),
            D( 1.21086729, 124.49453, 1.07543683 ),    D( -1.86223853, 124.195847, 15.6257992 ),
            D( -1.46520972, 124.355492, 16.9864483 ),  D( 1.654302, 124.612976, 0.621887207 ),
        };

        // C: static_assert( sizeof( points ) / sizeof( points[0] ) < m_capacity, "bad" )
        B3_ASSERT(points.Length < m_capacity);

        m_count = points.Length;
        for (int i = 0; i < m_count; ++i)
        {
            m_points[i] = 0.01f * points[i];
        }

        // This shift shouldn't be necessary but I'm doing it so the hull
        // appears on the screen.
        // for ( int i = 0; i < m_count; ++i )
        //{
        //	m_points[i] -= m_points[0];
        //	m_points[i] *= 0.01f;
        //}

        m_hull = b3CreateHull(in m_points[0], m_count, 16);
    }

    public override void Dispose()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }
        base.Dispose();
    }

    public override void Render()
    {
        if (m_hull != null)
        {
            DrawHull(b3WorldTransform_identity, in *m_hull, MakeColor(b3_colorYellow));
        }

        DrawAxes(b3WorldTransform_identity, 1.0f);

        base.Render();
    }

    const int m_capacity = 64;
    b3HullData* m_hull;
    readonly b3Vec3[] m_points = new b3Vec3[m_capacity];
    int m_count;
}

public unsafe class HullReduction : Sample
{
    public enum Type
    {
        e_box,
        e_sphere,
    }

    public HullReduction(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 5.0f, b3Pos_zero);
        }

        m_hull = null;

        m_type = Type.e_sphere;
        m_count = 16;
        GeneratePoints();
        GenerateHull();
    }

    void GeneratePoints()
    {
        g_randomSeed = 42;

        if (m_type == Type.e_box)
        {
            b3Vec3 lower = V3(-2.0f, -2.0f, -2.0f);
            b3Vec3 upper = V3(2.0f, 2.0f, 2.0f);
            b3AABB box = AABB(V3(-1.0f, -1.0f, -1.0f), V3(1.0f, 1.0f, 1.0f));
            float a = 0.001f;
            b3AABB noise = AABB(V3(-a, -a, -a), V3(a, a, a));

            for (int i = 0; i < m_capacity; ++i)
            {
                b3Vec3 p = RandomVec3(lower, upper);
                p = b3Clamp(p, box.lowerBound, box.upperBound);
                b3Vec3 f = RandomVec3(noise.lowerBound, noise.upperBound);
                m_points[i] = b3Add(p, f);
            }
        }
        else
        {
            for (int i = 0; i < m_capacity; ++i)
            {
                m_points[i] = RandomUnitVector();
            }
        }
    }

    void GenerateHull()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
        }

        m_hull = b3CreateHull(in m_points[0], m_capacity, m_count);
    }

    public override void Dispose()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }
        base.Dispose();
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        if (UI.RadioButton("Box", m_type == Type.e_box))
        {
            m_type = Type.e_box;
            GeneratePoints();
            GenerateHull();
        }

        if (UI.RadioButton("Sphere", m_type == Type.e_sphere))
        {
            m_type = Type.e_sphere;
            GeneratePoints();
            GenerateHull();
        }

        if (UI.SliderInt("count", ref m_count, 4, m_capacity))
        {
            GenerateHull();
        }

        return true;
    }

    public override void Render()
    {
        if (m_hull != null)
        {
            DrawHull(b3WorldTransform_identity, in *m_hull, MakeColor(b3_colorYellow));

            DrawTextLine("v/f/e = %d/%d/%d", m_hull->vertexCount, m_hull->faceCount, m_hull->edgeCount / 2);
        }

        DrawAxes(b3WorldTransform_identity, 1.0f);

        base.Render();
    }

    const int m_capacity = 128;
    Type m_type;
    b3HullData* m_hull;
    readonly b3Vec3[] m_points = new b3Vec3[m_capacity];
    int m_count;
}

public unsafe class HullTransform : Sample
{
    public HullTransform(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 5.0f, b3Pos_zero);
        }

        m_original = b3CreateCylinder(1.0f, 0.5f, 0.0f, 9);
        m_box = b3MakeBoxHull(0.5f, 0.5f, 0.5f);
        // m_original = &m_box.base;
        m_scale = V3(1.0f, 1.0f, 1.0f);
        m_angles = b3Vec3_zero;
        m_offset = b3Vec3_zero;
        m_hull = b3CloneAndTransformHull(in *m_original, b3Transform_identity, m_scale);
    }

    public override void Dispose()
    {
        // C: if ( m_original != &m_box.base ). m_original always comes from b3CreateCylinder here (the
        // &m_box.base alternative is commented out above), so it is always owned and destroyed.
        if (m_original != null)
        {
            b3DestroyHull(m_original);
            m_original = null;
        }

        b3DestroyHull(m_hull);
        m_hull = null;
        base.Dispose();
    }

    void UpdateHull()
    {
        b3DestroyHull(m_hull);

        b3Quat qx = b3MakeQuatFromAxisAngle(b3Vec3_axisX, m_angles.x * B3_PI / 180.0f);
        b3Quat qy = b3MakeQuatFromAxisAngle(b3Vec3_axisY, m_angles.y * B3_PI / 180.0f);
        b3Quat qz = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, m_angles.z * B3_PI / 180.0f);
        b3Quat q = b3MulQuat(qz, b3MulQuat(qy, qx));

        m_hull = b3CloneAndTransformHull(in *m_original, T(m_offset, q), m_scale);
    }

    public override void Render()
    {
        b3Transform transform1 = T(V3(-2.0f, 0.0f, 0.0f), b3Quat_identity);
        b3Transform transform2 = T(V3(2.0f, 0.0f, 0.0f), b3Quat_identity);

        DrawHull(b3MakeWorldTransform(transform1), in *m_original, MakeColor(b3_colorGreen));
        DrawHull(b3MakeWorldTransform(transform2), in *m_hull, MakeColor(b3_colorYellow));
        DrawAxes(b3WorldTransform_identity, 1.0f);

        DrawTextLine("hull 1: area = %g, volume = %g, radius = %g", m_original->surfaceArea, m_original->volume,
                     m_original->innerRadius);
        DrawTextLine("hull 2: area = %g, volume = %g, radius = %g", m_hull->surfaceArea, m_hull->volume, m_hull->innerRadius);

        base.Render();
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        if (UI.SliderFloat("sx", ref m_scale.x, -2.0f, 2.0f, "%.1f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("sy", ref m_scale.y, -2.0f, 2.0f, "%.1f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("sz", ref m_scale.z, -2.0f, 2.0f, "%.1f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("rx", ref m_angles.x, -180.0f, 180.0f, "%.0f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("ry", ref m_angles.y, -180.0f, 180.0f, "%.0f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("rz", ref m_angles.z, -180.0f, 180.0f, "%.0f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("px", ref m_offset.x, -1.0f, 1.0f, "%.1f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("py", ref m_offset.y, -1.0f, 1.0f, "%.1f"))
        {
            UpdateHull();
        }

        if (UI.SliderFloat("pz", ref m_offset.z, -1.0f, 1.0f, "%.1f"))
        {
            UpdateHull();
        }

        return true;
    }

    b3BoxHull m_box;
    b3HullData* m_original;
    b3HullData* m_hull;
    b3Vec3 m_angles;
    b3Vec3 m_scale;
    b3Vec3 m_offset;
}

public unsafe class CapsuleMass : Sample
{
    public CapsuleMass(SampleContext context) : base(context)
    {
        if (m_context.restart == false)
        {
            m_camera.SetView(0.0f, 15.0f, 5.0f, b3Pos_zero);
        }

        m_radius = 1.0f;
        m_length = 2.0f;
        m_sides = 6;
        m_capsule = new b3Capsule { center1 = V3(-0.5f * m_length, 0.0f, 0.0f), center2 = V3(0.5f * m_length, 0.0f, 0.0f), radius = m_radius };
        m_box = b3MakeBoxHull(m_radius + 0.5f * m_length, m_radius, m_radius);

        m_hull = null;
        CreateCapsuleHull(m_sides);
    }

    public override void Dispose()
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }
        base.Dispose();
    }

    void CreateCapsuleHull(int sides)
    {
        if (m_hull != null)
        {
            b3DestroyHull(m_hull);
            m_hull = null;
        }

        const int N = m_maxSides;
        const int M = 2 * N * N;
        b3Vec3* points = stackalloc b3Vec3[M];

        if (sides > N)
        {
            return;
        }

        int count = 2 * sides * sides;
        float d = B3_PI / (sides - 1.0f);
        float angle1 = -0.5f * B3_PI;
        int index = 0;
        for (int i = 0; i < sides; ++i)
        {
            float s1 = MathF.Sin(angle1);
            float c1 = MathF.Cos(angle1);
            float angle2 = -0.5f * B3_PI;
            for (int j = 0; j < sides; ++j)
            {
                points[index].x = 1.0f + m_radius * c1;
                points[index].y = m_radius * s1 * MathF.Cos(angle2);
                points[index].z = m_radius * s1 * MathF.Sin(angle2);
                angle2 += d;
                index += 1;
            }

            angle1 += d;
        }

        angle1 = 0.5f * B3_PI;
        for (int i = 0; i < sides; ++i)
        {
            float s1 = MathF.Sin(angle1);
            float c1 = MathF.Cos(angle1);
            float angle2 = -0.5f * B3_PI;
            for (int j = 0; j < sides; ++j)
            {
                points[index].x = -1.0f + m_radius * c1;
                points[index].y = m_radius * s1 * MathF.Cos(angle2);
                points[index].z = m_radius * s1 * MathF.Sin(angle2);
                angle2 += d;
                index += 1;
            }

            angle1 += d;
        }

        B3_ASSERT(index == count);

        m_hull = b3CreateHull(in points[0], count, count);
    }

    public override void Render()
    {
        DrawSolidCapsule(b3WorldTransform_identity, m_capsule, MakeColorAlpha(b3_colorAqua, 0.8f));
        DrawHull(b3WorldTransform_identity, in m_box._base, MakeColor(b3_colorBlueViolet));

        if (m_hull != null)
        {
            DrawHull(b3WorldTransform_identity, in *m_hull, MakeColor(b3_colorYellow));
        }

        DrawAxes(b3WorldTransform_identity, 1.0f);

        if (m_hull != null)
        {
            b3MassData lowerMassData = b3ComputeHullMass(in *m_hull, 1.0f);
            b3MassData massData = b3ComputeCapsuleMass(in m_capsule, 1.0f);
            b3MassData upperMassData = b3ComputeHullMass(in m_box._base, 1.0f);

            DrawTextLine("mass hull:    %g", lowerMassData.mass);
            DrawTextLine("mass capsule: %g", massData.mass);
            DrawTextLine("mass box:     %g", upperMassData.mass);
            m_textLine += m_textIncrement;
            DrawTextLine("Ixx hull:    %g", lowerMassData.inertia.cx.x);
            DrawTextLine("Ixx capsule: %g", massData.inertia.cx.x);
            DrawTextLine("Ixx box:     %g", upperMassData.inertia.cx.x);
            m_textLine += m_textIncrement;
            DrawTextLine("Iyy hull:    %g", lowerMassData.inertia.cy.y);
            DrawTextLine("Iyy capsule: %g", massData.inertia.cy.y);
            DrawTextLine("Iyy box:     %g", upperMassData.inertia.cy.y);
            m_textLine += m_textIncrement;
            DrawTextLine("Izz hull:    %g", lowerMassData.inertia.cz.z);
            DrawTextLine("Izz capsule: %g", massData.inertia.cz.z);
            DrawTextLine("Izz box:     %g", upperMassData.inertia.cz.z);
        }

        base.Render();
    }

    public override bool HasSolverControls() => false;

    public override bool DrawControls()
    {
        if (UI.SliderInt("sides", ref m_sides, 3, m_maxSides))
        {
            CreateCapsuleHull(m_sides);
        }

        return true;
    }

    // Limited by edge count
    const int m_maxSides = 6;
    b3Capsule m_capsule;
    b3BoxHull m_box;
    b3HullData* m_hull;
    float m_radius;
    float m_length;
    int m_sides;
}

static class SampleGeometryRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Geometry", "Box Hull", c => new BoxHull(c));
        SampleRegistry.RegisterSample("Geometry", "Hull", c => new Hull(c));
        SampleRegistry.RegisterSample("Geometry", "Hull Reduction", c => new HullReduction(c));
        SampleRegistry.RegisterSample("Geometry", "Hull Transform", c => new HullTransform(c));
        SampleRegistry.RegisterSample("Geometry", "Capsule Mass", c => new CapsuleMass(c));
    }
#pragma warning restore CA2255
}
