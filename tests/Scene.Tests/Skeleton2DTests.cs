using System.Numerics;
using Anim2D;
using Frent;
using GameEditor.Framework.Assets;
using GameEditor.Framework.ECS;
using GameEditor.Framework.ECS.Components;
using GameEditor.Framework.Scene;
using Xunit;

namespace Scene.Tests
{
    /// <summary>2D skeletons in a scene (plan M5, the Framework adapter): the Skeleton2DRenderer block, reading the file, playing.</summary>
    public sealed class Skeleton2DTests : IDisposable
    {
        static readonly ECSWorld World = ECSWorld.Instance;
        const string Key = "Skeletons/flag.rigb";
        readonly Dictionary<string, byte[]> _files = new();

        public Skeleton2DTests()
        {
            World.Clear();
            SkeletonLibrary.Clear();
            SkeletonLibrary.Reader = key => _files.TryGetValue(key, out var b) ? b : null;
            _files[Key] = RigBinary.Write(Flag());
        }

        public void Dispose()
        {
            SkeletonLibrary.Reader = null;
            SkeletonLibrary.Clear();
            World.Clear();
        }

        // root -> pole -> cloth (hangs down from the top, physics on its rotation); "raise": the pole turns 20 degrees over a second.
        static SkeletonData Flag()
        {
            var d = new SkeletonData { Name = "flag" };
            var root = new BoneData(0, "root", null);
            var pole = new BoneData(1, "pole", root) { Rotation = 90, Length = 200 };
            var cloth = new BoneData(2, "cloth", pole) { X = 200, Rotation = -180, Length = 80 };   // hangs straight down
            d.Bones.Add(root); d.Bones.Add(pole); d.Bones.Add(cloth);
            d.Constraints.Add(new PhysicsConstraintData("cloth") { Bone = cloth, Strength = 60, Damping = 0.3f });
            var raise = new AnimationData("raise");
            var t = new BoneTimeline(2, 1, BoneProperty.Rotate);
            t.SetKey(0, 0, new[] { 0f }); t.SetKey(1, 1, new[] { 20f });
            raise.Timelines.Add(t); raise.Seal();
            d.Animations.Add(raise);
            var skin = new SkinData("default");
            d.Skins.Add(skin); d.DefaultSkin = skin;
            return d;
        }

        static GameEditor.Framework.Scene.Scene NewScene() { World.Clear(); return new GameEditor.Framework.Scene.Scene("t"); }

        static Skeleton2DRenderer Odd => new()
        {
            Skeleton = Key, Animation = "raise", Skin = "", Loop = false, Speed = 0.5f, Color = new Vector4(1, 0.5f, 0.25f, 0.75f),
            Layer = 3, Order = -4, Visible = false, PixelsPerUnit = 64, Billboard = Skeleton2DBillboard.Y,
        };

        [Fact]
        public void A_skeleton_comes_back_from_a_scene_as_it_was_saved()
        {
            var s = NewScene();
            World.AddComponent(s.CreateEntity("Flag"), Odd);
            string saved = SceneSerializer.Serialize(s);
            Assert.Contains("\"Skeleton2D\":{\"File\":\"Skeletons/flag.rigb\",\"Anim\":\"raise\",\"Skin\":\"\",\"Loop\":false,\"Speed\":0.5,\"Color\":[1,0.5,0.25,0.75],\"Layer\":3,\"Order\":-4,\"Vis\":false,\"PPU\":64,\"Bill\":2}", saved);
            var loaded = new GameEditor.Framework.Scene.Scene("x");
            SceneSerializer.Deserialize(saved, loaded);
            Assert.Equal(saved, SceneSerializer.Serialize(loaded));
        }

        [Fact]
        public void A_scene_with_no_skeleton_does_not_mention_one()
        {
            var s = NewScene();
            s.CreateEntity("Plain");
            Assert.DoesNotContain("Skeleton2D", SceneSerializer.Serialize(s));
        }

        static Entity Place(GameEditor.Framework.Scene.Scene s)
        {
            var e = s.CreateEntity("Flag");
            var c = Skeleton2DRenderer.Default;
            c.Skeleton = Key; c.Animation = "raise"; c.Loop = false;
            World.AddComponent(e, c);
            return e;
        }

        [Fact]
        public void While_the_game_plays_the_skeleton_plays_its_animation()
        {
            var e = Place(NewScene());
            for (int i = 0; i < 30; i++) Skeleton2DSystem.Update(World, 1 / 60f);
            var inst = World.GetComponent<Skeleton2DRenderer>(e).Instance;
            Assert.NotNull(inst);
            Assert.Equal(90 + 10, inst!.Bones[1].Pose.Rotation, 0.01f);   // half way through "raise"
        }

        [Fact]
        public void Moving_the_entity_swings_the_physics_bones_and_standing_still_settles_them()
        {
            var e = Place(NewScene());
            ref var c = ref World.GetComponent<Skeleton2DRenderer>(e);
            c.Animation = "";                                             // the setup pose: only the move swings the cloth
            Skeleton2DSystem.Update(World, 1 / 60f);
            float rest = World.GetComponent<Skeleton2DRenderer>(e).Instance!.Bones[2].WorldRotationX;
            float most = 0;
            for (int i = 0; i < 20; i++)
            {
                World.GetComponent<Transform>(e).Position += new Vector3(0.05f, 0, 0);   // 5 skeleton units a frame
                Skeleton2DSystem.Update(World, 1 / 60f);
                most = MathF.Max(most, MathF.Abs(World.GetComponent<Skeleton2DRenderer>(e).Instance!.Bones[2].WorldRotationX - rest));
            }
            Assert.True(most > 5, $"the cloth must trail the move ({most})");
            for (int i = 0; i < 600; i++) Skeleton2DSystem.Update(World, 1 / 60f);
            Assert.Equal(rest, World.GetComponent<Skeleton2DRenderer>(e).Instance!.Bones[2].WorldRotationX, 0.05f);
        }

        [Fact]
        public void A_missing_file_shows_nothing_and_does_not_fail()
        {
            var e = NewScene().CreateEntity("Ghost");
            var c = Skeleton2DRenderer.Default;
            c.Skeleton = "Skeletons/none.rigb";
            World.AddComponent(e, c);
            Skeleton2DSystem.Update(World, 1 / 60f);
            Assert.Null(World.GetComponent<Skeleton2DRenderer>(e).Instance);
        }

        [Fact]
        public void A_replaced_file_makes_the_character_again()
        {
            var e = Place(NewScene());
            Skeleton2DSystem.Update(World, 1 / 60f);
            var first = World.GetComponent<Skeleton2DRenderer>(e).Instance;
            SkeletonLibrary.Forget(Key);
            Skeleton2DSystem.Update(World, 1 / 60f);
            Assert.NotSame(first, World.GetComponent<Skeleton2DRenderer>(e).Instance);
        }
    }
}
