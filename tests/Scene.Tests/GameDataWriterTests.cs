using System.Numerics;
using GameEditor.Framework.ECS;
using GameEditor.Framework.Scripting;
using Xunit;

namespace Scene.Tests
{
    public class GameDataWriterTests
    {
        [Fact]
        public void A_float_is_written_in_its_own_shortest_form()
        {
            var w = new GameDataWriter(ECSWorld.Instance);
            w.Float("H", 0.6f);
            w.Vector2("V", new Vector2(-1.7f, 0.9f));
            w.Double("D", 0.1);
            Assert.Equal("{\"H\":0.6,\"V\":[-1.7,0.9],\"D\":0.1}", w.ToString());
        }
    }
}
