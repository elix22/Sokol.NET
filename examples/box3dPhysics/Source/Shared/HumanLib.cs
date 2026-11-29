// SPDX-FileCopyrightText: 2026 Erin Catto
// SPDX-License-Identifier: MIT
// C# port of shared/human.h + human.c (Box3D samples): the ragdoll used by the samples, benchmarks and
// determinism tests.

using System.Runtime.CompilerServices;
using static Sokol.Box3D.b3BodyType;
using static Sokol.Box3D.b3JointType;
using static Box3DSamples.BoneId;

namespace Box3DSamples;

public enum BoneId
{
    bone_pelvis,
    bone_spine_01,
    bone_spine_03,
    bone_neck,
    bone_thigh_l,
    bone_calf_l,
    bone_thigh_r,
    bone_calf_r,
    bone_upper_arm_l,
    bone_lower_arm_l,
    bone_upper_arm_r,
    bone_lower_arm_r,
    bone_count,
}

public struct Bone
{
    public b3BodyId bodyId;
    public b3JointId jointId;
    public b3BodyId anchorId;
    public b3JointId anchorJointId;
    public b3Transform localFrameA;
    public b3Transform localFrameB;
    public b3Transform referenceFrame;
    public b3JointType jointType;
    public float swingLimit;
    public b3Vec2 twistLimit;
    public float jointFriction;
    public int parentIndex;
}

[InlineArray( (int)bone_count )]
public struct BoneArray12
{
    private Bone _e;
}

[InlineArray( HumanLib.FILTER_JOINT_COUNT )]
public struct b3JointIdArray9
{
    private b3JointId _e;
}

// This must be zero initialized
public struct Human
{
    public BoneArray12 bones;
    public b3JointIdArray9 filterJoints;
    public int filterJointCount;
    public float frictionTorque;
    public bool isSpawned;
}

public static unsafe class HumanLib
{
    public const int FILTER_JOINT_COUNT = 9;

    private static b3Transform XF( float px, float py, float pz, float qx, float qy, float qz, float qs )
    {
        return T( V3( px, py, pz ), Q( qx, qy, qz, qs ) );
    }

    private static b3Capsule Capsule( float x1, float y1, float z1, float x2, float y2, float z2, float radius )
    {
        b3Capsule c;
        c.center1 = V3( x1, y1, z1 );
        c.center2 = V3( x2, y2, z2 );
        c.radius = radius;
        return c;
    }

