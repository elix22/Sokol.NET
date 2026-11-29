// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of samples/sample_vehicle.cpp

using System.Runtime.CompilerServices;

namespace Box3DSamples.Samples.Vehicle;

// A horse drawn wagon on tire joints. The chassis is the only body. Each wheel casts a disc at the
// ground and, where it finds some, holds a tire joint between that ground body and the chassis. The
// front axle is a turntable that swings about the kingbolt. The horse is a box standing on the ground
// between the shafts, which hinge at the front gear and rest on its back. It pulls with a capped force
// at the kingbolt along the shafts.
//
// W/S change gait, A/D steer, Space brakes. With the gait at halt the brake is on. S at halt backs the
// wagon. T toggles a camera that follows the wagon.
//
// The axles are capsules on the chassis, so a tipped wagon lies on its running gear. The front axle
// capsule stays straight ahead on the body and does not swing with the turntable. Rebuilding it
// while steering would churn the shapes every step.
//
// The wagon itself lives in shared/wagon.c so the vehicle unit tests run the same code.
public unsafe class WagonSample : Sample
{
    public const ulong m_wagonBit = 0x4000000000000000ul;

    // ImGui::PushID( gait ) around the per gait sliders: the facade takes the id from a "##" suffix instead
    static readonly string[] s_gaitSpeedLabels = MakeGaitLabels("Speed");
    static readonly string[] s_gaitDraftLabels = MakeGaitLabels("Draft");
    static readonly string[] s_wheelNames = { "front left", "front right", "rear left", "rear right" };

    static string[] MakeGaitLabels(string label)
    {
        string[] labels = new string[(int)e_wagonGaitCount];
        for (int i = 0; i < labels.Length; ++i)
        {
            labels[i] = label + "##" + i;
        }
        return labels;
    }

    public WagonSample(SampleContext context) : base(context)
    {
        if (context.restart == false)
        {
            m_camera.SetView(20.0f, 20.0f, 12.0f, V3(0.0f, 1.0f, 0.0f));
        }

        m_tuning = GetDefaultWagonTuning();
        m_gait = e_wagonHalt;
        m_steerInput = 0.0f;
        m_mass = 700.0f;

        AddGroundBox(200.0f);
        CreateSlopes();
        CreateCurb();
        CreateRockField();
        CreateLooseBoxes();
        CreateWaveTerrain();
        CreateLogs();

        CreateWagonBody();

        // Cylinders along their y axis, which the wheel transform turns onto the axle
        ref WagonWheel front = ref m_wagon.wheels[(int)e_wagonFrontLeft];
        ref WagonWheel rear = ref m_wagon.wheels[(int)e_wagonRearLeft];
        m_frontWheelHull = b3CreateCylinder(2.0f * front.halfWidth, front.radius, -front.halfWidth, 16);
        m_rearWheelHull = b3CreateCylinder(2.0f * rear.halfWidth, rear.radius, -rear.halfWidth, 16);
    }

    public override void Dispose()
    {
        if (m_frontWheelHull != null)
        {
            b3DestroyHull(m_frontWheelHull);
            m_frontWheelHull = null;
        }
        if (m_rearWheelHull != null)
        {
            b3DestroyHull(m_rearWheelHull);
            m_rearWheelHull = null;
        }
        if (m_waveMesh != null)
        {
            b3DestroyMesh(m_waveMesh);
            m_waveMesh = null;
        }

        if (m_camera.m_thirdPerson)
        {
            ToggleThirdPerson();
        }

        base.Dispose();
    }

    void CreateWagonBody()
    {
        WagonDef def = GetDefaultWagonDef();
        def.position = V3(0.0f, 0.1f, 0.0f);
        def.mass = m_mass;
        def.categoryBits = m_wagonBit;
        def.tuning = m_tuning;
        m_wagon = CreateWagon(m_worldId, in def);
    }

