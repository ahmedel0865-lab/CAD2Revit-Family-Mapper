using System;
using System.IO;
using DMCRemapper.Core;
using Xunit;

namespace DMCRemapper.Core.Tests
{
    public class FamilyPreviewTests
    {
        static BlockSymbol Square()
        {
            var s = new BlockSymbol();
            s.AddPath(new[] { 0.0, 0, 1.96850393700787, 0, 1.96850393700787, 1.96850393700787, 0, 1.96850393700787, 0, 0 }, SymbolKind.Polyline);
            s.AddPath(new[] { 0.5, 0.25, 1.0, 0.75 }, SymbolKind.Line);
            s.Circles = 1;
            return s;
        }

        [Fact]
        public void BlockSymbolTextRoundTrips()
        {
            var a = Square();
            var b = BlockSymbol.FromText(a.ToText());
            Assert.NotNull(b);
            Assert.Equal(a.Paths.Count, b.Paths.Count);
            Assert.Equal(a.PointCount, b.PointCount);
            Assert.Equal(a.Lines, b.Lines);
            Assert.Equal(a.Circles, b.Circles);
            for (int k = 0; k < a.Paths.Count; k++)
                for (int i = 0; i < a.Paths[k].Length; i++)
                    Assert.True(Math.Abs(a.Paths[k][i] - b.Paths[k][i]) < 1e-4);
            Assert.Equal(a.SizeText(), b.SizeText());   // 600 x 600 mm
        }

        [Fact]
        public void EmptyAndDamagedText()
        {
            var empty = BlockSymbol.FromText(new BlockSymbol().ToText());
            Assert.NotNull(empty);
            Assert.True(empty.IsEmpty);
            Assert.Null(BlockSymbol.FromText("1,x,3,4|1,0,0"));
            Assert.Null(BlockSymbol.FromText(null));
        }

        [Fact]
        public void PreviewCacheKeepsLineWorkAndView()
        {
            var dir = Path.Combine(Path.GetTempPath(), "dmc-preview-" + Guid.NewGuid().ToString("N"));
            try
            {
                var key = SignatureCache.Key("Downlight", "g1");
                var cache = new FamilyPreviewCache(dir);
                Assert.False(cache.TryGet(key, out _));
                cache.Put(key, Square(), "Ref. Level");
                cache.Put(SignatureCache.Key("Empty", "g2"), null, "");
                Assert.True(cache.Save());

                var again = new FamilyPreviewCache(dir);
                Assert.Equal(2, again.Count);
                Assert.True(again.TryGet(key, out var p));
                Assert.Equal("Ref. Level", p.View);
                Assert.Equal("600 x 600 mm", p.Symbol.SizeText());
                Assert.False(p.IsOutline3D);
                Assert.True(again.TryGet(SignatureCache.Key("Empty", "g2"), out var e));
                Assert.True(e.IsEmpty);
                Assert.False(again.TryGet(SignatureCache.Key("Downlight", "g2"), out _));   // family changed
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