    public static void CreateHuman( ref Human human, b3WorldId worldId, b3Pos position, float frictionTorque, float hertz,
                                    float dampingRatio, int groupIndex, void* userData, bool colorize )
    {
        B3_ASSERT( human.isSpawned == false );

        for ( int i = 0; i < (int)bone_count; ++i )
        {
            human.bones[i].bodyId = b3_nullBodyId;
            human.bones[i].anchorId = b3_nullBodyId;
            human.bones[i].jointId = b3_nullJointId;
            human.bones[i].jointFriction = 1.0f;
            human.bones[i].parentIndex = -1;
        }

        for ( int i = 0; i < FILTER_JOINT_COUNT; ++i )
        {
            human.filterJoints[i] = b3_nullJointId;
        }

        human.frictionTorque = frictionTorque;

        b3BodyDef bodyDef = b3DefaultBodyDef();
        bodyDef.type = b3_dynamicBody;
        bodyDef.userData = userData;

        b3ShapeDef shapeDef = b3DefaultShapeDef();
        float defaultDensity = shapeDef.density;

        uint shirtColor = (uint)b3HexColor.b3_colorMediumTurquoise;
        uint pantColor = (uint)b3HexColor.b3_colorDodgerBlue;
        uint* skinColors = stackalloc uint[4] { (uint)b3HexColor.b3_colorNavajoWhite, (uint)b3HexColor.b3_colorLightYellow,
                                                (uint)b3HexColor.b3_colorPeru, (uint)b3HexColor.b3_colorTan };
        uint skinColor = skinColors[groupIndex % 4];

        {
            ref Bone bone = ref human.bones[(int)bone_pelvis];
            bone.parentIndex = -1;

            bodyDef.name = "pelvis";
            bone.referenceFrame = XF( 0.000000f, 0.996219f, -0.023868f, 1.000000f, 0.000000f, 0.000000f, 0.000000f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? pantColor : 0;

            shapeDef.baseMaterial.friction = 0.6f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( 0.040000f, 0.000001f, 0.000000f, -0.040000f, -0.000001f, 0.000000f, 0.150000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_spine_01];
            bone.parentIndex = (int)bone_pelvis;

            bodyDef.name = "spine_01";
            bone.referenceFrame = XF( 0.000000f, 1.017288f, -0.024882f, 1.000000f, 0.000000f, 0.000000f, 0.000000f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = -groupIndex;
            shapeDef.baseMaterial.customColor = colorize ? shirtColor : 0;

            shapeDef.baseMaterial.friction = 0.5f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( 0.029876f, -0.146581f, 0.006260f, -0.029876f, -0.146574f, 0.006260f, 0.145663f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( 0.000000f, -0.021069f, 0.001014f, -0.642737f, 0.000000f, 0.000000f, -0.766087f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.707107f, 0.000000f, 0.000000f, -0.707107f );
            bone.swingLimit = 35.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -17.5f * B3_DEG_TO_RAD, 17.5f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_spine_03];
            bone.parentIndex = (int)bone_spine_01;

            bodyDef.name = "spine_03";
            bone.referenceFrame = XF( 0.000000f, 1.267766f, -0.022320f, 1.000000f, 0.000000f, 0.000000f, 0.000000f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? shirtColor : 0;

            shapeDef.baseMaterial.friction = 0.5f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( 0.063996f, -0.117434f, -0.040199f, -0.063996f, -0.117432f, -0.040199f, 0.165004f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( 0.000000f, -0.250478f, -0.002562f, -0.642766f, 0.000000f, 0.000000f, -0.766063f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.707107f, 0.000000f, 0.000000f, -0.707107f );
            bone.swingLimit = 35.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -17.5f * B3_DEG_TO_RAD, 17.5f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_neck];
            bone.parentIndex = (int)bone_spine_03;

            bodyDef.name = "neck_01";
            bone.referenceFrame = XF( 0.000000f, 1.498783f, 0.024462f, 0.987879f, 0.000000f, 0.000000f, 0.155228f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? skinColor : 0;

            shapeDef.baseMaterial.friction = 0.2f;
            shapeDef.baseMaterial.rollingResistance = 0.05f;
            b3Capsule head = Capsule( 0.000000f, -0.212340f, 0.000000f, 0.000000f, -0.087340f, 0.000000f, 0.110000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in head );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( 0.000000f, -0.231017f, -0.046781f, -0.516157f, -0.000002f, 0.000003f, -0.856494f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.707108f, -0.000002f, 0.000002f, -0.707106f );
            bone.swingLimit = 30.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -17.5f * B3_DEG_TO_RAD, 17.5f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_thigh_l];
            bone.parentIndex = (int)bone_pelvis;

            bodyDef.name = "thigh_l";
            bone.referenceFrame = XF( 0.092175f, 0.971562f, -0.011177f, 0.471412f, 0.529510f, -0.499888f, -0.497495f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = -groupIndex;
            shapeDef.baseMaterial.customColor = colorize ? pantColor : 0;

            shapeDef.baseMaterial.friction = 0.6f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( -0.047269f, 0.000001f, 0.000000f, -0.379769f, 0.000005f, 0.000000f, 0.091539f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( 0.092175f, 0.024656f, -0.012691f, -0.460186f, -0.365368f, -0.637662f, 0.498118f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.499997f, -0.500003f, 0.500002f, 0.499998f );
            bone.swingLimit = 30.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -10.0f * B3_DEG_TO_RAD, 10.0f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_calf_l];
            bone.parentIndex = (int)bone_thigh_l;

            bodyDef.name = "calf_l";
            bone.referenceFrame = XF( 0.118720f, 0.534541f, -0.035362f, 0.521188f, 0.480597f, -0.546380f, -0.445935f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? pantColor : 0;

            shapeDef.baseMaterial.friction = 0.1f;
            shapeDef.baseMaterial.rollingResistance = 0.0f;
            b3Capsule shin = Capsule( -0.445000f, 0.000001f, 0.000000f, 0.005000f, -0.000001f, 0.000000f, 0.080000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in shin );

            shapeDef.density = 0.5f * defaultDensity;
            b3Capsule foot = Capsule( -0.456371f, 0.129321f, 0.000013f, -0.359977f, 0.014394f, 0.000013f, 0.070000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in foot );
            shapeDef.density = defaultDensity;

            bone.jointType = b3_revoluteJoint;
            bone.localFrameA = XF( -0.438494f, -0.000175f, 0.000000f, 0.344866f, -0.938652f, 0.000002f, -0.000008f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.008182f, -0.999967f, 0.000001f, -0.000007f );
            bone.twistLimit = V2( -30.0f * B3_DEG_TO_RAD, 30.0f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_thigh_r];
            bone.parentIndex = (int)bone_pelvis;

            bodyDef.name = "thigh_r";
            bone.referenceFrame = XF( -0.092175f, 0.971562f, -0.011177f, -0.497495f, 0.499888f, 0.529510f, -0.471412f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = -groupIndex;
            shapeDef.baseMaterial.customColor = colorize ? pantColor : 0;

            shapeDef.baseMaterial.friction = 0.6f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( 0.047269f, -0.000001f, 0.000000f, 0.379769f, -0.000005f, 0.000000f, 0.092587f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( -0.092175f, 0.024656f, -0.012691f, 0.380666f, 0.491846f, 0.488644f, -0.611889f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.500002f, 0.499998f, -0.499998f, 0.500002f );
            bone.swingLimit = 30.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -10.0f * B3_DEG_TO_RAD, 10.0f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_calf_r];
            bone.parentIndex = (int)bone_thigh_r;

            bodyDef.name = "calf_r";
            bone.referenceFrame = XF( -0.118720f, 0.534541f, -0.035362f, -0.445935f, 0.546380f, 0.480597f, -0.521188f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? pantColor : 0;

            shapeDef.baseMaterial.friction = 0.1f;
            shapeDef.baseMaterial.rollingResistance = 0.0f;
            b3Capsule shin = Capsule( 0.445000f, -0.000002f, 0.000003f, -0.005000f, 0.000000f, 0.000003f, 0.080000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in shin );

            shapeDef.density = 0.5f * defaultDensity;
            b3Capsule foot = Capsule( 0.369113f, -0.006830f, 0.000017f, 0.465507f, -0.121757f, 0.000017f, 0.070000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in foot );
            shapeDef.density = defaultDensity;

            bone.jointType = b3_revoluteJoint;
            bone.localFrameA = XF( 0.438494f, 0.000175f, 0.000000f, 0.000007f, 0.000005f, -0.344860f, -0.938654f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, 0.000006f, 0.000005f, 0.008188f, -0.999966f );
            bone.twistLimit = V2( -30.0f * B3_DEG_TO_RAD, 30.0f * B3_DEG_TO_RAD );
        }

        {
            ref Bone bone = ref human.bones[(int)bone_upper_arm_l];
            bone.parentIndex = (int)bone_spine_03;

            bodyDef.name = "upperarm_l";
            bone.referenceFrame = XF( 0.185817f, 1.443630f, 0.031306f, 0.560220f, -0.307179f, 0.366233f, -0.676512f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? shirtColor : 0;

            shapeDef.baseMaterial.friction = 0.6f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( 0.296038f, 0.004386f, -0.000794f, -0.016086f, 0.004384f, -0.016127f, 0.065000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( 0.185817f, -0.175865f, -0.053625f, -0.559466f, -0.213784f, -0.670199f, 0.438323f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.500953f, -0.502617f, -0.509318f, -0.486844f );
            bone.swingLimit = 45.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -20.0f * B3_DEG_TO_RAD, 20.0f * B3_DEG_TO_RAD );
            bone.jointFriction = 0.8f;
        }

        {
            ref Bone bone = ref human.bones[(int)bone_lower_arm_l];
            bone.parentIndex = (int)bone_upper_arm_l;

            bodyDef.name = "lowerarm_l";
            bone.referenceFrame = XF( 0.347683f, 1.193455f, 0.029378f, 0.406736f, -0.493012f, 0.089135f, -0.763911f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? skinColor : 0;

            shapeDef.baseMaterial.friction = 0.3f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( 0.312329f, -0.008256f, -0.016454f, 0.033153f, 0.008259f, -0.002741f, 0.060000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_revoluteJoint;
            bone.localFrameA = XF( 0.297979f, 0.000361f, 0.000000f, 0.916726f, 0.399352f, 0.000839f, -0.011456f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, 0.999922f, -0.003857f, 0.004659f, -0.010908f );
            bone.twistLimit = V2( -35.0f * B3_DEG_TO_RAD, 35.0f * B3_DEG_TO_RAD );
            bone.jointFriction = 0.06f;
        }

        {
            ref Bone bone = ref human.bones[(int)bone_upper_arm_r];
            bone.parentIndex = (int)bone_spine_03;

            bodyDef.name = "upperarm_r";
            bone.referenceFrame = XF( -0.185817f, 1.443630f, 0.031306f, 0.676512f, 0.366233f, 0.307179f, 0.560220f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? shirtColor : 0;

            shapeDef.baseMaterial.friction = 0.6f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( -0.300237f, -0.000001f, -0.000319f, 0.011887f, 0.000001f, 0.015013f, 0.065000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_sphericalJoint;
            bone.localFrameA = XF( -0.185817f, -0.175865f, -0.053625f, 0.213793f, 0.559449f, 0.438334f, -0.670204f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.509319f, 0.486843f, 0.500954f, -0.502617f );
            bone.swingLimit = 45.0f * B3_DEG_TO_RAD;
            bone.twistLimit = V2( -20.0f * B3_DEG_TO_RAD, 20.0f * B3_DEG_TO_RAD );
            bone.jointFriction = 0.8f;
        }

        {
            ref Bone bone = ref human.bones[(int)bone_lower_arm_r];
            bone.parentIndex = (int)bone_upper_arm_r;

            bodyDef.name = "lowerarm_r";
            bone.referenceFrame = XF( -0.347683f, 1.193455f, 0.029378f, 0.763911f, 0.089135f, 0.493012f, 0.406736f );
            bodyDef.rotation = bone.referenceFrame.q;
            bodyDef.position = b3OffsetPos( position, bone.referenceFrame.p );
            bone.bodyId = b3CreateBody( worldId, in bodyDef );

            shapeDef.filter.groupIndex = 0;
            shapeDef.baseMaterial.customColor = colorize ? skinColor : 0;

            shapeDef.baseMaterial.friction = 0.3f;
            shapeDef.baseMaterial.rollingResistance = 0.1f;
            b3Capsule capsule = Capsule( -0.312649f, -0.000003f, 0.016471f, -0.032986f, 0.000000f, 0.002732f, 0.060000f );
            b3CreateCapsuleShape( bone.bodyId, in shapeDef, in capsule );

            bone.jointType = b3_revoluteJoint;
            bone.localFrameA = XF( -0.297979f, -0.000361f, 0.000000f, -0.405444f, 0.914059f, 0.010541f, 0.000852f );
            bone.localFrameB = XF( 0.0f, 0.0f, 0.0f, -0.002794f, 0.999936f, 0.010042f, 0.004364f );
            bone.twistLimit = V2( -35.0f * B3_DEG_TO_RAD, 35.0f * B3_DEG_TO_RAD );
            bone.jointFriction = 0.06f;
        }

        for ( int i = 1; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];
            ref Bone parent = ref human.bones[bone.parentIndex];

            b3BodyId bodyIdA = parent.bodyId;
            b3BodyId bodyIdB = bone.bodyId;

            bone.localFrameA.q = b3NormalizeQuat( bone.localFrameA.q );
            bone.localFrameB.q = b3NormalizeQuat( bone.localFrameB.q );

            if ( bone.jointType == b3_revoluteJoint )
            {
                b3RevoluteJointDef jointDef = b3DefaultRevoluteJointDef();
                jointDef._base.bodyIdA = bodyIdA;
                jointDef._base.bodyIdB = bodyIdB;
                jointDef._base.localFrameA = bone.localFrameA;
                jointDef._base.localFrameB = bone.localFrameB;
                jointDef.enableLimit = true;
                jointDef.lowerAngle = bone.twistLimit.x;
                jointDef.upperAngle = bone.twistLimit.y;
                jointDef.enableSpring = hertz > 0.0f;
                jointDef.hertz = hertz;
                jointDef.dampingRatio = dampingRatio;
                jointDef.enableMotor = true;
                jointDef.maxMotorTorque = bone.jointFriction * frictionTorque;
                bone.jointId = b3CreateRevoluteJoint( worldId, in jointDef );
            }
            else if ( bone.jointType == b3_sphericalJoint )
            {
                b3SphericalJointDef jointDef = b3DefaultSphericalJointDef();
                jointDef._base.bodyIdA = bodyIdA;
                jointDef._base.bodyIdB = bodyIdB;
                jointDef._base.localFrameA = bone.localFrameA;
                jointDef._base.localFrameB = bone.localFrameB;
                jointDef.enableConeLimit = true;
                jointDef.coneAngle = bone.swingLimit;
                jointDef.enableTwistLimit = true;
                jointDef.lowerTwistAngle = bone.twistLimit.x;
                jointDef.upperTwistAngle = bone.twistLimit.y;
                jointDef.enableSpring = hertz > 0.0f;
                jointDef.hertz = hertz;
                jointDef.dampingRatio = dampingRatio;
                jointDef.enableMotor = true;
                jointDef.maxMotorTorque = bone.jointFriction * frictionTorque;
                bone.jointId = b3CreateSphericalJoint( worldId, in jointDef );
            }
        }

        // Disable some collisions
        human.filterJointCount = 0;
        b3FilterJointDef filterDef = b3DefaultFilterJointDef();
        filterDef._base.bodyIdA = human.bones[(int)bone_thigh_l].bodyId;
        filterDef._base.bodyIdB = human.bones[(int)bone_thigh_r].bodyId;
        human.filterJoints[human.filterJointCount++] = b3CreateFilterJoint( worldId, in filterDef );
        filterDef._base.bodyIdA = human.bones[(int)bone_neck].bodyId;
        filterDef._base.bodyIdB = human.bones[(int)bone_upper_arm_l].bodyId;
        human.filterJoints[human.filterJointCount++] = b3CreateFilterJoint( worldId, in filterDef );
        filterDef._base.bodyIdA = human.bones[(int)bone_neck].bodyId;
        filterDef._base.bodyIdB = human.bones[(int)bone_upper_arm_r].bodyId;
        human.filterJoints[human.filterJointCount++] = b3CreateFilterJoint( worldId, in filterDef );

        human.isSpawned = true;
    }

    // There are no allocations so this does not need to be called when the world is destroyed.
    public static void DestroyHuman( ref Human human )
    {
        B3_ASSERT( human.isSpawned == true );

        for ( int i = 0; i < human.filterJointCount; ++i )
        {
            b3DestroyJoint( human.filterJoints[i], false );
            human.filterJoints[i] = b3_nullJointId;
        }

        for ( int i = 0; i < (int)bone_count; ++i )
        {
            if ( B3_IS_NULL( human.bones[i].jointId ) )
            {
                continue;
            }

            b3DestroyJoint( human.bones[i].jointId, false );
            human.bones[i].jointId = b3_nullJointId;
        }

        for ( int i = 0; i < (int)bone_count; ++i )
        {
            if ( B3_IS_NULL( human.bones[i].bodyId ) )
            {
                continue;
            }

            b3DestroyBody( human.bones[i].bodyId );
            human.bones[i].bodyId = b3_nullBodyId;
        }

        human.isSpawned = false;
    }

    public static void Human_SetVelocity( ref Human human, b3Vec3 velocity )
    {
        for ( int i = 0; i < (int)bone_count; ++i )
        {
            b3BodyId bodyId = human.bones[i].bodyId;

            if ( B3_IS_NULL( bodyId ) )
            {
                continue;
            }

            b3Body_SetLinearVelocity( bodyId, velocity );
        }
    }

    public static void Human_ApplyRandomAngularImpulse( ref Human human, float magnitude )
    {
        B3_ASSERT( human.isSpawned == true );
        b3Vec3 range = V3( magnitude, magnitude, magnitude );
        b3Vec3 impulse = RandomVec3( b3Neg( range ), range );
        b3Body_ApplyAngularImpulse( human.bones[(int)bone_spine_01].bodyId, impulse, true );
    }

    public static void Human_SetJointFrictionTorque( ref Human human, float torque )
    {
        B3_ASSERT( human.isSpawned == true );
        human.frictionTorque = torque;

        for ( int i = 1; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];
            if ( bone.jointType == b3_revoluteJoint )
            {
                b3RevoluteJoint_SetMaxMotorTorque( bone.jointId, bone.jointFriction * torque );
            }
            else
            {
                b3SphericalJoint_SetMaxMotorTorque( bone.jointId, bone.jointFriction * torque );
            }
        }
    }

    public static void Human_SetJointSpringHertz( ref Human human, float hertz )
    {
        B3_ASSERT( human.isSpawned == true );
        for ( int i = 1; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];
            if ( bone.jointType == b3_revoluteJoint )
            {
                b3RevoluteJoint_SetSpringHertz( bone.jointId, hertz );
            }
            else
            {
                b3SphericalJoint_SetSpringHertz( bone.jointId, hertz );
            }
        }
    }

    public static void Human_SetJointDampingRatio( ref Human human, float dampingRatio )
    {
        B3_ASSERT( human.isSpawned == true );
        for ( int i = 1; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];
            if ( bone.jointType == b3_revoluteJoint )
            {
                b3RevoluteJoint_SetSpringDampingRatio( bone.jointId, dampingRatio );
            }
            else
            {
                b3SphericalJoint_SetSpringDampingRatio( bone.jointId, dampingRatio );
            }
        }
    }

    public static void Human_AlignSpring( ref Human human, b3WorldId worldId, b3BodyId groundId, float hertz, float dampingRatio )
    {
        B3_ASSERT( human.isSpawned == true );

        ref Bone bone = ref human.bones[(int)bone_pelvis];
        B3_ASSERT( B3_IS_NULL( bone.jointId ) == true );
        b3Quat q = b3ComputeQuatBetweenUnitVectors( b3Vec3_axisZ, b3Vec3_axisY );
        b3Quat qb = b3Body_GetRotation( bone.bodyId );

        b3ParallelJointDef jointDef = b3DefaultParallelJointDef();
        jointDef._base.bodyIdA = groundId;
        jointDef._base.bodyIdB = bone.bodyId;
        jointDef._base.localFrameA.q = q;
        jointDef._base.localFrameB.q = b3InvMulQuat( qb, q );
        jointDef._base.drawScale = 2.0f;
        jointDef._base.collideConnected = true;
        jointDef.hertz = hertz;
        jointDef.dampingRatio = dampingRatio;

        bone.jointId = b3CreateParallelJoint( worldId, in jointDef );
    }

    public static void Human_CreateMotorAnchors( ref Human human, b3WorldId worldId )
    {
        b3BodyDef anchorDef = b3DefaultBodyDef();
        anchorDef.type = b3_kinematicBody;

        b3MotorJointDef motorDef = b3DefaultMotorJointDef();
        motorDef.angularHertz = 5.0f;
        motorDef.angularDampingRatio = 1.0f;
        motorDef.linearHertz = 5.0f;
        motorDef.linearDampingRatio = 1.0f;
        motorDef.maxSpringForce = FLT_MAX;
        motorDef.maxSpringTorque = FLT_MAX;

        for ( int i = 0; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];

            b3WorldTransform bodyTransform = b3Body_GetTransform( bone.bodyId );
            anchorDef.position = bodyTransform.p;
            anchorDef.rotation = bodyTransform.q;
            bone.anchorId = b3CreateBody( worldId, in anchorDef );

            motorDef._base.bodyIdA = bone.anchorId;
            motorDef._base.bodyIdB = bone.bodyId;

            bone.anchorJointId = b3CreateMotorJoint( worldId, in motorDef );
        }
    }

    public static void Human_CreateParallelAnchors( ref Human human, b3WorldId worldId )
    {
        b3BodyDef anchorDef = b3DefaultBodyDef();
        anchorDef.type = b3_kinematicBody;

        b3Quat qFrameWorld = b3ComputeQuatBetweenUnitVectors( b3Vec3_axisZ, b3Vec3_axisY );
        b3ParallelJointDef jointDef = b3DefaultParallelJointDef();
        jointDef.hertz = 8.0f;
        jointDef.dampingRatio = 1.0f;
        jointDef.maxTorque = 800.0f;

        for ( int i = 0; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];

            b3WorldTransform bodyTransform = b3Body_GetTransform( bone.bodyId );
            anchorDef.position = bodyTransform.p;
            anchorDef.rotation = bodyTransform.q;
            bone.anchorId = b3CreateBody( worldId, in anchorDef );

            jointDef._base.bodyIdA = bone.anchorId;
            jointDef._base.bodyIdB = bone.bodyId;

            b3Quat frameQuat = b3InvMulQuat( bodyTransform.q, qFrameWorld );
            jointDef._base.localFrameA.q = frameQuat;
            jointDef._base.localFrameB.q = frameQuat;

            bone.anchorJointId = b3CreateParallelJoint( worldId, in jointDef );
        }
    }

    public static void Human_SetBullet( ref Human human, bool flag )
    {
        for ( int i = 0; i < (int)bone_count; ++i )
        {
            ref Bone bone = ref human.bones[i];
            b3Body_SetBullet( bone.bodyId, flag );
        }
    }
}
