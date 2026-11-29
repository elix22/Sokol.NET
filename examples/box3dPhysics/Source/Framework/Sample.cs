// SPDX-FileCopyrightText: 2025 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample.h + the non-UI half of samples/sample.cpp (Box3D samples).
// The UI half (menu bar, info panel, picker, profile, metrics) lives in Host/Shell.cs on Sokol.GUI.

using System.Runtime.CompilerServices;

namespace Box3DSamples;

/// <summary>Character input relative to the camera. Throttle x is forward and y is right.</summary>
public struct MoverInput
{
    public b3Vec3 forward;
    public b3Vec3 right;
    public b3Vec2 throttle;
    public bool jump;
    public bool sprint;
    public bool walk;
}

/// <summary>Spin is about a world axis.</summary>
public enum MotionRotation
{
    e_freeRotation,
    e_spinX,
    e_spinY,
    e_spinZ,
    e_fixedRotation,
}

/// <summary>Locks in world axes, built from a motion lock joint and body fixed rotation.</summary>
public struct MotionLockFlags
{
    public bool linearX;
    public bool linearY;
    public bool linearZ;
    public MotionRotation rotation;
}

public struct CastClosestContext
{
    public b3ShapeId shapeId;
    public b3Pos point;
    public b3Vec3 normal;
    public float fraction;
    public ulong materialId;
    public int childIndex;
    public int triangleIndex;
    public bool hit;
}

public struct MechanicalEnergy
{
    public float linear;
    public float angular;
    public float potential;
    public readonly float Total() => linear + angular + potential;
}

public delegate Sample SampleCreateFcn(SampleContext context);

public struct SampleEntry
{
    public string Category;
    public string Name;
    public SampleCreateFcn CreateFcn;
}

public sealed unsafe class SampleContext
{
    public Camera camera = new Camera();
    public bool minimized;
    public Sample? sample;
    public b3Capacity capacity;

    // Latest cursor position in framebuffer pixels, fed from the host event loop.
    public float mouseX;
    public float mouseY;
    public float mouseDX;
    public float mouseDY;

    public int windowWidth = 1920;
    public int windowHeight = 1080;

    // Used to shift the origin and test round-off problems
    public b3Vec3 origin = default;

    public string recordingFile = "recording.b3rec";
    public string replayFile = "";
    public string savedRecordingFile = "";
    public int replayKeyframeBudgetMB = 512;
    public int replayKeyframeMinInterval = 16;

    public float hertz = 60.0f;
    public float recycleDistance = 0.05f;
    public float drawDistance = 100.0f;

    public b3Pos homePivot;
    public float homeYaw;
    public float homePitch;
    public float homeRadius;
    public int subStepCount = 4;
    public int restitutionIterations = 2;
    public int workerCount = 1;
    public bool transparentDynamic;
    public bool transparentKinematic;
    public bool enableWarmStarting = true;
    public bool enableContinuous = true;
    public bool enableRestitutionPropagation;
    public bool enableSSE2Fallback;
    public bool enableSleep = true;
    public bool pause;
    /// <summary>Set by the host on a frame where no simulation step is due (a 120 Hz screen, 60 Hz simulation): the
    /// world is drawn but does not advance, like a paused frame.</summary>
    public bool holdStep;
    public int singleStep;
    public bool restart;

    public bool showUI = true;
    public bool showText = true;
    public bool showMetrics;
    public bool openSamplePicker;
    public bool showProfile;
    public bool showControls;
    public bool openReplayPicker;

    public bool enableShadows = true;
    public bool enableGtao = true;
    public bool viewZUp;

    public float sunStrength = 1.0f;
    public int debugView;

    public int sampleIndex;
    public bool newUser = true;

