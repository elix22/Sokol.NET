// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/host/camera.cpp (Box3D samples). Orbit / fly camera with reverse-Z projection.
// Touch (phones/tablets) is added by the host on top of these same accumulators: one finger orbits,
// two fingers pan and pinch to zoom.

namespace Box3DSamples;

public struct PickRay
{
    public b3Pos origin;
    public b3Vec3 translation;
}

public unsafe class Camera
{
    const float HALF_PI = B3_PI * 0.5f;
    const float DEG_TO_RAD = B3_PI / 180.0f;
    const float ORBIT_SENS = 0.005f;       // radians per pixel
    const float FLY_LOOK_SENS = 0.005f;    // radians per pixel
    const float PAN_SENS = 0.005f;         // meters per pixel per meter of radius
    const float RADIAL_ZOOM_SENS = 0.02f;  // meters per pixel (alt+right-drag)
    const float ZOOM_STEP = 0.9f;          // multiplier per scroll tick
    const float MIN_DIST = 0.1f;
    const float MIN_SPEED = 0.06f;
    const float MAX_SPEED = 30000.0f;
    const float PITCH_LIM = HALF_PI - 0.01f;
    const float THIRD_PERSON_MIN_RADIUS = 0.25f;

    public const float kViewDistance = 1000.0f;

    public b3Pos m_pivot;   // look-at point, display space (meters)
    public float m_yaw;     // radians, around Y
    public float m_pitch;   // radians, around camera-frame X
    public float m_radius;  // meters from pivot
    public float m_fov;     // radians, vertical
    public float m_near;
    public float m_far;
    public float m_drawDistance;
    public float m_speed;
    public int m_width;
    public int m_height;
    public bool m_thirdPerson;

    public b3Vec3 m_position;
    public b3Pos m_worldEye;
    public b3Vec3 m_right;
    public b3Vec3 m_up;
    public b3Vec3 m_forward;

    public Mat4 m_view;
    public Mat4 m_viewInv;
    public Mat4 m_proj;
    public Mat4 m_projInv;
    public Mat4 m_renderXform;
    public Mat4 m_renderXformInv;
    public float m_lengthUnitsPerMeter;
    public bool m_zUp;

    public float m_orbitDX, m_orbitDY;   // alt+left-drag, or right-drag (fly look), or one-finger drag
    public float m_panDX, m_panDY;       // alt+middle-drag, or two-finger drag
    public float m_radialZoomDY;         // alt+right-drag, Y component
    public float m_scrollAccum;          // bare scroll: orbit zoom
    public float m_speedScrollAccum;     // scroll while right held (no alt): tune speed
    public float m_pinchScale = 1.0f;    // two-finger pinch: radius multiplier this frame
    bool m_leftDown, m_rightDown, m_middleDown, m_altDown;
    bool m_wDown, m_aDown, m_sDown, m_dDown, m_qDown, m_eDown;

    public Camera()
    {
        m_pivot = V3(0, 0, 0);
        m_yaw = 35.0f * DEG_TO_RAD;
        m_pitch = -25.0f * DEG_TO_RAD;
        m_radius = 25.0f;
        m_fov = 60.0f * DEG_TO_RAD;
        m_near = 0.1f;
        m_far = kViewDistance;
        m_drawDistance = kViewDistance;
        m_speed = 10.0f;
        m_right = V3(1, 0, 0);
        m_up = V3(0, 1, 0);
        m_forward = V3(0, 0, 1);
        m_view = MakeIdentity();
        m_viewInv = MakeIdentity();
        m_proj = MakeIdentity();
        m_projInv = MakeIdentity();
        m_renderXform = MakeIdentity();
        m_renderXformInv = MakeIdentity();
        m_lengthUnitsPerMeter = 1.0f;
        RebuildBasisAndView();
        RebuildProj(1.0f);
    }

    public Mat4 View() => m_view;
    public Mat4 ViewInverse() => m_viewInv;
    public Mat4 Proj() => m_proj;
    public Mat4 ProjInverse() => m_projInv;
    public b3Vec3 Position() => m_position;
    public b3Vec3 GetPosition() => m_position;
    public b3Vec3 GetForward() => m_forward;
    public b3Vec3 GetRight() => m_right;
    public b3Vec3 GetUp() => m_up;
    public void SetPivot(b3Pos pivot) => m_pivot = pivot;
    public void SetFov(float fovRadians) => m_fov = fovRadians;
    public void SetClip(float near, float far) { m_near = near; m_far = far; }
    public void SetDrawDistance(float meters) => m_drawDistance = meters;

