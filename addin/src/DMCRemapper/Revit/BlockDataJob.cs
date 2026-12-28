using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using DMCRemapper.Core;

namespace DMCRemapper.Revit
{
    /// <summary>
    /// Copies block data (attributes exported from AutoCAD, e.g. circuit, panel, load) to the
    /// parameters the user chose, inside the placement transaction (so Preview counts it and one
    /// Ctrl+Z undoes it). Each placed element gets the file row of its block, matched by block name
    /// and insertion point in the DWG's own coordinates. Only instance parameters are written: a
    /// type parameter would change every element of that type.
    /// </summary>
    public class BlockDataJob
    {
        public BlockDataSettings Settings;
        public BlockDataTable Table;
        public BlockDataReport Report = new BlockDataReport();

        /// <summary>Reads the file now (it may have changed since the window was opened). A file that
        /// cannot be read leaves <see cref="BlockDataReport.Error"/> set and writes nothing.</summary>
        public static BlockDataJob Load(BlockDataSettings settings)
        {
            var job = new BlockDataJob { Settings = settings };
            job.Report.FileName = Path.GetFileName(settings.File ?? "");
            try
            {
                if (!File.Exists(settings.File)) job.Report.Error = "The file was not found: " + settings.File;
                else job.Table = BlockDataTable.Load(settings.File);
            }
            catch (IOException ex) { job.Report.Error = "The file could not be opened (is it open in Excel?): " + ex.Message; }
            catch (Exception ex) { job.Report.Error = ex.Message; }
            return job;
        }

        public void Write(Document doc, IEnumerable<(ElementId id, BlockRef block, PlacementResult result)> placed)
        {
            if (Table == null) return;
            var items = placed.Where(p => p.id != null && p.block != null).ToList();
            var columns = Settings.Columns.Where(kv => !string.IsNullOrWhiteSpace(kv.Value) && Table.Columns.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)).ToList();
            foreach (var kv in Settings.Columns.Where(kv => !string.IsNullOrWhiteSpace(kv.Value) && !Table.Columns.Contains(kv.Key, StringComparer.OrdinalIgnoreCase)))
                Report.AddProblem(kv.Value, $"was not filled: the file has no '{kv.Key}' column any more", "");
            Report.Elements = items.Count;
            if (items.Count == 0 || columns.Count == 0) return;

            // Every block in the DWG's own coordinates (the units the file was exported in).
            var points = new List<BlockDataPoint>();
            double unitMm = 304.8;
            foreach (var (_, block, _) in items)
            {
                var src = block.Original ?? block;
                var p = src.Point;
                if (src.Link != null)
                {
                    p = src.Link.Inverse.OfPoint(p);
                    unitMm = src.Link.BasisX.GetLength() * 304.8;
                }
                points.Add(new BlockDataPoint(src.Name, src.RawName, p.X, p.Y));
            }
            double tolerance = Math.Max(Settings.ToleranceMm, 1) / Math.Max(unitMm, 1e-9);
            var match = BlockDataMatcher.Match(points, Table.Rows, tolerance);
            Report.Shifted = match.Shifted;
            Report.ByPositionOnly = match.ByPositionOnly;

            var namesInFile = new HashSet<string>(Table.Rows.Select(r => (r.Name ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
            bool anyAnonymousRow = namesInFile.Any(n => n.Length == 0 || n.StartsWith("*"));
            for (int i = 0; i < items.Count; i++)
            {
                var (id, block, result) = items[i];
                var element = doc.GetElement(id);
                if (element == null) continue;
                int row = match.RowOf[i];
                if (row < 0)
                {
                    bool inFile = match.ByPositionOnly || anyAnonymousRow || block.IsAnonymous ||
                                  namesInFile.Contains(points[i].Name ?? "") || namesInFile.Contains(points[i].RawName ?? "");
                    if (inFile)
                    {
                        Report.NoRow++;
                        if (result != null)
                        {
                            const string reason = "No row for this block in the block data file";
                            result.Review = string.IsNullOrEmpty(result.Review) ? reason : result.Review + "; " + reason;
                        }
                    }
                    else Report.OtherBlocks++;
                    continue;
                }
                var values = Table.Rows[row].Values;
                string family = (element as FamilyInstance)?.Symbol?.FamilyName ?? "";
                int written = 0;
                foreach (var kv in columns)
                {
                    if (!values.TryGetValue(kv.Key, out var value) || string.IsNullOrWhiteSpace(value)) continue;
                    var problem = Set(doc, element, kv.Value.Trim(), value.Trim());
                    if (problem == null) written++;
                    else Report.AddProblem(kv.Value.Trim(), problem, family);
                }
                Report.ValuesWritten += written;
                if (written > 0) Report.WithData++;
            }
        }

        /// <summary>Writes one value; returns null, or why it was not written.</summary>
        static string Set(Document doc, Element element, string name, string value)
        {
            var p = element.LookupParameter(name);
            if (p == null)
            {
                var type = doc.GetElement(element.GetTypeId());
                return type?.LookupParameter(name) != null
                    ? "is a type parameter, so it was not written (it would change every element of that type)"
                    : "was not found - add it as an instance project parameter (Manage > Project Parameters)";
            }
            if (p.IsReadOnly) return "is read-only";
            try
            {
                switch (p.StorageType)
                {
                    case StorageType.String:
                        return p.Set(value) ? null : "could not be written";
                    case StorageType.Integer:
                    {
                        var v = value.ToLowerInvariant();
                        int? n = v == "yes" || v == "true" || v == "y" ? 1 : v == "no" || v == "false" || v == "n" ? 0
                               : BlockDataTable.Number(value) is double d ? (int)Math.Round(d) : (int?)null;
                        if (n == null) return $"needs a whole number (got '{value}')";
                        return p.Set(n.Value) ? null : "could not be written";
                    }
                    case StorageType.Double:
                    {
                        if (p.SetValueString(value)) return null;
                        var d = BlockDataTable.Number(value);
                        if (d == null) return $"needs a number (got '{value}')";
                        if (p.SetValueString(d.Value.ToString(CultureInfo.CurrentCulture))) return null;
                        if (p.SetValueString(d.Value.ToString(CultureInfo.InvariantCulture))) return null;
                        return p.Set(d.Value) ? null : "could not be written";
                    }
                    default:
                        return "is not a text or number parameter";
                }
            }
            catch (Exception)
            {
                return "could not be written";
            }
        }

        /// <summary>Instance parameter names offered in the Block data window: project parameters
        /// bound to instances, and the writable text/number/yes-no parameters of one placed instance
        /// of every family type in the model.</summary>
        public static List<string> ParameterNames(Document doc)
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var it = doc.ParameterBindings.ForwardIterator();
                while (it.MoveNext())
                    if (it.Current is InstanceBinding && it.Key is Definition def && !string.IsNullOrWhiteSpace(def.Name))
                        names.Add(def.Name);
            }
            catch (Exception) { }
            try
            {
                var seen = new HashSet<long>();
                foreach (var fi in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
                {
                    if (!seen.Add(Compat.IdValue(fi.GetTypeId()))) continue;
                    foreach (Parameter p in fi.Parameters)
                        if (!p.IsReadOnly && p.StorageType != StorageType.ElementId && p.StorageType != StorageType.None &&
                            !string.IsNullOrWhiteSpace(p.Definition?.Name))
                            names.Add(p.Definition.Name);
                    if (seen.Count > 400) break;
                }
            }
            catch (Exception) { }
            return names.ToList();
        }
    }
}
