using System;
using System.IO;
using Xunit;

namespace SilksongCollectibleMap.Tests;

public class PreviewCaptureHelpersTests
{
    [Theory]
    [InlineData(0, false, false, true)]   // Mask + Unmasker
    [InlineData(0, true, false, true)]    // Mask + normal Remasker
    [InlineData(0, true, true, false)]    // Mask + inverse Remasker (e.g. Col_Glow_Remasker)
    [InlineData(1, false, false, false)]  // Other
    [InlineData(1, true, false, false)]   // Other Remasker
    public void ShouldHideMasker_FiltersCorrectly(int maskerType, bool isRemasker, bool isInverse, bool expected)
    {
        Assert.Equal(expected, PreviewCaptureHelpers.ShouldHideMasker(maskerType, isRemasker, isInverse));
    }

    [Fact]
    public void MigrateLegacyDarkPreviews_DeletesTinyAndWritesMarker_OnceOnly()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "scm_preview_mig_" + Guid.NewGuid().ToString("N"));
        string sceneDir = Path.Combine(tempDir, "Bonetown");
        Directory.CreateDirectory(sceneDir);

        try
        {
            string tiny1 = Path.Combine(sceneDir, "tiny1.jpg");
            string tiny2 = Path.Combine(sceneDir, "tiny2.jpg");
            string healthy = Path.Combine(sceneDir, "healthy.jpg");

            File.WriteAllBytes(tiny1, new byte[2089]);
            File.WriteAllBytes(tiny2, new byte[2999]);
            File.WriteAllBytes(healthy, new byte[3000]);

            int firstPurged = PreviewCaptureHelpers.MigrateLegacyDarkPreviews(tempDir);
            Assert.Equal(2, firstPurged);
            Assert.False(File.Exists(tiny1));
            Assert.False(File.Exists(tiny2));
            Assert.True(File.Exists(healthy));

            string markerPath = Path.Combine(tempDir, ".preview_schema");
            Assert.True(File.Exists(markerPath));
            Assert.Equal(PreviewCaptureHelpers.PreviewSchemaVersion, File.ReadAllText(markerPath).Trim());

            // Subsequent run must be a no-op even if a small JPG is later saved under schema v2
            string legitimateSmall = Path.Combine(sceneDir, "small_v2.jpg");
            File.WriteAllBytes(legitimateSmall, new byte[1500]);

            int secondPurged = PreviewCaptureHelpers.MigrateLegacyDarkPreviews(tempDir);
            Assert.Equal(0, secondPurged);
            Assert.True(File.Exists(legitimateSmall));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
}