    public b3Pos DrawOrigin()
    {
        Vec4 e = MulMV4(m_renderXformInv, MakeVec4(m_worldEye.x, m_worldEye.y, m_worldEye.z, 1.0f));
        return V3(e.x, e.y, e.z);
    }

    public b3AABB DrawBounds()
    {
        float h = m_drawDistance * m_lengthUnitsPerMeter;
        b3Vec3 r = V3(h, h, h);
        return b3OffsetAABB(AABB(b3Neg(r), r), DrawOrigin());
    }

    // Reverse-Z RH projection: near/far swapped so ndc.z = 1 at near, 0 at far (compare GREATER, far-clear 0).
    static void ReverseZPerspectiveAndInverse(out Mat4 outProj, out Mat4 outProjInv, float fov, float aspect, float n, float f)
    {
        MakePerspectiveAndInverse(out outProj, out outProjInv, fov, aspect, f, n);
    }

    // Yaw/pitch -> the "+view-Z" direction (pivot -> camera). The looking direction is -ForwardFromAngles.
    static b3Vec3 ForwardFromAngles(float yaw, float pitch)
    {
        float cp = MathF.Cos(pitch);
        return V3(MathF.Sin(yaw) * cp, MathF.Sin(pitch), MathF.Cos(yaw) * cp);
    }

    void RebuildBasisAndView()
    {
        b3Vec3 forward = ForwardFromAngles(m_yaw, m_pitch);
        b3Vec3 worldUp = V3(0.0f, 1.0f, 0.0f);
        b3Vec3 upUnnorm = b3Sub(worldUp, b3MulSV(b3Dot(worldUp, forward), forward));
        b3Vec3 up = b3Normalize(upUnnorm);
        b3Vec3 right = b3Normalize(b3Cross(up, forward));

        // The eye is the draw origin; the view carries no translation and stays exact far from the origin.
        m_worldEye = b3OffsetPos(m_pivot, b3MulSV(m_radius, forward));
        m_position = b3Vec3_zero;
        m_right = right;
        m_up = up;
        m_forward = forward;

        MakeViewAndInverse(out Mat4 viewBasis, out Mat4 viewBasisInv, right, up, forward, m_position);
        m_view = MulMM4(viewBasis, m_renderXform);
        m_viewInv = MulMM4(m_renderXformInv, viewBasisInv);
    }

    public void RebuildProj(float aspect)
    {
        if (aspect <= 0.0f) aspect = 1.0f;
        ReverseZPerspectiveAndInverse(out m_proj, out m_projInv, m_fov, aspect, m_near, m_far);
    }

    public void SetRenderTransform(float lengthUnitsPerMeter, bool zUp)
    {
        m_lengthUnitsPerMeter = lengthUnitsPerMeter > 0.0f ? lengthUnitsPerMeter : 1.0f;
        m_zUp = zUp;

        float s = 1.0f / m_lengthUnitsPerMeter;
        float u = m_lengthUnitsPerMeter;

        if (zUp)
        {
            // S = s * Rx(-90): sim (x,y,z) -> display (x, z, -y), so sim +Z is view up.
            m_renderXform = M4(MakeVec4(s, 0, 0, 0), MakeVec4(0, 0, -s, 0), MakeVec4(0, s, 0, 0), MakeVec4(0, 0, 0, 1));
            m_renderXformInv = M4(MakeVec4(u, 0, 0, 0), MakeVec4(0, 0, u, 0), MakeVec4(0, -u, 0, 0), MakeVec4(0, 0, 0, 1));
        }
        else
        {
            m_renderXform = M4(MakeVec4(s, 0, 0, 0), MakeVec4(0, s, 0, 0), MakeVec4(0, 0, s, 0), MakeVec4(0, 0, 0, 1));
            m_renderXformInv = M4(MakeVec4(u, 0, 0, 0), MakeVec4(0, u, 0, 0), MakeVec4(0, 0, u, 0), MakeVec4(0, 0, 0, 1));
        }

        RebuildBasisAndView();
    }

