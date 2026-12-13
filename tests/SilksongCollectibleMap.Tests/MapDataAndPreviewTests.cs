using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class MapDataAndPreviewTests
    {
        [Fact]
        public void PreviewMakeKeyIsDeterministicDistinguishesBenchAndUsesSafeHexName()
        {
            string benchKeyA = PreviewCaptureService.MakeKey("Bonetown", true, "RestBench (1)", 12.4f, -3.6f);
            string benchKeyB = PreviewCaptureService.MakeKey("Bonetown", true, "RestBench (1)", 12.41f, -3.61f);
            string itemKey = PreviewCaptureService.MakeKey("Bonetown", false, "RestBench (1)", 12.4f, -3.6f);
            string movedKey = PreviewCaptureService.MakeKey("Bonetown", true, "RestBench (1)", 13.0f, -3.6f);

            Assert.Equal(benchKeyA, benchKeyB);
            Assert.StartsWith("b_", benchKeyA);
            Assert.StartsWith("i_", itemKey);
            Assert.NotEqual(benchKeyA, itemKey);
            Assert.NotEqual(benchKeyA, movedKey);
            Assert.DoesNotContain("/", benchKeyA);
            Assert.DoesNotContain("\\", benchKeyA);
            Assert.DoesNotContain(" ", benchKeyA);
        }

        [Fact]
        public void TerrainIndexDefaultsInitializeCollectionsAndSchema()
        {
            var index = new TerrainIndex();
            Assert.Equal(1, index.TileScale);
            Assert.NotNull(index.Tiles);
            Assert.NotNull(index.Rooms);
            Assert.NotNull(index.Zones);
            Assert.NotNull(index.Panels);
            Assert.NotNull(index.Items);
        }
    }
}
