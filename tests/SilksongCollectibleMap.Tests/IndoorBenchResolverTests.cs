using System.Collections.Generic;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class IndoorBenchResolverTests
    {
        private static RoomRecord MakeRoom(
            int id,
            string rawScene,
            bool isMain,
            bool hasBench = false,
            int x = 100,
            int y = 100,
            int w = 100,
            int h = 60)
        {
            var r = new RoomRecord
            {
                Id = id,
                RawScene = rawScene,
                SceneLower = rawScene.ToLowerInvariant(),
                IsMain = isMain,
                X = x,
                Y = y,
                W = w,
                H = h,
                Tw = w,
                Th = h
            };
            if (hasBench)
            {
                r.Benches.Add(new BenchRecord
                {
                    Name = "RestBench",
                    Lx = 10f,
                    Ly = 5f,
                    Mx = x + 10f,
                    My = y + 10f,
                    SafeX = 10f,
                    SafeY = 5f
                });
            }
            return r;
        }

        [Fact]
        public void BuildLinks_PrefersForwardDoorTransition_OverNonDoor()
        {
            var host = MakeRoom(0, "Belltown", isMain: true, hasBench: true);
            host.Transitions.Add(new TransitionRecord { TargetLower = "belltown_room_spare", Mx = 110f, My = 120f, IsDoor = false });
            host.Transitions.Add(new TransitionRecord { TargetLower = "belltown_room_spare", Mx = 137f, My = 128f, IsDoor = true });

            var sub = MakeRoom(1, "Belltown_Room_Spare", isMain: false, hasBench: true);
            sub.Transitions.Add(new TransitionRecord { TargetLower = "belltown", Mx = 10f, My = 10f, IsDoor = false });

            var index = new TerrainIndex { Rooms = new List<RoomRecord> { host, sub } };
            var links = IndoorBenchResolver.BuildLinks(index);

            Assert.Single(links);
            Assert.Equal(1, links[0].SubRoomIndex);
            Assert.Equal(0, links[0].HostRoomIndex);
            Assert.True(links[0].HasExactDoorPos);
            Assert.Equal(137f, links[0].DoorMx);
            Assert.Equal(128f, links[0].DoorMy);
        }

        [Fact]
        public void BuildLinks_ResolvesReverseOnlyFsmDoor_LikeBellshrineEnclave()
        {
            var host = MakeRoom(0, "Song_Enclave", isMain: true, hasBench: false);
            var sub = MakeRoom(1, "Bellshrine_Enclave", isMain: false, hasBench: true);
            sub.Transitions.Add(new TransitionRecord { TargetLower = "song_enclave", Mx = 10f, My = 10f, IsDoor = false });

            var index = new TerrainIndex { Rooms = new List<RoomRecord> { host, sub } };
            var links = IndoorBenchResolver.BuildLinks(index);

            Assert.Single(links);
            Assert.Equal("Bellshrine_Enclave", links[0].SubRoom.RawScene);
            Assert.Equal("Song_Enclave", links[0].HostRoom.RawScene);
            Assert.False(links[0].HasExactDoorPos);
        }

        [Fact]
        public void BuildLinks_ExcludesMainRooms_AndIndependentDlcSubAreas()
        {
            var mainWithBench = MakeRoom(0, "Dock_01", isMain: true, hasBench: true);
            var dlcSubA = MakeRoom(1, "Bay_Cave_07", isMain: false, hasBench: true);
            var dlcSubB = MakeRoom(2, "Bay_Cave_12", isMain: false, hasBench: false);
            dlcSubA.Transitions.Add(new TransitionRecord { TargetLower = "bay_cave_12", Mx = 10f, My = 10f, IsDoor = false });
            dlcSubB.Transitions.Add(new TransitionRecord { TargetLower = "bay_cave_07", Mx = 20f, My = 20f, IsDoor = false });

            var index = new TerrainIndex { Rooms = new List<RoomRecord> { mainWithBench, dlcSubA, dlcSubB } };
            var links = IndoorBenchResolver.BuildLinks(index);

            Assert.Empty(links);
        }

        [Fact]
        public void ResolveAntiOverlap_LeavesClearPointUntouched()
        {
            var host = MakeRoom(0, "Belltown", isMain: true, x: 100, y: 100, w: 120, h: 80);
            var existing = new List<(float Mx, float My)> { (180f, 160f) };

            var pos = IndoorBenchResolver.ResolveAntiOverlap(130f, 120f, host, existing, 14f);

            Assert.Equal(130f, pos.Mx);
            Assert.Equal(120f, pos.My);
        }

        [Fact]
        public void ResolveAntiOverlap_NudgesOverlappingPointInsideHostBounds()
        {
            var host = MakeRoom(0, "Belltown", isMain: true, x: 100, y: 100, w: 120, h: 80);
            var existing = new List<(float Mx, float My)> { (150f, 140f) };

            var pos = IndoorBenchResolver.ResolveAntiOverlap(152f, 141f, host, existing, 14f);

            float dx = pos.Mx - 150f;
            float dy = pos.My - 140f;
            Assert.True(dx * dx + dy * dy >= 14f * 14f);
            Assert.InRange(pos.Mx, 104f, 216f);
            Assert.InRange(pos.My, 104f, 176f);
        }
    }
}