    static Mat4 M4(Vec4 cx, Vec4 cy, Vec4 cz, Vec4 cw) => new Mat4 { cx = cx, cy = cy, cz = cz, cw = cw };

    static b3AABB TransformAABBToDisplay(in Mat4 s, b3AABB a)
    {
        Vec4 lo = MulMV4(s, MakeVec4(a.lowerBound.x, a.lowerBound.y, a.lowerBound.z, 1.0f));
        Vec4 hi = MulMV4(s, MakeVec4(a.upperBound.x, a.upperBound.y, a.upperBound.z, 1.0f));
        b3AABB result;
        result.lowerBound = V3(MathF.Min(lo.x, hi.x), MathF.Min(lo.y, hi.y), MathF.Min(lo.z, hi.z));
        result.upperBound = V3(MathF.Max(lo.x, hi.x), MathF.Max(lo.y, hi.y), MathF.Max(lo.z, hi.z));
        return result;
    }

    public void Frame(b3AABB aabb, float aspect, float padding)
    {
        if (!b3IsValidAABB(aabb)) return;

        aabb = TransformAABBToDisplay(m_renderXform, aabb);
        b3Vec3 center = b3AABB_Center(aabb);
        b3Vec3 ext = b3AABB_Extents(aabb);
        float r = MathF.Sqrt(ext.x * ext.x + ext.y * ext.y + ext.z * ext.z);
        m_pivot = b3ToPos(center);
        if (r < 1.0e-6f)
        {
            RebuildBasisAndView();
            return;
        }
        if (aspect <= 0.0f) aspect = 1.0f;
        float halfFovY = 0.5f * m_fov;
        float invTan = 1.0f / MathF.Tan(halfFovY);
        float distV = r * invTan;
        float distH = r * invTan / aspect;
        float d = (distV > distH) ? distV : distH;
        d *= padding;
        SetOrbit(m_yaw, m_pitch, d);
    }

    public void SetOrbit(float yawRadians, float pitchRadians, float radius)
    {
        m_yaw = yawRadians;
        m_pitch = b3ClampFloat(pitchRadians, -PITCH_LIM, PITCH_LIM);
        m_radius = b3ClampFloat(radius, MIN_DIST, kViewDistance);
        RebuildBasisAndView();
    }

    public void SetTarget(b3Pos target)
    {
        float s = 1.0f / m_lengthUnitsPerMeter;
        m_pivot.x = s * target.x;
        if (m_zUp)
        {
            m_pivot.y = s * target.z;
            m_pivot.z = -s * target.y;
        }
        else
        {
            m_pivot.y = s * target.y;
            m_pivot.z = s * target.z;
        }
        RebuildBasisAndView();
    }

    public void SetView(float yawDegrees, float pitchDegrees, float radius, b3Pos pivot)
    {
        SetPivot(pivot);
        SetOrbit(yawDegrees * DEG_TO_RAD, pitchDegrees * DEG_TO_RAD, radius);
    }

    public void UpdateTransform() => RebuildBasisAndView();

    public PickRay BuildPickRay(float x, float y)
    {
        PickRay ray;
        ray.origin = b3Pos_zero;
        ray.translation = b3Vec3_zero;

        if (m_width <= 0 || m_height <= 0) return ray;

        float ndcX = (2.0f * x / m_width) - 1.0f;
        float ndcY = 1.0f - (2.0f * y / m_height);

        Mat4 invVP = MulMM4(m_viewInv, m_projInv);
        Vec4 wN = MulMV4(invVP, MakeVec4(ndcX, ndcY, 1.0f, 1.0f));
        Vec4 wF = MulMV4(invVP, MakeVec4(ndcX, ndcY, 0.0f, 1.0f));
        if (wN.w == 0.0f || wF.w == 0.0f) return ray;

        float invWN = 1.0f / wN.w;
        float invWF = 1.0f / wF.w;
        b3Vec3 nearWorld = V3(wN.x * invWN, wN.y * invWN, wN.z * invWN);
        b3Vec3 farWorld = V3(wF.x * invWF, wF.y * invWF, wF.z * invWF);

        ray.origin = b3OffsetPos(DrawOrigin(), nearWorld);
        ray.translation = b3Sub(farWorld, nearWorld);
        return ray;
    }

