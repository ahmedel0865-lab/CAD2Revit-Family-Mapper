using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DMCRemapper.Core
{
    /// <summary>One row of a block data table: a block reference exported from AutoCAD
    /// (Data Extraction or similar), with its insertion point and attribute values.</summary>
    public class BlockDataRow
    {
        public string Name = "";
        public double X, Y;                 // insertion point, DWG units, as exported
        public Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public int Line;                    // 1-based row number in the file (header = 1)
    }

    /// <summary>
    /// A block data file (CSV, TXT or XLSX) read into rows. The block name, X and Y columns are
    /// found by their header ("Name", "Position X", "Position Y" from AutoCAD Data Extraction, or
    /// "Block Name", "X", "Insertion X" ...). Every other column is a data column that can be copied
    /// to a Revit parameter.
    /// </summary>
    public class BlockDataTable
    {
        public List<string> Columns = new List<string>();
        public string NameColumn, XColumn, YColumn;
        public List<BlockDataRow> Rows = new List<BlockDataRow>();
        /// <summary>Rows left out because X or Y was not a number.</summary>
        public int BadRows;

        static readonly string[] NameHeaders = { "Name", "Block Name", "BlockName", "Block", "Effective Name", "EffectiveName" };
        static readonly string[] XHeaders = { "Position X", "PositionX", "Insertion X", "InsertionX", "Insertion Point X", "X", "Pos X" };
        static readonly string[] YHeaders = { "Position Y", "PositionY", "Insertion Y", "InsertionY", "Insertion Point Y", "Y", "Pos Y" };

        /// <summary>AutoCAD's own block properties: shown, but not offered for copying by default.</summary>
        public static readonly string[] StandardColumns =
        {
            "Count", "Layer", "Color", "Linetype", "Linetype scale", "Lineweight", "Material", "Plot style", "Transparency",
            "Hyperlink", "Thickness", "Rotation", "Scale X", "Scale Y", "Scale Z", "Position Z", "Insertion Z", "Z",
            "Unit factor", "Units", "Handle", "Description", "Area", "Length", "Closed", "Name", "Block Unit",
        };

        /// <summary>The columns that can be copied (all but name, X and Y).</summary>
        public List<string> DataColumns =>
            Columns.Where(c => !Same(c, NameColumn) && !Same(c, XColumn) && !Same(c, YColumn)).ToList();

        public static bool IsStandardColumn(string column) => StandardColumns.Any(s => Same(s, column));

        /// <summary>The first non-empty value of a column (shown as an example in the window).</summary>
        public string Sample(string column)
        {
            foreach (var r in Rows)
                if (r.Values.TryGetValue(column, out var v) && !string.IsNullOrWhiteSpace(v)) return v;
            return "";
        }

        public static BlockDataTable Load(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".xls")
                throw new InvalidDataException("Old Excel files (.xls) cannot be read. Save it as .xlsx or .csv, or export CSV from Data Extraction.");
            var rows = ext == ".xlsx" || ext == ".xlsm" ? Tables.ReadXlsxRows(path, "") : Tables.ReadCsvRows(path);
            return FromRows(rows);
        }

        /// <summary>First non-empty row = header. Throws InvalidDataException with a plain message
        /// when the name, X or Y column is missing.</summary>
        public static BlockDataTable FromRows(IList<IList<string>> rows)
        {
            var t = new BlockDataTable();
            int h = 0;
            while (h < rows.Count && !rows[h].Any(v => !string.IsNullOrWhiteSpace(v))) h++;
            if (h >= rows.Count) throw new InvalidDataException("The file is empty.");
            var header = rows[h].Select(x => (x ?? "").Trim()).ToList();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in header) if (c.Length > 0 && seen.Add(c)) t.Columns.Add(c);

            t.NameColumn = Find(t.Columns, NameHeaders);
            t.XColumn = Find(t.Columns, XHeaders);
            t.YColumn = Find(t.Columns, YHeaders);
            if (t.XColumn == null || t.YColumn == null)
                throw new InvalidDataException(
                    "The file has no Position X / Position Y columns, so its rows cannot be matched to the blocks. " +
                    "In AutoCAD Data Extraction, tick Position X and Position Y and untick \"Combine identical rows\".");

            for (int i = h + 1; i < rows.Count; i++)
            {
                var r = rows[i];
                if (!r.Any(v => !string.IsNullOrWhiteSpace(v))) continue;
                var d = new BlockDataRow { Line = i + 1 };
                for (int k = 0; k < header.Count; k++)
                {
                    if (header[k].Length == 0 || d.Values.ContainsKey(header[k])) continue;
                    d.Values[header[k]] = k < r.Count ? (r[k] ?? "").Trim() : "";
                }
                var x = Number(d.Values[t.XColumn]);
                var y = Number(d.Values[t.YColumn]);
                if (!x.HasValue || !y.HasValue) { t.BadRows++; continue; }
                d.X = x.Value;
                d.Y = y.Value;
                d.Name = t.NameColumn != null ? d.Values[t.NameColumn] : "";
                t.Rows.Add(d);
            }
            return t;
        }

        static string Find(List<string> columns, string[] names)
        {
            foreach (var n in names)
            {
                var c = columns.FirstOrDefault(x => Same(Squash(x), Squash(n)));
                if (c != null) return c;
            }
            return null;
        }

        static string Squash(string s) => new string((s ?? "").Where(ch => !char.IsWhiteSpace(ch) && ch != '_' && ch != '-').ToArray());

        static bool Same(string a, string b) => string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);

        /// <summary>A coordinate: "1234.5", "1234,5", "1,234.5" or "1234.5 mm".</summary>
        public static double? Number(string text)
        {
            var s = (text ?? "").Trim();
            int end = 0;
            while (end < s.Length && (char.IsDigit(s[end]) || s[end] == '.' || s[end] == ',' || s[end] == '-' || s[end] == '+' || s[end] == 'e' || s[end] == 'E'))
                end++;
            s = s.Substring(0, end);
            if (s.Length == 0) return null;
            if (s.Contains(",") && s.Contains(".")) s = s.Replace(",", "");
            else if (s.Contains(",")) s = s.Replace(",", ".");
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
        }
    }

    /// <summary>One block reference in the DWG's own coordinates (DWG units), for matching.</summary>
    public struct BlockDataPoint
    {
        public string Name, RawName;
        public double X, Y;
        public BlockDataPoint(string name, string rawName, double x, double y)
        {
            Name = name; RawName = rawName; X = x; Y = y;
        }
    }

    /// <summary>Which data row each block got (-1 = none), and how the file's coordinates were lined
    /// up with the drawing: file point * Scale - (Dx, Dy) = block point.</summary>
    public class BlockDataMatch
    {
        public int[] RowOf = new int[0];
        public double Scale = 1, Dx, Dy;
        public int Matched;
        /// <summary>Block names never matched the file's names, so rows were matched by position only.</summary>
        public bool ByPositionOnly;
        public bool Shifted => Math.Abs(Scale - 1) > 1e-9 || Math.Abs(Dx) > 1e-9 || Math.Abs(Dy) > 1e-9;
    }

    /// <summary>
    /// Matches block data rows to blocks by name and insertion point. Each row is used at most once;
    /// the closest pairs are taken first. When the file's coordinates are in another unit or origin
    /// than the drawing Revit sees (another UCS, a drawing moved after export), the scale and shift
    /// that line up the most blocks are found and used.
    /// </summary>
    public static class BlockDataMatcher
    {
        static readonly double[] Scales = { 1, 1000, 0.001, 25.4, 1 / 25.4, 304.8, 1 / 304.8, 12, 1 / 12.0, 10, 0.1, 100, 0.01 };

        public static bool NamesMatch(string rowName, BlockDataPoint b)
        {
            var n = (rowName ?? "").Trim();
            if (n.Length == 0 || n.StartsWith("*") || (b.RawName ?? "").StartsWith("*") || string.IsNullOrEmpty(b.Name)) return true;
            return string.Equals(n, (b.Name ?? "").Trim(), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(n, (b.RawName ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        /// <param name="tolerance">Largest distance between a block and its row, in DWG units.</param>
        public static BlockDataMatch Match(IList<BlockDataPoint> blocks, IList<BlockDataRow> rows, double tolerance)
        {
            var best = Assign(blocks, rows, tolerance, 1, 0, 0, true);
            // Line up the file only when most blocks found no row as it is (a few missing rows are normal).
            if (best.Matched < 0.5 * Math.Min(blocks.Count, rows.Count))
            {
                foreach (var useNames in new[] { true, false })
                {
                    if (!useNames && best.Matched >= Math.Max(1, blocks.Count / 10)) break;   // names work: keep them
                    foreach (var s in Scales)
                        foreach (var (dx, dy) in Offsets(blocks, rows, tolerance, s, useNames))
                        {
                            var m = Assign(blocks, rows, tolerance, s, dx, dy, useNames);
                            if (m.Matched > best.Matched) best = m;
                        }
                }
            }
            return best;
        }

        /// <summary>The most voted shifts (file * scale - block), from up to 200 blocks.</summary>
        static IEnumerable<(double, double)> Offsets(IList<BlockDataPoint> blocks, IList<BlockDataRow> rows, double tol, double scale, bool useNames)
        {
            var votes = new Dictionary<(long, long), (int n, double dx, double dy)>();
            double cell = Math.Max(tol, 1e-9) * 2;
            int step = Math.Max(1, blocks.Count / 200);
            var byName = rows.GroupBy(r => (r.Name ?? "").Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < blocks.Count; i += step)
            {
                var b = blocks[i];
                IEnumerable<BlockDataRow> candidates = rows;
                if (useNames)
                {
                    var list = new List<BlockDataRow>();
                    foreach (var key in new[] { b.Name, b.RawName }.Where(k => k != null).Distinct(StringComparer.OrdinalIgnoreCase))
                        if (byName.TryGetValue(key.Trim(), out var l)) list.AddRange(l);
                    if (list.Count == 0) continue;
                    candidates = list;
                }
                int k = 0;
                foreach (var r in candidates)
                {
                    if (++k > 600) break;
                    double dx = r.X * scale - b.X, dy = r.Y * scale - b.Y;
                    var key = ((long)Math.Floor(dx / cell), (long)Math.Floor(dy / cell));
                    votes[key] = votes.TryGetValue(key, out var v) ? (v.n + 1, v.dx + dx, v.dy + dy) : (1, dx, dy);
                }
            }
            return votes.Values.Where(v => v.n >= 2 || blocks.Count == 1).OrderByDescending(v => v.n).Take(3)
                        .Select(v => (v.dx / v.n, v.dy / v.n));
        }

        static BlockDataMatch Assign(IList<BlockDataPoint> blocks, IList<BlockDataRow> rows, double tol, double scale, double dx, double dy, bool useNames)
        {
            var m = new BlockDataMatch { Scale = scale, Dx = dx, Dy = dy, ByPositionOnly = !useNames, RowOf = Enumerable.Repeat(-1, blocks.Count).ToArray() };
            double cell = Math.Max(tol, 1e-9);
            var grid = new Dictionary<(long, long), List<int>>();
            for (int j = 0; j < rows.Count; j++)
            {
                var key = ((long)Math.Floor((rows[j].X * scale - dx) / cell), (long)Math.Floor((rows[j].Y * scale - dy) / cell));
                if (!grid.TryGetValue(key, out var l)) grid[key] = l = new List<int>();
                l.Add(j);
            }
            var pairs = new List<(double d, int b, int r)>();
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                long cx = (long)Math.Floor(b.X / cell), cy = (long)Math.Floor(b.Y / cell);
                for (long gx = cx - 1; gx <= cx + 1; gx++)
                    for (long gy = cy - 1; gy <= cy + 1; gy++)
                        if (grid.TryGetValue((gx, gy), out var l))
                            foreach (var j in l)
                            {
                                double ex = rows[j].X * scale - dx - b.X, ey = rows[j].Y * scale - dy - b.Y;
                                double d = Math.Sqrt(ex * ex + ey * ey);
                                if (d <= tol && (!useNames || NamesMatch(rows[j].Name, b))) pairs.Add((d, i, j));
                            }
            }
            var used = new bool[rows.Count];
            foreach (var p in pairs.OrderBy(p => p.d))
            {
                if (m.RowOf[p.b] >= 0 || used[p.r]) continue;
                m.RowOf[p.b] = p.r;
                used[p.r] = true;
                m.Matched++;
            }
            return m;
        }
    }

    /// <summary>
    /// The block data choices of one Revit project: the file, the match distance and which column
    /// goes to which Revit parameter. Saved next to the project's mapping as
    /// &lt;project&gt;.blockdata.txt (one "key = value" per line).
    /// </summary>
    public class BlockDataSettings
    {
        public const double DefaultToleranceMm = 50;
        public bool Enabled;
        public string File = "";
        public double ToleranceMm = DefaultToleranceMm;
        /// <summary>Data column -> Revit parameter name (only the columns that are copied).</summary>
        public Dictionary<string, string> Columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool IsActive => Enabled && !string.IsNullOrWhiteSpace(File) && Columns.Values.Any(v => !string.IsNullOrWhiteSpace(v));

        public static string PathFor(string projectMappingPath) =>
            System.IO.Path.ChangeExtension(projectMappingPath ?? "project.xlsx", ".blockdata.txt");

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# DMC Remapper block data: which column of the file goes to which Revit parameter");
            sb.AppendLine("Enabled = " + (Enabled ? "true" : "false"));
            sb.AppendLine("File = " + File);
            sb.AppendLine("ToleranceMm = " + ToleranceMm.ToString("0.###", CultureInfo.InvariantCulture));
            foreach (var kv in Columns.Where(kv => !string.IsNullOrWhiteSpace(kv.Value)))
                sb.AppendLine("Column." + kv.Key + " = " + kv.Value);
            return sb.ToString();
        }

        public static BlockDataSettings Parse(string text)
        {
            var s = new BlockDataSettings();
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var val = line.Substring(eq + 1).Trim();
                if (key.Equals("Enabled", StringComparison.OrdinalIgnoreCase)) s.Enabled = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                else if (key.Equals("File", StringComparison.OrdinalIgnoreCase)) s.File = val;
                else if (key.Equals("ToleranceMm", StringComparison.OrdinalIgnoreCase))
                {
                    var v = BlockDataTable.Number(val);
                    if (v.HasValue && v.Value > 0) s.ToleranceMm = v.Value;
                }
                else if (key.StartsWith("Column.", StringComparison.OrdinalIgnoreCase) && val.Length > 0)
                    s.Columns[key.Substring(7).Trim()] = val;
            }
            return s;
        }

        public static BlockDataSettings Load(string path)
        {
            try { return System.IO.File.Exists(path) ? Parse(System.IO.File.ReadAllText(path)) : new BlockDataSettings(); }
            catch (Exception) { return new BlockDataSettings(); }
        }

        public bool TrySave(string path)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllText(path, ToText(), Encoding.UTF8);
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    /// <summary>What happened when the block data was written, for the result window.</summary>
    public class BlockDataReport
    {
        public string FileName = "";
        public int Elements;          // placed elements that were checked
        public int WithData;          // elements that got at least one value
        public int NoRow;             // elements whose block has rows in the file, but none at this spot
        public int OtherBlocks;       // elements whose block is not in the file at all
        public bool Shifted, ByPositionOnly;
        /// <summary>(parameter, problem, family) -> count, e.g. ("DMC_Circuit", "not found", "Downlight").</summary>
        public Dictionary<(string, string, string), int> Problems = new Dictionary<(string, string, string), int>();
        public int ValuesWritten;
        public string Error;          // the file could not be read

        public void AddProblem(string parameter, string problem, string family)
        {
            var key = (parameter, problem, family ?? "");
            Problems[key] = Problems.TryGetValue(key, out var n) ? n + 1 : 1;
        }

        /// <summary>Plain lines for the result window.</summary>
        public List<string> Lines(bool preview)
        {
            var lines = new List<string>();
            if (Error != null)
            {
                lines.Add($"Block data ({FileName}): not copied. {Error}");
                return lines;
            }
            string verb = preview ? "would get" : "got";
            lines.Add($"Block data ({FileName}): {WithData} of {Elements} {(Elements == 1 ? "element" : "elements")} {verb} values from the file ({ValuesWritten} values).");
            if (NoRow > 0)
                lines.Add($"   {NoRow} {(NoRow == 1 ? "element has" : "elements have")} no row at its location in the file (listed in Needs Review).");
            if (OtherBlocks > 0)
                lines.Add($"   {OtherBlocks} {(OtherBlocks == 1 ? "element's block is" : "elements' blocks are")} not in the file.");
            if (ByPositionOnly)
                lines.Add("   The block names in the file did not match the drawing, so rows were matched by location only.");
            else if (Shifted)
                lines.Add("   The file's coordinates were in another unit or origin than the linked drawing; they were lined up automatically.");
            foreach (var kv in Problems.OrderByDescending(kv => kv.Value))
            {
                var (param, problem, family) = kv.Key;
                lines.Add($"   '{param}' {problem}{(family.Length > 0 ? " on " + family : "")} ({kv.Value} {(kv.Value == 1 ? "element" : "elements")}).");
            }
            return lines;
        }
    }
}
