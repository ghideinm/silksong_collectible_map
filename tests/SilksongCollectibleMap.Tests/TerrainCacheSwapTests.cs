using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class TerrainCacheSwapTests
    {
        [Fact]
        public void CommitFileSwapsReplacesExistingFilesInOrderAndCleansBackups()
        {
            string tempDir = CreateTempDir();
            try
            {
                string tilePath = Path.Combine(tempDir, "terrain_2x_0_0.png");
                string rlePath = Path.Combine(tempDir, "room_owner.rle");
                string indexPath = Path.Combine(tempDir, "terrain_index.json");

                File.WriteAllText(tilePath, "old-tile");
                File.WriteAllText(rlePath, "old-rle");
                File.WriteAllText(indexPath, "old-index");

                string tileTmp = tilePath + ".tmp";
                string rleTmp = rlePath + ".tmp";
                string indexTmp = indexPath + ".tmp";

                File.WriteAllText(tileTmp, "new-tile");
                File.WriteAllText(rleTmp, "new-rle");
                File.WriteAllText(indexTmp, "new-index");

                var observedOrder = new List<string>();
                var swaps = new List<(string TmpPath, string FinalPath)>
                {
                    (tileTmp, tilePath),
                    (rleTmp, rlePath),
                    (indexTmp, indexPath),
                };

                TerrainCacheBuilder.CommitFileSwaps(swaps, beforeReplace: path => observedOrder.Add(path));

                Assert.Equal(new[] { tilePath, rlePath, indexPath }, observedOrder);
                Assert.Equal("new-tile", File.ReadAllText(tilePath));
                Assert.Equal("new-rle", File.ReadAllText(rlePath));
                Assert.Equal("new-index", File.ReadAllText(indexPath));
                Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
                Assert.Empty(Directory.GetFiles(tempDir, "*.bak"));
            }
            finally
            {
                DeleteTempDir(tempDir);
            }
        }

        [Fact]
        public void CommitFileSwapsCreatesNewFilesWhenDestinationsDoNotExist()
        {
            string tempDir = CreateTempDir();
            try
            {
                string tilePath = Path.Combine(tempDir, "terrain_2x_0_0.png");
                string rlePath = Path.Combine(tempDir, "room_owner.rle");
                string indexPath = Path.Combine(tempDir, "terrain_index.json");

                string tileTmp = tilePath + ".tmp";
                string rleTmp = rlePath + ".tmp";
                string indexTmp = indexPath + ".tmp";

                File.WriteAllText(tileTmp, "fresh-tile");
                File.WriteAllText(rleTmp, "fresh-rle");
                File.WriteAllText(indexTmp, "fresh-index");

                var swaps = new List<(string TmpPath, string FinalPath)>
                {
                    (tileTmp, tilePath),
                    (rleTmp, rlePath),
                    (indexTmp, indexPath),
                };

                TerrainCacheBuilder.CommitFileSwaps(swaps);

                Assert.Equal("fresh-tile", File.ReadAllText(tilePath));
                Assert.Equal("fresh-rle", File.ReadAllText(rlePath));
                Assert.Equal("fresh-index", File.ReadAllText(indexPath));
                Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
                Assert.Empty(Directory.GetFiles(tempDir, "*.bak"));
            }
            finally
            {
                DeleteTempDir(tempDir);
            }
        }

        [Fact]
        public void CommitFileSwapsRollsBackInReverseOrderAndCleansTmpAndBakOnFailure()
        {
            string tempDir = CreateTempDir();
            try
            {
                string tile0Path = Path.Combine(tempDir, "terrain_2x_0_0.png");
                string tile1Path = Path.Combine(tempDir, "terrain_2x_0_1.png");
                string rlePath = Path.Combine(tempDir, "room_owner.rle");
                string indexPath = Path.Combine(tempDir, "terrain_index.json");

                // tile0, rle, index exist before swap; tile1 is newly created in this rebuild
                File.WriteAllText(tile0Path, "old-tile0");
                File.WriteAllText(rlePath, "old-rle");
                File.WriteAllText(indexPath, "old-index");
                // Also leave a stale .bak file to ensure it does not corrupt rollback
                File.WriteAllText(tile0Path + ".bak", "stale-bak-content");

                string tile0Tmp = tile0Path + ".tmp";
                string tile1Tmp = tile1Path + ".tmp";
                string rleTmp = rlePath + ".tmp";
                string indexTmp = indexPath + ".tmp";

                File.WriteAllText(tile0Tmp, "new-tile0");
                File.WriteAllText(tile1Tmp, "new-tile1");
                File.WriteAllText(rleTmp, "new-rle");
                File.WriteAllText(indexTmp, "new-index");

                var rollbackOrder = new List<string>();
                var swaps = new List<(string TmpPath, string FinalPath)>
                {
                    (tile0Tmp, tile0Path),
                    (tile1Tmp, tile1Path),
                    (rleTmp, rlePath),
                    (indexTmp, indexPath),
                };

                IOException ex = Assert.Throws<IOException>(() =>
                    TerrainCacheBuilder.CommitFileSwaps(
                        swaps,
                        beforeReplace: path =>
                        {
                            if (string.Equals(path, indexPath, StringComparison.Ordinal))
                                throw new IOException("Simulated swap failure on terrain_index.json");
                        },
                        onRollback: path => rollbackOrder.Add(path)));

                Assert.Contains("terrain_index.json", ex.Message, StringComparison.Ordinal);
                Assert.Equal(new[] { rlePath, tile1Path, tile0Path }, rollbackOrder);

                Assert.Equal("old-tile0", File.ReadAllText(tile0Path));
                Assert.False(File.Exists(tile1Path));
                Assert.Equal("old-rle", File.ReadAllText(rlePath));
                Assert.Equal("old-index", File.ReadAllText(indexPath));
                Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
                Assert.Empty(Directory.GetFiles(tempDir, "*.bak"));
            }
            finally
            {
                DeleteTempDir(tempDir);
            }
        }

        [Fact]
        public void CommitFileSwapsFallsBackToMoveAndRollsBackWhenFileReplaceIsNotSupported()
        {
            string tempDir = CreateTempDir();
            try
            {
                string tilePath = Path.Combine(tempDir, "terrain_2x_0_0.png");
                string rlePath = Path.Combine(tempDir, "room_owner.rle");
                string indexPath = Path.Combine(tempDir, "terrain_index.json");

                File.WriteAllText(tilePath, "old-tile");
                File.WriteAllText(rlePath, "old-rle");
                File.WriteAllText(indexPath, "old-index");

                string tileTmp = tilePath + ".tmp";
                string rleTmp = rlePath + ".tmp";
                string indexTmp = indexPath + ".tmp";

                File.WriteAllText(tileTmp, "new-tile");
                File.WriteAllText(rleTmp, "new-rle");
                File.WriteAllText(indexTmp, "new-index");

                static void UnsupportedReplace(string src, string dst, string bak) =>
                    throw new PlatformNotSupportedException("Simulated unsupported File.Replace");

                var swaps = new List<(string TmpPath, string FinalPath)>
                {
                    (tileTmp, tilePath),
                    (rleTmp, rlePath),
                    (indexTmp, indexPath),
                };

                // First verify rollback works when File.Replace is unsupported on both forward and restore paths
                Assert.Throws<IOException>(() =>
                    TerrainCacheBuilder.CommitFileSwaps(
                        swaps,
                        beforeReplace: path =>
                        {
                            if (string.Equals(path, indexPath, StringComparison.Ordinal))
                                throw new IOException("Simulated failure on last step");
                        },
                        replaceExistingFile: UnsupportedReplace));

                Assert.Equal("old-tile", File.ReadAllText(tilePath));
                Assert.Equal("old-rle", File.ReadAllText(rlePath));
                Assert.Equal("old-index", File.ReadAllText(indexPath));
                Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
                Assert.Empty(Directory.GetFiles(tempDir, "*.bak"));

                // Now recreate tmp files and verify successful commit via fallback Move path
                File.WriteAllText(tileTmp, "fallback-tile");
                File.WriteAllText(rleTmp, "fallback-rle");
                File.WriteAllText(indexTmp, "fallback-index");

                TerrainCacheBuilder.CommitFileSwaps(swaps, replaceExistingFile: UnsupportedReplace);

                Assert.Equal("fallback-tile", File.ReadAllText(tilePath));
                Assert.Equal("fallback-rle", File.ReadAllText(rlePath));
                Assert.Equal("fallback-index", File.ReadAllText(indexPath));
                Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
                Assert.Empty(Directory.GetFiles(tempDir, "*.bak"));
            }
            finally
            {
                DeleteTempDir(tempDir);
            }
        }

        [Fact]
        public void CommitFileSwapsRollsBackWhenTmpFileIsMissingMidTransaction()
        {
            string tempDir = CreateTempDir();
            try
            {
                string tilePath = Path.Combine(tempDir, "terrain_2x_0_0.png");
                string indexPath = Path.Combine(tempDir, "terrain_index.json");

                File.WriteAllText(tilePath, "old-tile");
                File.WriteAllText(indexPath, "old-index");

                string tileTmp = tilePath + ".tmp";
                string missingIndexTmp = indexPath + ".tmp";

                File.WriteAllText(tileTmp, "new-tile");

                var swaps = new List<(string TmpPath, string FinalPath)>
                {
                    (tileTmp, tilePath),
                    (missingIndexTmp, indexPath),
                };

                Assert.Throws<FileNotFoundException>(() => TerrainCacheBuilder.CommitFileSwaps(swaps));

                Assert.Equal("old-tile", File.ReadAllText(tilePath));
                Assert.Equal("old-index", File.ReadAllText(indexPath));
                Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
                Assert.Empty(Directory.GetFiles(tempDir, "*.bak"));
            }
            finally
            {
                DeleteTempDir(tempDir);
            }
        }

        private static string CreateTempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), $"scm_swap_test_{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            return dir;
        }

        private static void DeleteTempDir(string dir)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