    public void OnEvent(sapp_event* e)
    {
        uint mods = e->modifiers & (uint)(SAPP_MODIFIER_SHIFT | SAPP_MODIFIER_CTRL | SAPP_MODIFIER_ALT);
        bool canOrbit = mods == (uint)SAPP_MODIFIER_ALT;

        switch (e->type)
        {
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_DOWN:
                if (e->mouse_button == sapp_mousebutton.SAPP_MOUSEBUTTON_LEFT) m_leftDown = true;
                if (e->mouse_button == sapp_mousebutton.SAPP_MOUSEBUTTON_RIGHT) m_rightDown = true;
                if (e->mouse_button == sapp_mousebutton.SAPP_MOUSEBUTTON_MIDDLE) m_middleDown = true;
                break;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_UP:
                if (e->mouse_button == sapp_mousebutton.SAPP_MOUSEBUTTON_LEFT) m_leftDown = false;
                if (e->mouse_button == sapp_mousebutton.SAPP_MOUSEBUTTON_RIGHT) m_rightDown = false;
                if (e->mouse_button == sapp_mousebutton.SAPP_MOUSEBUTTON_MIDDLE) m_middleDown = false;
                break;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_MOVE:
                if (canOrbit && m_leftDown) { m_orbitDX += e->mouse_dx; m_orbitDY += e->mouse_dy; }
                else if (canOrbit && m_middleDown) { m_panDX += e->mouse_dx; m_panDY += e->mouse_dy; }
                else if (canOrbit && m_rightDown) { m_radialZoomDY += e->mouse_dy; }
                else if (!canOrbit && m_rightDown) { m_orbitDX += e->mouse_dx; m_orbitDY += e->mouse_dy; }
                break;
            case sapp_event_type.SAPP_EVENTTYPE_MOUSE_SCROLL:
                if (!canOrbit && m_rightDown) m_speedScrollAccum += e->scroll_y;
                else m_scrollAccum += e->scroll_y;
                break;
            case sapp_event_type.SAPP_EVENTTYPE_KEY_DOWN:
            case sapp_event_type.SAPP_EVENTTYPE_KEY_UP:
            {
                bool down = e->type == sapp_event_type.SAPP_EVENTTYPE_KEY_DOWN;
                switch (e->key_code)
                {
                    case sapp_keycode.SAPP_KEYCODE_W: m_wDown = down; break;
                    case sapp_keycode.SAPP_KEYCODE_A: m_aDown = down; break;
                    case sapp_keycode.SAPP_KEYCODE_S: m_sDown = down; break;
                    case sapp_keycode.SAPP_KEYCODE_D: m_dDown = down; break;
                    case sapp_keycode.SAPP_KEYCODE_Q: m_qDown = down; break;
                    case sapp_keycode.SAPP_KEYCODE_E: m_eDown = down; break;
                    case sapp_keycode.SAPP_KEYCODE_LEFT_ALT:
                    case sapp_keycode.SAPP_KEYCODE_RIGHT_ALT: m_altDown = down; break;
                }
                break;
            }
            case sapp_event_type.SAPP_EVENTTYPE_UNFOCUSED:
                m_leftDown = m_rightDown = m_middleDown = false;
                m_wDown = m_aDown = m_sDown = m_dDown = m_qDown = m_eDown = false;
                m_altDown = false;
                break;
        }
    }