    /// <summary>Folder the settings, recordings and other files go to (writable on every platform).</summary>
    public static string DataFolder
    {
        get
        {
            string dir;
#if WEB
            dir = "/";
#elif __ANDROID__
            // the activity's external files folder (/sdcard/Android/data/<package>/files): writable, and adb can reach it
            // for a release build too. ANativeActivity: callbacks, vm, env, clazz, internalDataPath, externalDataPath, ...
            dir = ".";
            byte* activity = (byte*)sapp_android_get_native_activity();
            if (activity != null)
            {
                IntPtr external = *(IntPtr*)(activity + 5 * IntPtr.Size);
                IntPtr internalPath = *(IntPtr*)(activity + 4 * IntPtr.Size);
                string? path = external != IntPtr.Zero ? Marshal.PtrToStringUTF8(external) : null;
                if (string.IsNullOrEmpty(path) && internalPath != IntPtr.Zero) path = Marshal.PtrToStringUTF8(internalPath);
                if (!string.IsNullOrEmpty(path)) dir = path;
            }
#else
            dir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(dir)) dir = ".";
            dir = System.IO.Path.Combine(dir, "box3dPhysics");
#endif
            try { System.IO.Directory.CreateDirectory(dir); } catch { }
            return dir;
        }
    }

    static string SettingsPath => System.IO.Path.Combine(DataFolder, "settings.json");

    public void Save()
    {
        b3DebugDraw* gd = GetGuiDraw();
        int gtaoQuality = (int)GetGtaoTraceParams().quality;
        EdgeOverlayParams edges = GetEdgeOverlayParams();
        var sb = new System.Text.StringBuilder();
        string B(bool b) => b ? "true" : "false";
        string F(float f) => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        sb.Append("{\n");
        sb.Append($"  \"sampleIndex\": {sampleIndex},\n");
        sb.Append($"  \"drawShapes\": {B(gd->drawShapes)},\n");
        sb.Append($"  \"enableShadows\": {B(enableShadows)},\n");
        sb.Append($"  \"enableGtao\": {B(enableGtao)},\n");
        sb.Append($"  \"gtaoQuality\": {gtaoQuality},\n");
        sb.Append($"  \"enableIbl\": {B(GetIblEnabled())},\n");
        sb.Append($"  \"exposure\": {F(GetExposure())},\n");
        sb.Append($"  \"sunStrength\": {F(GetSun().strength)},\n");
        sb.Append($"  \"shadowSplitLambda\": {F(GetShadowSplitLambda())},\n");
        sb.Append($"  \"debugView\": {debugView},\n");
        sb.Append($"  \"drawDistance\": {F(drawDistance)},\n");
        sb.Append($"  \"renderScale\": {F(GetRenderScale())},\n");
        sb.Append($"  \"showHullEdges\": {B(edges.showHulls)},\n");
        sb.Append($"  \"showEdgeConvexity\": {B(edges.showEdgeConvexity)},\n");
        sb.Append($"  \"edgeAlpha\": {F(edges.alphaScale)},\n");
        sb.Append($"  \"showMetrics\": {B(showMetrics)},\n");
        sb.Append($"  \"showProfile\": {B(showProfile)},\n");
        sb.Append($"  \"replayKeyframeBudgetMB\": {replayKeyframeBudgetMB},\n");
        sb.Append($"  \"replayKeyframeMinInterval\": {replayKeyframeMinInterval}\n");
        sb.Append("}\n");
        try { System.IO.File.WriteAllText(SettingsPath, sb.ToString()); } catch { }
    }

    public void Load()
    {
        recycleDistance = B3_CONTACT_RECYCLE_DISTANCE;

        string text;
        try
        {
            if (!System.IO.File.Exists(SettingsPath)) return;
            text = System.IO.File.ReadAllText(SettingsPath);
        }
        catch
        {
            return;
        }

        newUser = false;

        // Flat {"key": value, ...} only, as written by Save.
        foreach (var raw in text.Split(new[] { ',', '\n', '{', '}' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = raw.IndexOf(':');
            if (colon < 0) continue;
            string key = raw.Substring(0, colon).Trim().Trim('"');
            string value = raw.Substring(colon + 1).Trim();
            bool isTrue = value.StartsWith("true", StringComparison.Ordinal);
            float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f);
            int i = (int)f;

            switch (key)
            {
                case "sampleIndex":
                    sampleIndex = Math.Clamp(i, 0, Math.Max(0, SampleRegistry.Count - 1));
                    break;
                case "drawShapes": GetGuiDraw()->drawShapes = isTrue; break;
                case "enableShadows": enableShadows = isTrue; break;
                case "enableGtao": enableGtao = isTrue; break;
                case "gtaoQuality":
                {
                    GtaoTraceParams p = GetGtaoTraceParams();
                    p.quality = (AmbientOcclusionQuality)b3ClampInt(i, 0, 2);
                    SetGtaoTraceParams(p);
                    break;
                }
                case "enableIbl": SetIblEnabled(isTrue); break;
                case "exposure": SetExposure(f); break;
                case "sunStrength":
                {
                    Sun sun = GetSun();
                    sun.strength = f;
                    SetSun(sun);
                    break;
                }
                case "shadowSplitLambda": SetShadowSplitLambda(f); break;
                case "debugView": debugView = b3ClampInt(i, 0, 4); break;
                case "drawDistance": drawDistance = b3ClampFloat(f, 1.0f, Camera.kViewDistance); break;
                case "renderScale": SetRenderScale(f); break;
                case "showHullEdges":
                {
                    EdgeOverlayParams p = GetEdgeOverlayParams();
                    p.showHulls = isTrue;
                    SetEdgeOverlayParams(p);
                    break;
                }
                case "showEdgeConvexity":
                {
                    EdgeOverlayParams p = GetEdgeOverlayParams();
                    p.showEdgeConvexity = isTrue;
                    SetEdgeOverlayParams(p);
                    break;
                }
                case "edgeAlpha":
                {
                    EdgeOverlayParams p = GetEdgeOverlayParams();
                    p.alphaScale = b3ClampFloat(f, 0.0f, 4.0f);
                    SetEdgeOverlayParams(p);
                    break;
                }
                case "showMetrics": showMetrics = isTrue; break;
                case "showProfile": showProfile = isTrue; break;
                case "replayKeyframeBudgetMB": replayKeyframeBudgetMB = b3ClampInt(i, 64, 4096); break;
                case "replayKeyframeMinInterval": replayKeyframeMinInterval = b3ClampInt(i, 1, 1024); break;
            }
        }
    }
}

