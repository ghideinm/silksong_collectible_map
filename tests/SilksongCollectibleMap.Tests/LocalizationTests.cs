using System;
using System.Reflection;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class LocalizationTests
    {
        [Fact]
        public void ExplicitLanguageModesOverrideAutoDetection()
        {
            Assert.True(MapLocale.IsChinese(UiLanguageMode.Chinese));
            Assert.False(MapLocale.IsChinese(UiLanguageMode.English));
        }

        [Fact]
        public void TranslateHelperSelectsRequestedLanguage()
        {
            Assert.Equal("Bench", MapLocale.T(false, "Bench", "长椅"));
            Assert.Equal("长椅", MapLocale.T(true, "Bench", "长椅"));
        }

        [Theory]
        [InlineData("core", "Core", "核心")]
        [InlineData("relic", "Relic", "遗物")]
        [InlineData("flea", "Flea", "跳蚤")]
        [InlineData("rosary", "Rosary", "念珠")]
        [InlineData("shards", "Shards", "碎片")]
        [InlineData("bench", "Bench", "长椅")]
        [InlineData("quest", "Quest", "任务")]
        [InlineData("poi", "Landmark", "设施")]
        [InlineData("marker", "Marker", "自插图钉")]
        [InlineData("cocoon", "Cocoon", "丝茧")]
        [InlineData("unknown", "Item", "收集物")]
        public void CategoryNameMapsAllKnownAndFallbackCategories(string category, string expectedEn, string expectedZh)
        {
            Assert.Equal(expectedEn, MapLocale.CategoryName(false, category));
            Assert.Equal(expectedZh, MapLocale.CategoryName(true, category));
        }

        [Theory]
        [InlineData(1, "Act 1", "第一幕")]
        [InlineData(2, "Act 2", "第二幕")]
        [InlineData(3, "Act 3", "第三幕")]
        [InlineData(99, "Act 1", "第一幕")]
        public void ActLabelFormatsBilingually(int act, string expectedEn, string expectedZh)
        {
            Assert.Equal(expectedEn, MapLocale.ActLabel(false, act));
            Assert.Equal(expectedZh, MapLocale.ActLabel(true, act));
        }

        [Fact]
        public void RoomDisplayNameHandlesFallbacksAndTechnicalSceneIds()
        {
            var fullRoom = new RoomRecord { RawScene = "Bonetown", En = "Bone Bottom", Zh = "骸底镇" };
            Assert.Equal("Bone Bottom", MapLocale.RoomDisplayName(false, fullRoom, false));
            Assert.Equal("骸底镇", MapLocale.RoomDisplayName(true, fullRoom, false));
            Assert.Equal("骸底镇 · Bonetown", MapLocale.RoomDisplayName(true, fullRoom, true));

            var rawOnlyRoom = new RoomRecord { RawScene = "Tut_01", En = "", Zh = "" };
            Assert.Equal("Tut_01", MapLocale.RoomDisplayName(true, rawOnlyRoom, false));
            Assert.Equal("Tut_01 · Tut_01", MapLocale.RoomDisplayName(false, rawOnlyRoom, true));
            Assert.Equal("", MapLocale.RoomDisplayName(false, null, false));
        }

        private sealed class FakeConfigManager
        {
            public bool DisplayingWindow { get; set; }
        }

        private sealed class ThrowingConfigManager
        {
            private readonly string _reason = "boom";

            public bool DisplayingWindow => throw new InvalidOperationException(_reason);
        }

        [Fact]
        public void ConfigManagerDisplayingWindowReader_TracksLiveToggleAndHandlesFailures()
        {
            var fake = new FakeConfigManager { DisplayingWindow = false };
            PropertyInfo prop = typeof(FakeConfigManager).GetProperty(nameof(FakeConfigManager.DisplayingWindow))!;
            Func<bool>? getter = MapLocale.CreateDisplayingWindowGetter(fake, prop);

            Assert.NotNull(getter);
            Assert.False(MapLocale.ReadDisplayingWindow(fake, prop, getter));

            fake.DisplayingWindow = true;
            Assert.True(MapLocale.ReadDisplayingWindow(fake, prop, getter));
            // Also verify reflection fallback path when cached delegate is null
            Assert.True(MapLocale.ReadDisplayingWindow(fake, prop, null));

            fake.DisplayingWindow = false;
            Assert.False(MapLocale.ReadDisplayingWindow(fake, prop, getter));

            // Null & throwing instances fail closed (false) without throwing
            Assert.False(MapLocale.ReadDisplayingWindow(null, prop, getter));
            var throwing = new ThrowingConfigManager();
            PropertyInfo throwProp = typeof(ThrowingConfigManager).GetProperty(nameof(ThrowingConfigManager.DisplayingWindow))!;
            Func<bool>? throwGetter = MapLocale.CreateDisplayingWindowGetter(throwing, throwProp);
            Assert.False(MapLocale.ReadDisplayingWindow(throwing, throwProp, throwGetter));
            Assert.False(MapLocale.ReadDisplayingWindow(throwing, throwProp, null));
        }

        [Fact]
        public void ShouldAttemptConfigManagerSearch_HonorsInstanceCooldownAndAttemptCap()
        {
            Assert.False(MapLocale.ShouldAttemptConfigManagerSearch(hasInstance: true, attempts: 0, now: 0f, nextRetryTime: 0f));
            Assert.True(MapLocale.ShouldAttemptConfigManagerSearch(hasInstance: false, attempts: 0, now: 0f, nextRetryTime: 0f));
            Assert.False(MapLocale.ShouldAttemptConfigManagerSearch(hasInstance: false, attempts: 1, now: 1.0f, nextRetryTime: 2.0f));
            Assert.True(MapLocale.ShouldAttemptConfigManagerSearch(hasInstance: false, attempts: 1, now: 2.0f, nextRetryTime: 2.0f));
            Assert.False(MapLocale.ShouldAttemptConfigManagerSearch(hasInstance: false, attempts: 5, now: 99f, nextRetryTime: 2.0f));
        }
    }
}
