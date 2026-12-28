using System.Collections.Generic;
using System.IO;
using System.Linq;
using DMCRemapper.Core;
using Xunit;

namespace DMCRemapper.Core.Tests
{
    public class BlockDataTests
    {
        static BlockDataTable Table(string csv) => BlockDataTable.FromRows(Tables.ParseCsv(csv));

        const string Extraction =
            "Count,Name,Position X,Position Y,Position Z,CIRCUIT,PANEL,WATT\r\n" +
            "1,LIGHT-A,1000,2000,0,L1-01,DB-L1,36\r\n" +
            "1,LIGHT-A,4000,2000,0,L1-02,DB-L1,36\r\n" +
            "1,SOCKET,1000,500,0,P1-03,DB-P1,\r\n";

        [Fact]
        public void ReadsDataExtractionCsv()
        {
            var t = Table(Extraction);
            Assert.Equal("Name", t.NameColumn);
            Assert.Equal("Position X", t.XColumn);
            Assert.Equal("Position Y", t.YColumn);
            Assert.Equal(3, t.Rows.Count);
            Assert.Equal(new[] { "Count", "Position Z", "CIRCUIT", "PANEL", "WATT" }, t.DataColumns);
            Assert.True(BlockDataTable.IsStandardColumn("Position Z"));
            Assert.False(BlockDataTable.IsStandardColumn("CIRCUIT"));
            Assert.Equal("L1-02", t.Rows[1].Values["circuit"]);
            Assert.Equal("36", t.Sample("WATT"));
        }

        [Fact]
        public void TabSeparatedAndSemicolonFilesAreRead()
        {
            Assert.Equal(2, Table("Block Name\tX\tY\tCCT\nA\t1\t2\tC1\nB\t3\t4\tC2\n").Rows.Count);
            var semi = Table("Name;Insertion X;Insertion Y;CCT\nA;1,5;2;C1\n");
            Assert.Equal(1.5, semi.Rows[0].X, 6);
        }

        [Fact]
        public void MissingPositionColumnsSaysHowToFixIt()
        {
            var ex = Assert.Throws<InvalidDataException>(() => Table("Count,Name,CIRCUIT\n3,LIGHT-A,L1\n"));
            Assert.Contains("Combine identical rows", ex.Message);
        }

        [Fact]
        public void RowsWithoutNumbersAreCounted()
        {
            var t = Table("Name,X,Y\nA,1,2\nB,,3\nTotal,abc,1\n");
            Assert.Single(t.Rows);
            Assert.Equal(2, t.BadRows);
        }

        [Theory]
        [InlineData("1234.5", 1234.5)]
        [InlineData("1234,5", 1234.5)]
        [InlineData("1,234.5", 1234.5)]
        [InlineData("-12.5 mm", -12.5)]
        [InlineData("", null)]
        [InlineData("abc", null)]
        public void Numbers(string text, double? expected) => Assert.Equal(expected, BlockDataTable.Number(text));

        static List<BlockDataPoint> Blocks(params (string name, double x, double y)[] b) =>
            b.Select(x => new BlockDataPoint(x.name, x.name, x.x, x.y)).ToList();

        [Fact]
        public void MatchesByNameAndLocation()
        {
            var t = Table(Extraction);
            var blocks = Blocks(("SOCKET", 1001, 499), ("LIGHT-A", 3999, 2002), ("LIGHT-A", 1000, 2000), ("LIGHT-A", 9000, 9000));
            var m = BlockDataMatcher.Match(blocks, t.Rows, 50);
            Assert.Equal(new[] { 2, 1, 0, -1 }, m.RowOf);
            Assert.Equal(3, m.Matched);
            Assert.False(m.Shifted);
        }

        [Fact]
        public void AnotherBlockAtTheSameSpotIsNotUsed()
        {
            var t = Table(Extraction);
            var m = BlockDataMatcher.Match(Blocks(("SOCKET", 1000, 2000), ("LIGHT-A", 1000, 500), ("LIGHT-A", 1000, 2000), ("LIGHT-A", 4000, 2000)), t.Rows, 50);
            Assert.Equal(new[] { -1, -1, 0, 1 }, m.RowOf);
        }