public static class SampleRegistry
{
    public const int MAX_SAMPLES = 256;
    static readonly List<SampleEntry> s_entries = new();

    public static int Count => s_entries.Count;
    public static SampleEntry Get(int index) => s_entries[index];

    /// <summary>Index of the registered Replay viewer, or -1.</summary>
    public static int ReplayIndex = -1;
    static SampleCreateFcn? s_replayFcn;

    public static int RegisterSample(string category, string name, SampleCreateFcn fcn)
    {
        if (s_entries.Count >= MAX_SAMPLES) return -1;
        s_entries.Add(new SampleEntry { Category = category, Name = name, CreateFcn = fcn });
        return s_entries.Count - 1;
    }

    public static int RegisterReplay(string category, string name, SampleCreateFcn fcn)
    {
        int index = RegisterSample(category, name, fcn);
        s_replayFcn = fcn;
        ReplayIndex = index;
        return index;
    }

    /// <summary>Sorts by category then name (ordinal, like strcmp) and recovers the replay slot.</summary>
    public static void Sort()
    {
        s_entries.Sort((a, b) =>
        {
            int r = string.CompareOrdinal(a.Category, b.Category);
            return r != 0 ? r : string.CompareOrdinal(a.Name, b.Name);
        });
        ReplayIndex = -1;
        if (s_replayFcn != null)
        {
            for (int i = 0; i < s_entries.Count; ++i)
            {
                if (s_entries[i].CreateFcn == s_replayFcn) { ReplayIndex = i; break; }
            }
        }
    }
}

public unsafe abstract class Sample : IDisposable
{
    public const bool m_isDebug = false;
    public const int m_maxTasks = 64;
    public const int m_maxThreads = 64;
    public const int m_profileCapacity = 512;

    // Polled key state for samples that need continuous input (character movers).
    static readonly bool[] s_keyDown = new bool[512];
    public static bool IsKeyDown(int key) => (uint)key < 512u && s_keyDown[key];
    public static void SetKeyDown(int key, bool down) { if ((uint)key < 512u) s_keyDown[key] = down; }
    public static void ClearKeysDown() => Array.Clear(s_keyDown);

    public const int ACTION_RELEASE = 0;
    public const int ACTION_PRESS = 1;

    public SampleContext m_context;
    public Camera m_camera;

    public b3WorldId m_worldId;
    public b3BodyId m_lockGroundId;

    public b3Pos m_mousePoint;
    public b3BodyId m_mouseBodyId;
    public b3JointId m_mouseJointId;
    public float m_mouseFraction;
    public float m_mouseForceScale;
    public float m_launchSpeedScale;
    public int m_stepCount;
    public int m_textX;
    public int m_textLine;
    public int m_textIncrement;
    public int m_triangleIndex;
    public ulong m_userMaterialId;

    public IntPtr m_recording;   // b3Recording*
    public int m_recordStartStep;

    public b3Profile[] m_profiles = new b3Profile[m_profileCapacity];
    public int m_currentProfileIndex;
    public int m_profileReadIndex;
    public int m_profileWriteIndex;

    public float m_shadowSplitNear;
    public float m_shadowSplitFar;

    public b3Vec2 m_mouseLast;
    public b3Vec2 m_mouseDelta;
    public bool m_didStep;
    public bool m_stepWhilePaused;
    public bool m_haveMouseLast;

    bool m_disposed;