    // Ramps up to a plateau and back down, side by side. A 10 percent grade, then steeper up to 45 degrees.
    void CreateSlopes()
    {
        float degrees = B3_PI / 180.0f;
        float* angles = stackalloc float[5] { MathF.Atan(0.1f), 15.0f * degrees, 25.0f * degrees, 35.0f * degrees, 45.0f * degrees };
        for (int i = 0; i < 5; ++i)
        {
            CreateSlope(angles[i], 20.0f + 14.0f * (float)i);
        }
    }

    void CreateSlope(float angle, float z)
    {
        float rise = 4.0f;
        float run = rise / MathF.Tan(angle);
        float halfSlope = 0.5f * MathF.Sqrt(run * run + rise * rise);
        float halfDepth = 0.5f;
        float halfWidth = 6.0f;
        float plateau = 20.0f;
        float start = 25.0f;

        b3ShapeDef shapeDef = b3DefaultShapeDef();

        // The slab's top face runs from the ground to the plateau
        b3Vec3 up = V3(-MathF.Sin(angle), MathF.Cos(angle), 0.0f);
        b3BoxHull slab = b3MakeBoxHull(halfSlope, halfDepth, halfWidth);

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "slope up";
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, angle);
            b3Vec3 center = b3MulSub(V3(start + 0.5f * run, 0.5f * rise, z), halfDepth, up);
            bodyDef.position = V3(center.x, center.y, center.z);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in slab._base);
        }

        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "plateau";
            bodyDef.position = V3(start + run + 0.5f * plateau, 0.5f * rise, z);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3BoxHull box = b3MakeBoxHull(0.5f * plateau, 0.5f * rise, halfWidth);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }

        {
            b3Vec3 downUp = V3(MathF.Sin(angle), MathF.Cos(angle), 0.0f);
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "slope down";
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisZ, -angle);
            b3Vec3 center = b3MulSub(V3(start + 1.5f * run + plateau, 0.5f * rise, z), halfDepth, downUp);
            bodyDef.position = V3(center.x, center.y, center.z);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in slab._base);
        }
    }

    // A 10 cm step up across the road
    void CreateCurb()
    {
        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "curb";
        bodyDef.position = V3(15.0f, 0.05f, -15.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3BoxHull box = b3MakeBoxHull(10.0f, 0.05f, 6.0f);
        b3CreateHullShape(bodyId, in shapeDef, in box._base);
    }

    // Small static rocks, about the size a wagon wheel rolls over
    void CreateRockField()
    {
        g_randomSeed = 42;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        for (int i = 0; i < 80; ++i)
        {
            float x = RandomFloatRange(-45.0f, -25.0f);
            float z = RandomFloatRange(-6.0f, 6.0f);
            float size = RandomFloatRange(0.06f, 0.14f);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "rock";
            bodyDef.position = V3(x, 0.25f * size, z);
            b3Vec3 axis = b3Normalize(V3(RandomFloat(), RandomFloat() + 1.5f, RandomFloat()));
            bodyDef.rotation = b3MakeQuatFromAxisAngle(axis, RandomFloatRange(-B3_PI, B3_PI));
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3BoxHull box = b3MakeBoxHull(size, 0.5f * size, 0.8f * size);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }
    }

    // Light crates a wheel can rest on or push aside
    void CreateLooseBoxes()
    {
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        shapeDef.density = 150.0f;
        b3BoxHull box = b3MakeBoxHull(0.4f, 0.1f, 0.4f);

        for (int i = 0; i < 4; ++i)
        {
            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.type = b3_dynamicBody;
            bodyDef.name = "crate";
            bodyDef.position = V3(8.0f + 2.5f * (float)i, 0.1f, (i & 1) != 0 ? 0.725f : -0.725f);
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
            b3CreateHullShape(bodyId, in shapeDef, in box._base);
        }
    }

    // Rolling ground south of the start. Two crossed waves on a plateau that ramps up from the flat
    // ground at its border, so the wagon can drive on and off anywhere.
    public const float m_waveLengthX = 60.0f;
    public const float m_waveLengthZ = 30.0f;
    public const float m_waveCell = 0.5f;
    public const float m_waveAmplitude = 1.2f;

    static float WaveHeight(float u, float v)
    {
        float ramp = 5.0f;
        float rx = b3ClampFloat(b3MinFloat(u, m_waveLengthX - u) / ramp, 0.0f, 1.0f);
        float rz = b3ClampFloat(b3MinFloat(v, m_waveLengthZ - v) / ramp, 0.0f, 1.0f);
        float edge = rx * rx * (3.0f - 2.0f * rx) * rz * rz * (3.0f - 2.0f * rz);

        float twoPi = 2.0f * B3_PI;
        float swell = MathF.Sin(twoPi * u / 26.0f) * MathF.Sin(twoPi * v / 18.0f);
        float chop = MathF.Sin(twoPi * (u / 11.0f + v / 14.0f));
        return m_waveAmplitude * edge * (0.5f + 0.3f * swell + 0.2f * chop);
    }

    void CreateWaveTerrain()
    {
        int xCount = (int)(m_waveLengthX / m_waveCell);
        int zCount = (int)(m_waveLengthZ / m_waveCell);

        b3Vec3[] vertices = new b3Vec3[(xCount + 1) * (zCount + 1)];
        int vertexCount = 0;
        for (int ix = 0; ix <= xCount; ++ix)
        {
            for (int iz = 0; iz <= zCount; ++iz)
            {
                float u = m_waveCell * ix;
                float v = m_waveCell * iz;
                vertices[vertexCount++] = V3(u, WaveHeight(u, v), v);
            }
        }

        int[] indices = new int[6 * xCount * zCount];
        int indexCount = 0;
        for (int ix = 0; ix < xCount; ++ix)
        {
            for (int iz = 0; iz < zCount; ++iz)
            {
                int i00 = ix * (zCount + 1) + iz;
                int i01 = i00 + 1;
                int i10 = i00 + zCount + 1;
                int i11 = i10 + 1;
                indices[indexCount++] = i00;
                indices[indexCount++] = i01;
                indices[indexCount++] = i10;
                indices[indexCount++] = i10;
                indices[indexCount++] = i01;
                indices[indexCount++] = i11;
            }
        }

        fixed (b3Vec3* vertexPtr = vertices)
        fixed (int* indexPtr = indices)
        {
            b3MeshDef meshDef = default;
            meshDef.vertices = vertexPtr;
            meshDef.indices = indexPtr;
            meshDef.vertexCount = vertexCount;
            meshDef.triangleCount = indexCount / 3;
            meshDef.useMedianSplit = true;
            m_waveMesh = b3CreateMesh(in meshDef, ref Unsafe.NullRef<int>(), 0);
        }

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.name = "waves";
        bodyDef.position = V3(-30.0f, 0.0f, -65.0f);
        b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);
        b3ShapeDef shapeDef = b3DefaultShapeDef();
        b3CreateMeshShape(bodyId, in shapeDef, in *m_waveMesh, b3Vec3_one);

        // Rocks on the same body, each centered on the surface so about half of it is buried
        g_randomSeed = 7;
        b3Vec3* points = stackalloc b3Vec3[16];
        for (int i = 0; i < 75; ++i)
        {
            float u = RandomFloatRange(6.0f, m_waveLengthX - 6.0f);
            float v = RandomFloatRange(6.0f, m_waveLengthZ - 6.0f);
            float size = RandomFloatRange(0.1f, 0.35f);

            // About a third are boulders at twice the size
            if (RandomFloatRange(0.0f, 1.0f) < 0.3f)
            {
                size *= 2.0f;
            }
            b3Vec3 radii = V3(size, RandomFloatRange(0.5f, 0.9f) * size, RandomFloatRange(0.6f, 1.0f) * size);

            for (int j = 0; j < 16; ++j)
            {
                b3Vec3 d = b3Normalize(RandomVec3Uniform(-1.0f, 1.0f));
                points[j] = V3(radii.x * d.x, radii.y * d.y, radii.z * d.z);
            }

            b3HullData* hull = b3CreateHull(in points[0], 16, 16);
            if (hull == null)
            {
                continue;
            }

            b3Vec3 axis = b3Normalize(RandomVec3Uniform(-1.0f, 1.0f));
            b3Quat rotation = b3MakeQuatFromAxisAngle(axis, RandomFloatRange(-0.4f, 0.4f));
            rotation = b3MulQuat(b3MakeQuatFromAxisAngle(b3Vec3_axisY, RandomFloatRange(-B3_PI, B3_PI)), rotation);
            b3Transform transform = T(V3(u, WaveHeight(u, v), v), rotation);

            b3CreateTransformedHullShape(bodyId, in shapeDef, in *hull, transform, b3Vec3_one);
            b3DestroyHull(hull);
        }
    }

    // Felled logs left across the road ahead of the crates, thin trimmings up to trunks
    void CreateLogs()
    {
        g_randomSeed = 11;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        for (int i = 0; i < 10; ++i)
        {
            float radius = RandomFloatRange(0.06f, 0.22f);
            float halfLength = RandomFloatRange(1.5f, 3.0f);

            b3BodyDef bodyDef = b3DefaultBodyDef();
            bodyDef.name = "log";
            bodyDef.position = V3(30.0f + 3.0f * (float)i + RandomFloatRange(-0.5f, 0.5f), radius, RandomFloatRange(-0.8f, 0.8f));
            bodyDef.rotation = b3MakeQuatFromAxisAngle(b3Vec3_axisY, RandomFloatRange(-0.35f, 0.35f));
            b3BodyId bodyId = b3CreateBody(m_worldId, in bodyDef);

            b3Capsule capsule = new b3Capsule { center1 = V3(0.0f, 0.0f, -halfLength), center2 = V3(0.0f, 0.0f, halfLength), radius = radius };
            b3CreateCapsuleShape(bodyId, in shapeDef, in capsule);
        }
    }

    public override void Keyboard(int key, int action, int mods)
    {
        if (action != ACTION_PRESS)
        {
            return;
        }

        if (key == KEY_T)
        {
            ToggleThirdPerson();
        }

        if (m_camera.m_thirdPerson)
        {
            if (key == KEY_W)
            {
                m_gait = (WagonGait)b3MinInt((int)m_gait + 1, (int)e_wagonGaitCount - 1);
            }
            else if (key == KEY_S)
            {
                m_gait = (WagonGait)b3MaxInt((int)m_gait - 1, (int)e_wagonBack);
            }
        }
        else
        {
            m_gait = e_wagonHalt;
        }
    }

    public override bool DrawControls()
    {
        bool changed = false;
        bool rebuild = false;

        // The wheel mounts and axles are placed from the travel, so a new travel rebuilds the wagon
        rebuild |= UI.SliderFloat("Travel", ref m_tuning.suspensionTravel, 0.01f, 0.4f, "%.3f m");
        UI.SetItemTooltip("Suspension travel from full compression to full extension. Rebuilds the wagon.");
        changed |= UI.SliderFloat("Rest Length", ref m_tuning.suspensionRestLength, 0.0f, 0.5f, "%.3f m");
        UI.SetItemTooltip("Spring length at zero force, measured like the travel. Longer than the travel preloads " +
                          "the spring, so the wagon rides higher on a softer spring.");
        changed |= UI.SliderFloat("Spring Hertz", ref m_tuning.suspensionHertz, 0.5f, 10.0f, "%.1f");
        UI.SetItemTooltip("Suspension spring stiffness as a natural frequency. Lower is softer over bumps.");
        changed |= UI.SliderFloat("Rebound Damping", ref m_tuning.suspensionDampingRatio, 0.0f, 2.0f, "%.2f");
        UI.SetItemTooltip("Damping ratio while the wheel extends. Higher stops the wagon bouncing after a bump.");
        changed |= UI.SliderFloat("Bump Damping", ref m_tuning.bumpDampingRatio, 0.0f, 2.0f, "%.2f");
        UI.SetItemTooltip("Damping ratio while the wheel compresses. Lower lets a wheel climb an edge without " +
                          "slamming the chassis up.");
        changed |= UI.SliderFloat("Max Spring Force", ref m_tuning.maxSuspensionForce, 0.1f, 4.0f, "%.2f W");
        UI.SetItemTooltip("Cap on each wheel's spring and damper force, as a multiple of the wagon weight.");
        changed |= UI.SliderFloat("Stop Hertz", ref m_tuning.bumpStopHertz, 0.0f, 30.0f, "%.1f");
        UI.SetItemTooltip("Bump stop stiffness past full compression. Zero is a rigid stop. Softer lets a wheel " +
                          "sink into a rock on a hard hit instead of throwing the wagon.");
        changed |= UI.SliderFloat("Stop Damping", ref m_tuning.bumpStopDampingRatio, 0.0f, 2.0f, "%.2f");
        UI.SetItemTooltip("Damping ratio of the soft bump stop. Unused when Stop Hertz is zero.");
        changed |= UI.SliderFloat("Lateral Friction", ref m_tuning.lateralFriction, 0.0f, 1.5f, "%.2f");
        UI.SetItemTooltip("Tire grip along the axle. Lower slides sooner in a turn instead of tipping.");
        changed |= UI.SliderFloat("Rolling Friction", ref m_tuning.rollingFriction, 0.0f, 1.5f, "%.2f");
        UI.SetItemTooltip("Tire grip along the rolling direction. Limits braking.");
        changed |= UI.SliderFloat("Rolling Resistance", ref m_tuning.rollingResistance, 0.0f, 0.2f, "%.3f");
        UI.SetItemTooltip("Drag of a free rolling wheel as a fraction of its load.");
        changed |= UI.SliderFloat("Brake Force", ref m_tuning.brakeForce, 0.0f, 1.0f, "%.2f W");
        UI.SetItemTooltip("Brake on each rear wheel, as a multiple of the wagon weight. The tire grip still caps it.");
        changed |= UI.SliderFloat("Tire Force Height", ref m_tuning.tireForceHeight, 0.0f, 0.6f, "%.2f m");
        UI.SetItemTooltip("Height above the contact where tire friction acts on the chassis. Zero is physical. " +
                          "Raising it reduces body roll in turns.");
        changed |= UI.SliderFloat("Draft Gain", ref m_tuning.draftGain, 0.5f, 20.0f, "%.1f");
        UI.SetItemTooltip("How hard the horse pulls per m/s of speed short of the gait speed.");
        changed |= UI.SliderFloat("Holdback", ref m_tuning.holdback, 0.0f, 0.5f, "%.2f W");
        UI.SetItemTooltip("Most the horse can hold back or push the wagon backward, as a multiple of the wagon " +
                          "weight.");
        changed |= UI.SliderFloat("Strain Draft", ref m_tuning.strainDraft, 0.0f, 1.5f, "%.2f W");
        UI.SetItemTooltip("Pull of a horse that digs in when the wagon stalls, as a multiple of the wagon weight. " +
                          "Below the gait draft it does nothing.");
        changed |= UI.SliderFloat("Strain Speed", ref m_tuning.strainSpeed, 0.0f, 3.0f, "%.2f m/s");
        UI.SetItemTooltip("Pulling forward below this speed counts as stalled and the horse strains.");
        changed |= UI.SliderFloat("Strain Duration", ref m_tuning.strainDuration, 0.0f, 10.0f, "%.1f s");
        UI.SetItemTooltip("How long the horse can strain before it is spent. Zero turns straining off.");
        changed |= UI.SliderFloat("Strain Recovery", ref m_tuning.strainRecovery, 0.0f, 30.0f, "%.1f s");
        UI.SetItemTooltip("Rest time to recover a full strain. A spent horse cannot strain again until fully " +
                          "recovered.");
        changed |= UI.SliderFloat("Max Lateral Accel", ref m_tuning.maxLateralAcceleration, 0.05f, 2.0f, "%.2f g");
        UI.SetItemTooltip("Hardest turn the horse will take. Narrows the steering limit as speed rises.");

        float degrees = 180.0f / B3_PI;
        float steerRate = m_tuning.steerRate * degrees;
        if (UI.SliderFloat("Steer Rate", ref steerRate, 5.0f, 180.0f, "%.0f deg/s"))
        {
            m_tuning.steerRate = steerRate / degrees;
            changed = true;
        }
        UI.SetItemTooltip("How fast the front gear turns toward the steering input.");

        float maxSteer = m_tuning.maxSteer * degrees;
        if (UI.SliderFloat("Cramp Limit", ref maxSteer, 5.0f, 80.0f, "%.0f deg"))
        {
            m_tuning.maxSteer = maxSteer / degrees;
            changed = true;
        }
        UI.SetItemTooltip("Most the front gear can turn about the kingbolt, at low speed.");

        float groundAngle = m_tuning.maxGroundAngle * degrees;
        if (UI.SliderFloat("Max Ground Angle", ref groundAngle, 10.0f, 89.0f, "%.0f deg"))
        {
            m_tuning.maxGroundAngle = groundAngle / degrees;
            changed = true;
        }
        UI.SetItemTooltip("Steepest wheel hit treated as ground the wheel can climb. Steeper hits are walls.");

        changed |= UI.SliderFloat("Anti Roll Torque", ref m_tuning.maxRollTorque, 0.0f, 4.0f, "%.2f W*T");
        UI.SetItemTooltip("Cap on the parallel joint that holds the wagon level across the ground, as a multiple " +
                          "of weight times half track, the moment gravity gives against tipping. Zero is off.");
        changed |= UI.SliderFloat("Anti Roll Hertz", ref m_tuning.rollHertz, 0.1f, 10.0f, "%.1f");
        UI.SetItemTooltip("Stiffness of the anti roll joint as a natural frequency.");
        changed |= UI.SliderFloat("Anti Roll Damping", ref m_tuning.rollDampingRatio, 0.0f, 2.0f, "%.2f");
        UI.SetItemTooltip("Damping ratio of the anti roll joint. It damps pitch rate as well as roll.");

        changed |= UI.SliderFloat("Horse Pitch Hertz", ref m_tuning.horsePitchHertz, 0.0f, 10.0f, "%.1f");
        UI.SetItemTooltip("How fast the shafts and the horse's body follow the ground under its hooves. " +
                          "Zero snaps to the ground.");
        changed |= UI.SliderFloat("Horse Pitch Damping", ref m_tuning.horsePitchDampingRatio, 0.0f, 2.0f, "%.2f");
        UI.SetItemTooltip("Damping ratio of the horse pitch. Below one the shafts bob after a step.");

        for (int gait = (int)e_wagonBack; gait < (int)e_wagonGaitCount; ++gait)
        {
            if (gait == (int)e_wagonHalt)
            {
                continue;
            }

            UI.Text("%s", g_wagonGaitNames[gait]);
            float minSpeed = gait == (int)e_wagonBack ? -3.0f : 0.5f;
            float maxSpeed = gait == (int)e_wagonBack ? -0.2f : 20.0f;

            // C: &m_tuning.gaitSpeed[gait] - a ref into the tuning's fixed buffers, pinned for the call
            fixed (float* gaitSpeed = m_tuning.gaitSpeed)
            {
                changed |= UI.SliderFloat(s_gaitSpeedLabels[gait], ref gaitSpeed[gait], minSpeed, maxSpeed, "%.1f m/s");
            }
            UI.SetItemTooltip("Speed the horse holds at this gait.");
            fixed (float* draft = m_tuning.draft)
            {
                changed |= UI.SliderFloat(s_gaitDraftLabels[gait], ref draft[gait], 0.0f, 1.0f, "%.2f W");
            }
            UI.SetItemTooltip("Most the horse pulls forward at this gait, as a multiple of the wagon weight.");
        }

        if (changed)
        {
            SetWagonTuning(ref m_wagon, in m_tuning);
        }

        // The mass is fixed at creation, so a new mass rebuilds the wagon where it stands
        rebuild |= UI.SliderFloat("Mass", ref m_mass, 200.0f, 4000.0f, "%.0f kg");
        UI.SetItemTooltip("Wagon mass. Forces given in W scale with it. Rebuilds the wagon where it stands.");
        if (rebuild)
        {
            b3WorldTransform transform = b3Body_GetTransform(m_wagon.chassisId);
            DestroyWagon(ref m_wagon);
            CreateWagonBody();
            b3Body_SetTransform(m_wagon.chassisId, transform.p, transform.q);
        }

        int gaitIndex = (int)m_gait;
        if (UI.Combo("Gait", ref gaitIndex, g_wagonGaitNames, (int)e_wagonGaitCount))
        {
            m_gait = (WagonGait)gaitIndex;
        }
        UI.SetItemTooltip("Horse gait. W and S step it in third person. Halt sets the brake.");

        bool thirdPerson = m_camera.m_thirdPerson;
        if (UI.Checkbox("Third Person (T)", ref thirdPerson))
        {
            ToggleThirdPerson();
        }
        UI.SetItemTooltip("Camera follows the wagon and the keys drive it.");

        return true;
    }

    public override void Step()
    {
        m_steerInput = 0.0f;

        if (m_camera.m_thirdPerson)
        {
            m_steerInput += IsKeyDown(KEY_A) ? m_tuning.maxSteer : 0.0f;
            m_steerInput -= IsKeyDown(KEY_D) ? m_tuning.maxSteer : 0.0f;
        }

        WagonInput input;
        input.gait = m_gait;
        input.steer = m_steerInput;
        input.brake = m_gait == e_wagonHalt || IsKeyDown(KEY_SPACE);

        // The draft force accumulates until the world steps, so only update on a step that runs
        bool stepping = m_context.pause == false || m_context.singleStep > 0;
        float timeStep = m_context.hertz > 0.0f ? 1.0f / m_context.hertz : 0.0f;
        if (stepping && timeStep > 0.0f)
        {
            UpdateWagon(ref m_wagon, input, timeStep);
        }

        base.Step();

        if (stepping && timeStep > 0.0f)
        {
            UpdateWagonResults(ref m_wagon, timeStep);
        }

        if (m_camera.m_thirdPerson)
        {
            m_camera.m_pivot = b3Body_GetPosition(m_wagon.chassisId);
            m_camera.UpdateTransform();
        }
    }

    void DrawWagon()
    {
        for (int i = 0; i < (int)e_wagonWheelCount; ++i)
        {
            ref WagonWheel wheel = ref m_wagon.wheels[i];
            b3WorldTransform wheelTransform = GetWagonWheelTransform(in m_wagon, i);
            b3HullData* hull = wheel.steered ? m_frontWheelHull : m_rearWheelHull;

            b3HexColor color = b3_colorPeru;
            if (wheel.grounded == false)
            {
                color = b3_colorGray;
            }
            else if (wheel.saturated)
            {
                color = b3_colorRed;
            }

            DrawHull(wheelTransform, in *hull, MakeColor(color));

            if (wheel.grounded)
            {
                DrawPoint(wheel.contactPoint, 6.0f, MakeColor(b3_colorYellow));
            }
        }

        // Front gear: the axle between the front hubs and a cross at the kingbolt
        b3Pos left = GetWagonWheelTransform(in m_wagon, (int)e_wagonFrontLeft).p;
        b3Pos right = GetWagonWheelTransform(in m_wagon, (int)e_wagonFrontRight).p;
        DrawLine(left, right, MakeColor(b3_colorSaddleBrown));
        b3Pos kingbolt = GetWagonKingbolt(in m_wagon);
        DrawCross(kingbolt, 0.15f, MakeColor(b3_colorOrange));

        // Shafts hinge at the front gear and rest in the tugs on the horse's back
        b3WorldTransform horse = m_wagon.horseTransform;
        b3Vec3 side = b3RotateVector(horse.q, b3Vec3_axisZ);
        float shaftSpacing = 0.35f;
        for (int i = 0; i < 2; ++i)
        {
            float s = i == 0 ? shaftSpacing : -shaftSpacing;
            b3Pos a = b3OffsetPos(kingbolt, b3MulSV(s, side));
            b3Pos b = b3OffsetPos(a, b3MulSV(m_wagon.shaftLength, m_wagon.shaftDirection));
            DrawLine(a, b, MakeColor(b3_colorSienna));
        }

        b3Pos tug = GetWagonTug(in m_wagon);
        DrawCross(tug, 0.1f, MakeColor(b3_colorOrange));

        // The horse's body on legs about 0.8 m long, pitched to its hooves
        b3Vec3 horseSize = V3(2.2f, 1.5f, 0.6f);
        b3Pos horseCenter = b3TransformWorldPoint(horse, V3(0.0f, 0.8f + 0.5f * horseSize.y, 0.0f));
        DrawCube(T(horseCenter, horse.q), horseSize, MakeColorAlpha(b3_colorTan, 0.6f));

        for (int i = 0; i < 2; ++i)
        {
            b3HexColor color = m_wagon.hoofGrounded[i] ? b3_colorYellow : b3_colorGray;
            DrawPoint(m_wagon.hooves[i], 6.0f, MakeColor(color));
        }

        // Draft force at the kingbolt, scaled by the wagon weight
        if (m_wagon.draftForce != 0.0f)
        {
            b3Vec3 draft = b3MulSV(2.0f * m_wagon.draftForce / m_wagon.weight, m_wagon.shaftDirection);
            DrawArrow(kingbolt, b3OffsetPos(kingbolt, draft), MakeColor(b3_colorCyan));
        }
    }

    public override void Render()
    {
        base.Render();

        DrawWagon();

        float degrees = 180.0f / B3_PI;
        bool awake = b3Body_IsAwake(m_wagon.chassisId);
        DrawTextLine("gait = %s, speed = %.2f m/s, steer = %.1f deg (limit %.1f), draft = %.2f W, brake = %s, %s",
                     g_wagonGaitNames[(int)m_wagon.gait], m_wagon.speed, m_wagon.steer * degrees, m_wagon.steerLimit * degrees,
                     m_wagon.draftForce / m_wagon.weight, m_wagon.brake ? "on" : "off", awake ? "awake" : "asleep");
        DrawTextLine("strain = %.0f%%, used %.1f of %.1f s%s", 100.0f * m_wagon.strain, m_wagon.strainTime,
                     m_tuning.strainDuration, m_wagon.strainSpent ? ", spent" : "");
        DrawTextLine("shaft pitch = %.1f deg (target %.1f)%s", m_wagon.shaftPitch * degrees,
                     m_wagon.targetShaftPitch * degrees,
                     m_wagon.hoofGrounded[0] || m_wagon.hoofGrounded[1] ? "" : ", horse off the ground");
        if (b3Joint_IsValid(m_wagon.rollJointId))
        {
            float maxTorque = m_tuning.maxRollTorque * m_wagon.weight * m_wagon.halfTrack;
            DrawTextLine("anti roll torque = %.0f of %.0f N*m", m_wagon.rollTorque, maxTorque);
        }

        for (int i = 0; i < (int)e_wagonWheelCount; ++i)
        {
            ref WagonWheel wheel = ref m_wagon.wheels[i];
            if (wheel.grounded == false)
            {
                DrawTextLine("%-11s  in the air", s_wheelNames[i]);
                continue;
            }

            float compression = m_tuning.suspensionTravel - wheel.suspensionLength;
            DrawTextLine("%-11s  compression %5.1f cm  N %6.0f  lateral %6.0f  rolling %6.0f  %s", s_wheelNames[i],
                         100.0f * compression, wheel.normalForce, wheel.lateralForce, wheel.rollingForce,
                         wheel.saturated ? "saturated" : "");
        }
    }

    Wagon m_wagon;
    WagonTuning m_tuning;
    WagonGait m_gait;
    float m_steerInput;
    float m_mass;
    b3HullData* m_frontWheelHull;
    b3HullData* m_rearWheelHull;
    b3MeshData* m_waveMesh;
}

static class SampleVehicleRegistration
{
#pragma warning disable CA2255
    [ModuleInitializer]
    internal static void Register()
    {
        SampleRegistry.RegisterSample("Vehicle", "Wagon", c => new WagonSample(c));
    }
#pragma warning restore CA2255
}
