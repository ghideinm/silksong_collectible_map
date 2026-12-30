using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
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

    [Fact]
    public void WriteSnapshotIfGenerationCurrent_SkipsWriteWhenAlreadyStale_AndLeavesNoTmp()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "scm_preview_stale_pre_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string targetPath = Path.Combine(tempDir, "b_0001.jpg");
            int generation = 2;
            bool wroteTemp = false;

            bool committed = PreviewCaptureHelpers.WriteSnapshotIfGenerationCurrent(
                targetPath,
                new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 },
                expectedGen: 1,
                readCurrentGen: () => Volatile.Read(ref generation),
                commitLock: new object(),
                afterTempWrite: () => wroteTemp = true);

            Assert.False(committed);
            Assert.False(wroteTemp);
            Assert.False(File.Exists(targetPath));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void WriteSnapshotIfGenerationCurrent_DiscardsAndCleansTmp_WhenGenerationAdvancesMidWrite()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "scm_preview_stale_mid_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            string targetPath = Path.Combine(tempDir, "i_0002.jpg");
            object commitLock = new object();
            int generation = 1;

            bool committed = PreviewCaptureHelpers.WriteSnapshotIfGenerationCurrent(
                targetPath,
                new byte[] { 0xFF, 0xD8, 0x01, 0x02, 0xFF, 0xD9 },
                expectedGen: 1,
                readCurrentGen: () => Volatile.Read(ref generation),
                commitLock: commitLock,
                afterTempWrite: () =>
                {
                    // Verify staging .tmp file exists before generation advances
                    Assert.Single(Directory.GetFiles(tempDir, "*.tmp"));
                    lock (commitLock)
                    {
                        Interlocked.Increment(ref generation);
                    }
                });

            Assert.False(committed);
            Assert.False(File.Exists(targetPath));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));

            // Subsequent write with the new generation must commit normally
            byte[] freshPayload = new byte[] { 0xFF, 0xD8, 0xAA, 0xBB, 0xFF, 0xD9 };
            bool committedFresh = PreviewCaptureHelpers.WriteSnapshotIfGenerationCurrent(
                targetPath,
                freshPayload,
                expectedGen: 2,
                readCurrentGen: () => Volatile.Read(ref generation),
                commitLock: commitLock);

            Assert.True(committedFresh);
            Assert.True(File.Exists(targetPath));
            Assert.Equal(freshPayload, File.ReadAllBytes(targetPath));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public async Task WriteSnapshotIfGenerationCurrent_CommitLockPreventsClearRaceResurrection()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "scm_preview_race_" + Guid.NewGuid().ToString("N"));
        string sceneDir = Path.Combine(tempDir, "Bonetown");
        Directory.CreateDirectory(sceneDir);

        try
        {
            string targetPath = Path.Combine(sceneDir, "e_0003.jpg");
            object commitLock = new object();
            int generation = 0;

            using var tempWritten = new ManualResetEventSlim(false);
            using var allowCommitAttempt = new ManualResetEventSlim(false);

            Task<bool> writerTask = Task.Run(() =>
                PreviewCaptureHelpers.WriteSnapshotIfGenerationCurrent(
                    targetPath,
                    new byte[] { 0xFF, 0xD8, 0x10, 0x20, 0xFF, 0xD9 },
                    expectedGen: 0,
                    readCurrentGen: () => Volatile.Read(ref generation),
                    commitLock: commitLock,
                    afterTempWrite: () =>
                    {
                        tempWritten.Set();
                        allowCommitAttempt.Wait(TimeSpan.FromSeconds(5));
                    }));

            Assert.True(tempWritten.Wait(TimeSpan.FromSeconds(5)));

            // Simulate ClearAllSnapshots holding commitLock briefly to bump generation before sweeping
            lock (commitLock)
            {
                Interlocked.Increment(ref generation);
                allowCommitAttempt.Set();
                Thread.Sleep(25);
            }

            int deletedJpgs = PreviewCaptureHelpers.ClearSnapshotFiles(tempDir);
            bool committed = await writerTask;

            Assert.False(committed);
            Assert.Equal(0, deletedJpgs);
            Assert.False(File.Exists(targetPath));
            Assert.Empty(Directory.GetFiles(tempDir, "*.jpg", SearchOption.AllDirectories));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp", SearchOption.AllDirectories));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void WriteSnapshotIfGenerationCurrent_ReplacesExistingFile_AndClearSnapshotFilesRemovesJpgAndTmp()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "scm_preview_replace_" + Guid.NewGuid().ToString("N"));
        string sceneDir = Path.Combine(tempDir, "Marrow");
        Directory.CreateDirectory(sceneDir);

        try
        {
            string targetPath = Path.Combine(sceneDir, "b_0004.jpg");
            object commitLock = new object();
            int generation = 3;

            File.WriteAllBytes(targetPath, new byte[] { 1, 2, 3 });
            byte[] updated = new byte[] { 9, 8, 7, 6 };

            bool committed = PreviewCaptureHelpers.WriteSnapshotIfGenerationCurrent(
                targetPath,
                updated,
                expectedGen: 3,
                readCurrentGen: () => Volatile.Read(ref generation),
                commitLock: commitLock);

            Assert.True(committed);
            Assert.Equal(updated, File.ReadAllBytes(targetPath));
            Assert.Empty(Directory.GetFiles(sceneDir, "*.tmp"));

            // Create a stray .tmp alongside the .jpg and verify ClearSnapshotFiles removes both and the empty scene dir
            string strayTmp = Path.Combine(sceneDir, "orphan.jpg.12345678.tmp");
            File.WriteAllBytes(strayTmp, new byte[] { 0xAA });

            int deleted = PreviewCaptureHelpers.ClearSnapshotFiles(tempDir);
            Assert.Equal(1, deleted);
            Assert.False(File.Exists(targetPath));
            Assert.False(File.Exists(strayTmp));
            Assert.False(Directory.Exists(sceneDir));
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }
}