    protected Sample(SampleContext context)
    {
        m_context = context;
        m_camera = m_context.camera;

        if (m_camera.m_thirdPerson)
        {
            sapp_lock_mouse(false);
            m_camera.m_thirdPerson = false;
        }

        m_worldId = b3_nullWorldId;
        m_lockGroundId = b3_nullBodyId;

        m_recording = IntPtr.Zero;
        m_recordStartStep = 0;

        m_mouseBodyId = default;
        m_mouseJointId = default;
        m_mouseFraction = 0.0f;
        m_mouseForceScale = 100.0f;

        m_textX = 5;
        m_textLine = 0;
        m_textIncrement = 22;
        m_stepCount = 0;
        m_userMaterialId = 0;

        m_currentProfileIndex = 0;
        m_profileReadIndex = 0;
        m_profileWriteIndex = 0;

        m_stepWhilePaused = true;
        m_didStep = false;

        m_haveMouseLast = false;
        m_mouseLast = default;
        m_mouseDelta = default;
        m_launchSpeedScale = 5.0f;

        m_shadowSplitNear = 0.0f;
        m_shadowSplitFar = 0.0f;

        g_randomSeed = RAND_SEED;

        b3Capacity capacity = default;
        CreateWorld(&capacity);
    }

    /// <summary>The C++ destructor. Override and call base.Dispose() last.</summary>
    public virtual void Dispose()
    {
        if (m_disposed) return;
        m_disposed = true;
        ResetAdapterPool();
        ResetGroundShapeId();
        if (B3_IS_NON_NULL(m_worldId))
        {
            FinishRecording();
            b3DestroyWorld(m_worldId);
            m_worldId = b3_nullWorldId;
        }
    }

    public void StartRecording()
    {
        if (m_recording != IntPtr.Zero) return;
        m_recording = b3CreateRecording(0);
        b3World_StartRecording(m_worldId, m_recording);
        m_recordStartStep = m_stepCount;
    }

    public void FinishRecording()
    {
        if (m_recording == IntPtr.Zero) return;
        b3World_StopRecording(m_worldId);

        string path = System.IO.Path.IsPathRooted(m_context.recordingFile)
            ? m_context.recordingFile
            : System.IO.Path.Combine(SampleContext.DataFolder, m_context.recordingFile);
        if (b3SaveRecordingToFile(m_recording, path))
        {
            m_context.savedRecordingFile = path;
        }
        else
        {
            Log($"Failed to write recording '{path}'");
        }

        b3DestroyRecording(m_recording);
        m_recording = IntPtr.Zero;
    }

    public void CreateWorld(b3Capacity* capacity)
    {
        if (B3_IS_NON_NULL(m_worldId))
        {
            FinishRecording();
            b3DestroyWorld(m_worldId);
        }

        m_mouseBodyId = default;
        m_mouseJointId = default;
        m_mousePoint = default;
        m_lockGroundId = b3_nullBodyId;

        b3WorldDef worldDef = b3DefaultWorldDef();
        worldDef.workerCount = (uint)m_context.workerCount;
        worldDef.enableSleep = m_context.enableSleep;
        AttachToWorldDef(ref worldDef);
        if (capacity != null)
        {
            worldDef.capacity = *capacity;
        }
        m_worldId = b3CreateWorld(in worldDef);

        b3World_SetContactRecycleDistance(m_worldId, m_context.recycleDistance);
    }

    /// <summary>Position the first HUD text line below the menu bar, or near the top when the UI is hidden.</summary>
    public void ResetText()
    {
        float fontSize = Shell.FontSizePx;
        if (m_context.showUI)
        {
            m_textLine = (int)(Shell.MenuBarHeightPx + 0.5f * fontSize);
        }
        else
        {
            m_textLine = (int)(3.0f * fontSize);
        }

        m_textIncrement = (int)(1.45f * fontSize + 0.5f);
        m_textX = 5;
        if (IsProfileVisible())
        {
            m_textX += (int)(GetProfilePanelWidth() + 0.5f * fontSize);
        }
    }

