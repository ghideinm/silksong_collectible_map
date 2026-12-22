using System;
using System.Collections.Generic;
using Xunit;

namespace SilksongCollectibleMap.Tests
{
    public sealed class SpriteAssignGuardTests
    {
        [Fact]
        public void FormatExceptionSignature_IncludesExceptionTypeAndContextWhenNoStack()
        {
            var ex = new InvalidOperationException("Object reference not set");
            string sig = SpriteAssignGuard.FormatExceptionSignature(ex, "WaypointRing");
            Assert.Contains("System.InvalidOperationException", sig, StringComparison.Ordinal);
            Assert.Contains("WaypointRing", sig, StringComparison.Ordinal);
        }

        [Fact]
        public void FormatExceptionSignature_UsesTopStackFrameWhenThrown()
        {
            Exception caught;
            try
            {
                throw new InvalidOperationException("boom");
            }
            catch (Exception ex)
            {
                caught = ex;
            }

            string sig1 = SpriteAssignGuard.FormatExceptionSignature(caught, "ContextA");
            string sig2 = SpriteAssignGuard.FormatExceptionSignature(caught, "ContextB");
            Assert.StartsWith("System.InvalidOperationException|", sig1, StringComparison.Ordinal);
            Assert.Equal(sig1, sig2);
        }

        [Fact]
        public void ShouldLogSignature_DeduplicatesRepeatedSignatures()
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            Assert.True(SpriteAssignGuard.ShouldLogSignature(seen, "sig-1"));
            Assert.False(SpriteAssignGuard.ShouldLogSignature(seen, "sig-1"));
            Assert.True(SpriteAssignGuard.ShouldLogSignature(seen, "sig-2"));
            Assert.False(SpriteAssignGuard.ShouldLogSignature(seen, "sig-2"));
        }

        [Fact]
        public void ShouldLogSignature_HandlesNullSetAndEmptySignature()
        {
            Assert.True(SpriteAssignGuard.ShouldLogSignature(null!, "sig"));
            var seen = new HashSet<string>(StringComparer.Ordinal);
            Assert.True(SpriteAssignGuard.ShouldLogSignature(seen, ""));
            Assert.False(SpriteAssignGuard.ShouldLogSignature(seen, null!));
        }
    }
}