    public void Update(float dt, int width, int height)
    {
        m_width = width;
        m_height = height;
        float aspect = (height > 0) ? (float)width / height : 1.0f;

        if (m_thirdPerson)
        {
            if (m_scrollAccum != 0.0f)
            {
                m_radius -= m_scrollAccum;
                if (m_radius < THIRD_PERSON_MIN_RADIUS) m_radius = THIRD_PERSON_MIN_RADIUS;
            }
            if (m_pinchScale != 1.0f)
            {
                m_radius = MathF.Max(THIRD_PERSON_MIN_RADIUS, m_radius / m_pinchScale);
            }
            ClearAccumulators();
            RebuildBasisAndView();
            RebuildProj(aspect);
            return;
        }

        bool flyMode = m_rightDown && !m_altDown;

        if (flyMode)
        {
            b3Pos eyeBefore = b3OffsetPos(m_pivot, b3MulSV(m_radius, ForwardFromAngles(m_yaw, m_pitch)));

            if (m_orbitDX != 0.0f || m_orbitDY != 0.0f)
            {
                m_yaw -= m_orbitDX * FLY_LOOK_SENS;
                m_pitch += m_orbitDY * FLY_LOOK_SENS;
                if (m_pitch > PITCH_LIM) m_pitch = PITCH_LIM;
                if (m_pitch < -PITCH_LIM) m_pitch = -PITCH_LIM;
            }

            b3Vec3 forward = ForwardFromAngles(m_yaw, m_pitch);

            float wasdF = 0.0f, wasdR = 0.0f, wasdU = 0.0f;
            if (m_wDown) wasdF -= 1.0f;
            if (m_sDown) wasdF += 1.0f;
            if (m_dDown) wasdR += 1.0f;
            if (m_aDown) wasdR -= 1.0f;
            if (m_eDown) wasdU += 1.0f;
            if (m_qDown) wasdU -= 1.0f;

            b3Pos eye = eyeBefore;
            if (wasdF != 0.0f || wasdR != 0.0f || wasdU != 0.0f)
            {
                b3Vec3 worldUp = V3(0.0f, 1.0f, 0.0f);
                b3Vec3 right = b3Cross(worldUp, forward);
                float rlen = MathF.Sqrt(right.x * right.x + right.y * right.y + right.z * right.z);
                if (rlen > 1.0e-6f) { right.x /= rlen; right.y /= rlen; right.z /= rlen; }
                float step = m_speed * dt;
                eye.x += forward.x * wasdF * step + right.x * wasdR * step + worldUp.x * wasdU * step;
                eye.y += forward.y * wasdF * step + right.y * wasdR * step + worldUp.y * wasdU * step;
                eye.z += forward.z * wasdF * step + right.z * wasdR * step + worldUp.z * wasdU * step;
            }

            m_pivot.x = eye.x - forward.x * m_radius;
            m_pivot.y = eye.y - forward.y * m_radius;
            m_pivot.z = eye.z - forward.z * m_radius;

            if (m_speedScrollAccum != 0.0f)
            {
                m_speed *= MathF.Pow(1.1f, m_speedScrollAccum);
                m_speed = b3ClampFloat(m_speed, MIN_SPEED, MAX_SPEED);
            }
        }
        else
        {
            if (m_orbitDX != 0.0f || m_orbitDY != 0.0f)
            {
                m_yaw -= m_orbitDX * ORBIT_SENS;
                m_pitch -= m_orbitDY * ORBIT_SENS;
                m_pitch = b3ClampFloat(m_pitch, -PITCH_LIM, PITCH_LIM);
            }

            if (m_panDX != 0.0f || m_panDY != 0.0f)
            {
                float panScale = PAN_SENS * m_radius;
                m_pivot.x -= m_right.x * m_panDX * panScale;
                m_pivot.y -= m_right.y * m_panDX * panScale;
                m_pivot.z -= m_right.z * m_panDX * panScale;
                m_pivot.x += m_up.x * m_panDY * panScale;
                m_pivot.y += m_up.y * m_panDY * panScale;
                m_pivot.z += m_up.z * m_panDY * panScale;
            }

            if (m_radialZoomDY != 0.0f)
            {
                m_radius -= RADIAL_ZOOM_SENS * m_radialZoomDY;
                m_radius = b3ClampFloat(m_radius, MIN_DIST, kViewDistance);
            }

            if (m_scrollAccum != 0.0f)
            {
                m_radius *= MathF.Pow(ZOOM_STEP, m_scrollAccum);
                m_radius = b3ClampFloat(m_radius, MIN_DIST, kViewDistance);
            }

            if (m_pinchScale != 1.0f && m_pinchScale > 0.0f)
            {
                m_radius = b3ClampFloat(m_radius / m_pinchScale, MIN_DIST, kViewDistance);
            }
        }

        m_yaw = b3UnwindAngle(m_yaw);
        ClearAccumulators();
        RebuildBasisAndView();
        RebuildProj(aspect);
    }

    void ClearAccumulators()
    {
        m_orbitDX = 0.0f;
        m_orbitDY = 0.0f;
        m_panDX = 0.0f;
        m_panDY = 0.0f;
        m_radialZoomDY = 0.0f;
        m_scrollAccum = 0.0f;
        m_speedScrollAccum = 0.0f;
        m_pinchScale = 1.0f;
    }
}