    public virtual void Step()
    {
        m_didStep = false;

        float timeStep = 0.0f;
        if ((m_context.pause == false && m_context.holdStep == false) || m_context.singleStep > 0)
        {
            timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
            m_context.singleStep = b3MaxInt(0, m_context.singleStep - 1);
        }

        if (B3_IS_NON_NULL(m_mouseJointId) && b3Joint_IsValid(m_mouseJointId) == false)
        {
            m_mouseJointId = default;
            if (B3_IS_NON_NULL(m_mouseBodyId))
            {
                b3DestroyBody(m_mouseBodyId);
                m_mouseBodyId = default;
            }
        }

        if (B3_IS_NON_NULL(m_mouseBodyId) && timeStep > 0.0f)
        {
            b3Body_SetTargetTransform(m_mouseBodyId, T(m_mousePoint, b3Quat_identity), timeStep, true);
        }

        b3World_EnableSleeping(m_worldId, m_context.enableSleep);
        b3World_EnableWarmStarting(m_worldId, m_context.enableWarmStarting);
        b3World_EnableContinuous(m_worldId, m_context.enableContinuous);
        b3World_SetRestitutionIterations(m_worldId, m_context.restitutionIterations);
        b3World_EnableRestitutionPropagation(m_worldId, m_context.enableRestitutionPropagation);
        b3World_EnableSSE2Fallback(m_worldId, m_context.enableSSE2Fallback);

        if (timeStep > 0.0f || m_stepWhilePaused)
        {
            b3World_Step(m_worldId, timeStep, m_context.subStepCount);
        }

        if (timeStep > 0.0f)
        {
            m_stepCount += 1;
            m_didStep = true;

            if (m_profileWriteIndex - m_profileReadIndex == m_profileCapacity)
            {
                m_profileReadIndex += 1;
            }

            m_currentProfileIndex = m_profileWriteIndex & (m_profileCapacity - 1);
            m_profiles[m_currentProfileIndex] = b3World_GetProfile(m_worldId);
            m_profileWriteIndex += 1;
        }

        m_triangleIndex = -1;
        m_userMaterialId = 0;

        // Cursor pick feeds the surface type readout only. Highlighting is selection driven.
        if (m_camera.m_thirdPerson == false)
        {
            PickRay pickRay = m_camera.BuildPickRay(m_context.mouseX, m_context.mouseY);
            b3QueryFilter filter = b3DefaultQueryFilter();
            filter.name = "pick";
            b3RayResult result = b3World_CastRayClosest(m_worldId, pickRay.origin, pickRay.translation, filter);
            if (result.hit)
            {
                if (b3Shape_GetType(result.shapeId) == b3ShapeType.b3_meshShape)
                {
                    m_triangleIndex = result.triangleIndex;
                }
                m_userMaterialId = result.userMaterialId;
            }
        }

        SetDrawOrigin(m_camera.DrawOrigin());

        b3DebugDraw debugDraw;
        MakeDebugDraw(out debugDraw);

        b3AABB drawBox = m_camera.DrawBounds();

        Mat4 viewInv = m_camera.ViewInverse();
        Mat4 projInv = m_camera.ProjInverse();
        GetShadowCasterBounds(in viewInv, in projInv, out b3Vec3 casterLo, out b3Vec3 casterHi);
        b3AABB casterBox = b3OffsetAABB(AABB(casterLo, casterHi), m_camera.DrawOrigin());

        debugDraw.drawingBounds.lowerBound = b3Min(drawBox.lowerBound, casterBox.lowerBound);
        debugDraw.drawingBounds.upperBound = b3Max(drawBox.upperBound, casterBox.upperBound);

        SetViewBounds(drawBox);
        ApplyGuiFlags(ref debugDraw);

        b3World_Draw(m_worldId, &debugDraw, B3_DEFAULT_MASK_BITS);
    }

    public virtual void Render() { }

    /// <summary>Draw sample controls with UI.* calls. Return true if any control was drawn.</summary>
    public virtual bool DrawControls() => false;

    public virtual bool HasSolverControls() => true;
    public virtual bool HasProfile() => true;
    public virtual float InfoPanelWidthEm() => 20.0f;

    public virtual bool FocusBounds(out b3AABB bounds)
    {
        bounds = default;
        return false;
    }

    public virtual b3BodyId FocusBody() => GetSelectedBody();

    public virtual void FocusHome()
    {
        m_camera.m_pivot = m_context.homePivot;
        m_camera.SetOrbit(m_context.homeYaw, m_context.homePitch, m_context.homeRadius);
    }

    public virtual b3WorldId GetMetricsWorldId() => m_worldId;
    public virtual void DrawMetricsTab() { }
    public virtual void DrawSampleWindows() { }
    public virtual void Keyboard(int key, int action, int modifiers) { }

    public bool IsProfileVisible() => m_context.showProfile && m_context.showUI && HasProfile();
    public float GetProfilePanelWidth() => Shell.ProfilePanelWidthPx;

    public void ResetProfile()
    {
        m_recordStartStep -= m_stepCount;
        m_stepCount = 0;
        Array.Clear(m_profiles);
        m_currentProfileIndex = 0;
        m_profileReadIndex = 0;
        m_profileWriteIndex = 0;
    }

    /// <summary>Static ground box at the origin, drawn with the procedural grid material.</summary>
    public b3BodyId AddGroundBox(float extent)
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "ground";
        bodyDef.position = V3(0.0f, -1.0f, 0.0f);
        b3BodyId groundId = b3CreateBody(m_worldId, in bodyDef);

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull hull = b3MakeBoxHull(extent, 1.0f, extent);
        b3ShapeId shapeId = b3CreateHullShape(groundId, in shapeDef, in hull._base);