        [Fact]
        public void EachRowIsUsedOnce_ClosestFirst()
        {
            var t = Table("Name,X,Y,C\nA,0,0,c1\n");
            var m = BlockDataMatcher.Match(Blocks(("A", 30, 0), ("A", 5, 0)), t.Rows, 50);
            Assert.Equal(new[] { -1, 0 }, m.RowOf);
        }

        [Fact]
        public void AnonymousDynamicBlocksMatchByLocation()
        {
            var t = Table("Name,X,Y,C\nSOCKET-DYN,100,100,c1\n");
            var blocks = new List<BlockDataPoint> { new BlockDataPoint("*U12", "*U12", 100, 100) };
            Assert.Equal(0, BlockDataMatcher.Match(blocks, t.Rows, 10).RowOf[0]);
        }

        [Fact]
        public void ShiftedOrigin_IsLinedUp()
        {
            // The file was exported in another UCS: every point is 50000 / 20000 away.
            var t = Table("Name,X,Y,C\nA,50000,20000,a\nB,53000,20000,b\nA,50000,26000,c\nB,51000,21000,d\n");
            var blocks = Blocks(("A", 0, 0), ("B", 3000, 0), ("A", 0, 6000), ("B", 1000, 1000));
            var m = BlockDataMatcher.Match(blocks, t.Rows, 50);
            Assert.Equal(4, m.Matched);
            Assert.True(m.Shifted);
            Assert.Equal(new[] { 0, 1, 2, 3 }, m.RowOf);
        }

        [Fact]
        public void MetresInTheFile_MillimetresInTheDrawing()
        {
            var t = Table("Name,X,Y,C\nA,1.0,2.0,a\nA,4.5,2.0,b\nA,7.25,3.0,c\n");
            var blocks = Blocks(("A", 1000, 2000), ("A", 4500, 2000), ("A", 7250, 3000));
            var m = BlockDataMatcher.Match(blocks, t.Rows, 20);
            Assert.Equal(3, m.Matched);
            Assert.Equal(1000, m.Scale, 6);
        }

        [Fact]
        public void NamesThatNeverMatch_FallBackToLocation()
        {
            var t = Table("Name,X,Y,C\nX1,0,0,a\nX2,3000,0,b\n");
            var m = BlockDataMatcher.Match(Blocks(("A", 0, 0), ("B", 3000, 0)), t.Rows, 20);
            Assert.Equal(2, m.Matched);
            Assert.True(m.ByPositionOnly);
        }

        [Fact]
        public void SettingsRoundTrip()
        {
            var s = new BlockDataSettings { Enabled = true, File = @"C:\Jobs\data.csv", ToleranceMm = 25 };
            s.Columns["CIRCUIT"] = "DMC_Circuit";
            s.Columns["PANEL"] = "Panel Name";
            s.Columns["WATT"] = "";
            var back = BlockDataSettings.Parse(s.ToText());
            Assert.True(back.Enabled);
            Assert.Equal(@"C:\Jobs\data.csv", back.File);
            Assert.Equal(25, back.ToleranceMm);
            Assert.Equal(2, back.Columns.Count);
            Assert.Equal("Panel Name", back.Columns["panel"]);
            Assert.True(back.IsActive);
            Assert.False(new BlockDataSettings { Enabled = true, File = "x.csv" }.IsActive);
            Assert.EndsWith("p_1.blockdata.txt", BlockDataSettings.PathFor(@"C:\a\p_1.xlsx"));
        }

        [Fact]
        public void ReportLines()
        {
            var r = new BlockDataReport { FileName = "data.csv", Elements = 10, WithData = 7, NoRow = 1, OtherBlocks = 2, ValuesWritten = 14 };
            r.AddProblem("Wattage", "is a type parameter", "Downlight");
            r.AddProblem("Wattage", "is a type parameter", "Downlight");
            var lines = r.Lines(false);
            Assert.StartsWith("Block data (data.csv): 7 of 10 elements got values", lines[0]);
            Assert.Contains(lines, l => l.Contains("'Wattage' is a type parameter on Downlight (2 elements)"));
            Assert.Contains("would get", r.Lines(true)[0]);
        }
    }
}