        SetGroundShape(shapeId);
        return groundId;
    }

    public static b3JointId CreateMotionLock(b3BodyId groundId, b3BodyId bodyId, MotionLockFlags flags)
    {
        b3Body_SetFixedRotation(bodyId, flags.rotation == MotionRotation.e_fixedRotation);

        b3MotionLockJointDef jointDef = b3DefaultMotionLockJointDef();
        jointDef.lockLinearX = flags.linearX;
        jointDef.lockLinearY = flags.linearY;
        jointDef.lockLinearZ = flags.linearZ;

        b3Quat frameQ = b3Quat_identity;
        if (flags.rotation == MotionRotation.e_spinX || flags.rotation == MotionRotation.e_spinY || flags.rotation == MotionRotation.e_spinZ)
        {
            jointDef.lockAngularXY = true;

            if (flags.rotation == MotionRotation.e_spinX)
            {
                frameQ = b3MakeQuatFromAxisAngle(b3Vec3_axisY, 0.5f * B3_PI);
                jointDef.lockLinearX = flags.linearZ;
                jointDef.lockLinearZ = flags.linearX;
            }
            else if (flags.rotation == MotionRotation.e_spinY)
            {
                frameQ = b3MakeQuatFromAxisAngle(b3Vec3_axisX, -0.5f * B3_PI);
                jointDef.lockLinearY = flags.linearZ;
                jointDef.lockLinearZ = flags.linearY;
            }
        }

        if (jointDef.lockLinearX == false && jointDef.lockLinearY == false && jointDef.lockLinearZ == false &&
            jointDef.lockAngularXY == false)
        {
            return b3_nullJointId;
        }

        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = bodyId;
        jointDef._base.localFrameA.q = b3InvMulQuat(b3Body_GetRotation(groundId), frameQ);
        jointDef._base.localFrameA.p = b3Body_GetLocalPoint(groundId, b3Body_GetWorldCenter(bodyId));
        jointDef._base.localFrameB.q = b3InvMulQuat(b3Body_GetRotation(bodyId), frameQ);
        jointDef._base.localFrameB.p = b3Body_GetLocalCenter(bodyId);

        b3WorldId worldId = b3Body_GetWorld(bodyId);
        return b3CreateMotionLockJoint(worldId, in jointDef);
    }

    /// <summary>Motion lock against one shared static body at the origin, created on first use.</summary>
    public b3JointId LockMotion(b3BodyId bodyId, MotionLockFlags flags)
    {
        if (B3_IS_NULL(m_lockGroundId))
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "lock ground";
            m_lockGroundId = b3CreateBody(m_worldId, in bodyDef);
        }
        return CreateMotionLock(m_lockGroundId, bodyId, flags);
    }

    public virtual void MouseDown(b3Vec2 p, int button, int modifiers)
    {
        if (m_camera.m_thirdPerson) return;

        if (button == 0 && modifiers == 0)
        {
            // Plain click selects the body under the cursor, any type. Empty space clears.
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            b3QueryFilter filter = b3DefaultQueryFilter();
            filter.name = "select";
            b3RayResult result = b3World_CastRayClosest(m_worldId, pickRay.origin, pickRay.translation, filter);
            if (result.hit)
            {
                SetSelectedBody(b3Shape_GetBody(result.shapeId));
            }
            else
            {
                ClearSelection();
            }
        }
        else if (button == 0 && modifiers == MOD_CTRL)
        {
            // Ctrl click grabs a dynamic body with a kinematic mouse body and a motor joint.
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            b3QueryFilter filter = b3DefaultQueryFilter();
            filter.name = "grab";
            b3RayResult result = b3World_CastRayClosest(m_worldId, pickRay.origin, pickRay.translation, filter);

            b3BodyId bodyId = result.hit ? b3Shape_GetBody(result.shapeId) : b3_nullBodyId;
            if (result.hit && b3Body_GetType(bodyId) == b3BodyType.b3_dynamicBody)
            {
                m_mousePoint = result.point;

                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3BodyType.b3_kinematicBody;
                bodyDef.position = m_mousePoint;
                bodyDef.enableSleep = false;
                m_mouseBodyId = b3CreateBody(m_worldId, in bodyDef);

                SetSelectedBody(bodyId);

                b3MotorJointDef jointDef = b3DefaultMotorJointDef();
                jointDef._base.bodyIdA = m_mouseBodyId;
                jointDef._base.bodyIdB = bodyId;
                jointDef._base.localFrameB.p = b3Body_GetLocalPoint(bodyId, result.point);
                jointDef.linearHertz = 7.5f;
                jointDef.linearDampingRatio = 1.0f;

                b3MassData massData = b3Body_GetMassData(bodyId);
                float g = b3Length(b3World_GetGravity(m_worldId));
                float mg = massData.mass * g;
                jointDef.maxSpringForce = m_mouseForceScale * mg;

                if (massData.mass > 0.0f)
                {
                    // This acts like angular friction
                    float trace = massData.inertia.cx.x + massData.inertia.cy.y + massData.inertia.cz.z;
                    float lever = MathF.Sqrt(trace / (3.0f * massData.mass));
                    jointDef.maxVelocityTorque = 0.5f * lever * mg;
                }

                m_mouseJointId = b3CreateMotorJoint(m_worldId, in jointDef);
                b3Body_SetAwake(bodyId, true);
                m_mouseFraction = result.fraction;
            }
        }
        else if ((modifiers & MOD_SHIFT) != 0)
        {
            PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
            b3Vec3 direction = b3Normalize(pickRay.translation);

            b3ShapeDef shapeDef = b3DefaultShapeDef();
            if ((modifiers & MOD_CTRL) != 0)
            {
                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3BodyType.b3_dynamicBody;
                bodyDef.position = pickRay.origin + 2.0f * direction;
                bodyDef.linearVelocity = (10.0f * m_launchSpeedScale) * direction;
                bodyDef.isBullet = true;
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                b3HullData* hull = b3CreateCylinder(2.0f, 0.15f, 0.0f, 6);
                b3CreateHullShape(bodyId, in shapeDef, in *hull);
                b3DestroyHull(hull);
            }
            else if ((modifiers & MOD_ALT) != 0)
            {
                b3Pos position = pickRay.origin + 2.0f * direction;
                Human human = default;
                CreateHuman(ref human, m_worldId, position, 1.0f, 1.0f, 1.0f, 0, null, true);
                Human_SetBullet(ref human, true);
                Human_SetVelocity(ref human, (10.0f * m_launchSpeedScale) * direction);
            }
            else
            {
                b3BodyDef bodyDef = b3DefaultBodyDef();
                bodyDef.type = b3BodyType.b3_dynamicBody;
                bodyDef.position = pickRay.origin + 2.0f * direction;
                bodyDef.linearVelocity = (20.0f * m_launchSpeedScale) * direction;
                bodyDef.isBullet = true;
                b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

                b3Sphere sphere = new b3Sphere { center = b3Vec3_zero, radius = 0.25f };
                shapeDef.density *= 4.0f;
                b3CreateSphereShape(bodyId, in shapeDef, in sphere);
            }
        }
    }

    public virtual void MouseUp(b3Vec2 p, int button)
    {
        if (b3Joint_IsValid(m_mouseJointId))
        {
            b3DestroyJoint(m_mouseJointId, true);
        }

        if (b3Body_IsValid(m_mouseBodyId))
        {
            b3DestroyBody(m_mouseBodyId);
        }

        m_mouseJointId = b3_nullJointId;
        m_mouseBodyId = b3_nullBodyId;
        m_mouseFraction = 0.0f;
    }

    public virtual void MouseMove(b3Vec2 p)
    {
        if (m_camera.m_thirdPerson)
        {
            m_mouseDelta = V2(m_context.mouseDX, m_context.mouseDY);
            const float sensitivity = 0.1f * B3_DEG_TO_RAD;
            m_camera.m_yaw -= 2.0f * sensitivity * m_mouseDelta.x;
            m_camera.m_pitch += sensitivity * m_mouseDelta.y;
            m_camera.m_pitch = b3ClampFloat(m_camera.m_pitch, -85.0f * B3_DEG_TO_RAD, 85.0f * B3_DEG_TO_RAD);
        }

        PickRay pickRay = m_camera.BuildPickRay(p.x, p.y);
        if (B3_IS_NON_NULL(m_mouseJointId))
        {
            m_mousePoint = pickRay.origin + m_mouseFraction * pickRay.translation;
        }
    }

    public void ToggleThirdPerson()
    {
        if (m_camera.m_thirdPerson)
        {
            sapp_lock_mouse(false);
            m_camera.m_thirdPerson = false;
        }
        else
        {
            sapp_lock_mouse(true);
            m_camera.m_thirdPerson = true;
            ClearSelection();
        }
    }

    /// <summary>WASD, space, shift and ctrl, active only in third person so the free camera keeps its keys.</summary>
    public MoverInput GetMoverInput()
    {
        MoverInput input = default;
        input.forward = -m_camera.GetForward();
        input.right = m_camera.GetRight();

        input.forward.y = 0.0f;
        input.forward = b3Normalize(input.forward);

        if (m_camera.m_thirdPerson == false) return input;

        if (IsKeyDown(KEY_W)) input.throttle.x += 1.0f;
        if (IsKeyDown(KEY_S)) input.throttle.x -= 1.0f;
        if (IsKeyDown(KEY_A)) input.throttle.y -= 1.0f;
        if (IsKeyDown(KEY_D)) input.throttle.y += 1.0f;

        // Touch: the on-screen stick and buttons feed the same input (Host/TouchControls).
        input.throttle.x += TouchControls.Throttle.x;
        input.throttle.y += TouchControls.Throttle.y;

        input.jump = IsKeyDown(KEY_SPACE) || TouchControls.Jump;
        input.sprint = IsKeyDown(KEY_LEFT_SHIFT) || IsKeyDown(KEY_RIGHT_SHIFT) || TouchControls.Sprint;
        input.walk = IsKeyDown(KEY_LEFT_CONTROL) || IsKeyDown(KEY_RIGHT_CONTROL);
        return input;
    }

    /// <summary>printf-style HUD line (the C format strings are kept verbatim).</summary>
    public void DrawTextLine(string fmt, params object?[] args)
    {
        string buffer = args.Length == 0 ? fmt : CFormat.Format(fmt, args);

        // The text arena keeps 63 characters per string, so wrap long lines at spaces and indent the rest
        const int capacity = 63;
        const int indent = 2;
        int start = 0;
        bool first = true;
        while (true)
        {
            int width = first ? capacity : capacity - indent;
            int length = buffer.Length - start;
            int cut = length;
            if (length > width)
            {
                cut = width;
                while (cut > 0 && buffer[start + cut] != ' ') cut -= 1;
                if (cut == 0) cut = width;
            }

            string line = (first ? "" : new string(' ', indent)) + buffer.Substring(start, cut);
            DrawScreenString(m_textX, m_textLine, MakeColor(b3HexColor.b3_colorWhite), line);
            m_textLine += m_textIncrement;

            start += cut;
            while (start < buffer.Length && buffer[start] == ' ') start += 1;
            if (start >= buffer.Length) break;
            first = false;
        }
    }

    // ── shared helpers from sample.cpp ──────────────────────────────────────

    public static void SelectSample(SampleContext context, int selection, bool restart) => SampleHost.SelectSample(context, selection, restart);

    [UnmanagedCallersOnly]
#if WEB
    public static float CastClosestCallback(b3ShapeId* shapeIdWebPtr, b3Vec3* pointWebPtr, b3Vec3* normalWebPtr, float fraction, ulong materialId, int triangleIndex, int childIndex, void* context)
    {
        b3ShapeId shapeId = *shapeIdWebPtr;
        b3Vec3 point = *pointWebPtr;
        b3Vec3 normal = *normalWebPtr;
#else
    public static float CastClosestCallback(b3ShapeId shapeId, b3Vec3 point, b3Vec3 normal, float fraction, ulong materialId,
                                            int triangleIndex, int childIndex, void* context)
    {
#endif
        CastClosestContext* rayContext = (CastClosestContext*)context;
        rayContext->shapeId = shapeId;
        rayContext->point = point;
        rayContext->normal = normal;
        rayContext->fraction = fraction;
        rayContext->materialId = materialId;
        rayContext->childIndex = childIndex;
        rayContext->triangleIndex = triangleIndex;
        rayContext->hit = true;
        return fraction;
    }

    public static MechanicalEnergy MeasureEnergy(b3WorldId worldId, b3BodyId* bodyIds, int count)
    {
        b3Vec3 gravity = b3World_GetGravity(worldId);
        MechanicalEnergy energy = default;
        for (int i = 0; i < count; ++i)
        {
            b3MassData massData = b3Body_GetMassData(bodyIds[i]);
            b3Vec3 v = b3Body_GetLinearVelocity(bodyIds[i]);
            b3Vec3 w = b3InvRotateVector(b3Body_GetRotation(bodyIds[i]), b3Body_GetAngularVelocity(bodyIds[i]));
            energy.linear += 0.5f * massData.mass * b3Dot(v, v);
            energy.angular += 0.5f * b3Dot(w, b3MulMV(massData.inertia, w));
            energy.potential -= massData.mass * b3Dot(gravity, b3ToVec3(b3Body_GetWorldCenter(bodyIds[i])));
        }
        return energy;
    }

    public static MechanicalEnergy MeasureEnergy(b3WorldId worldId, b3BodyId[] bodyIds, int count)
    {
        fixed (b3BodyId* p = bodyIds) return MeasureEnergy(worldId, p, count);
    }

    /// <summary>Sokol.NET logger (never Console).</summary>
    public static void Log(string message) => SampleHost.Log(message);
}
