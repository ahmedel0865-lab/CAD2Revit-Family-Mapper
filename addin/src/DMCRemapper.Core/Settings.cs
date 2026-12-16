using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace DMCRemapper.Core
{
    /// <summary>
    /// User settings, stored as a plain key = value file at
    /// %AppData%\DMCRemapper\settings.ini (created with defaults on first run; copied once from the
    /// former tool name's folder, see AppStorage).
    /// Edit it in Notepad; changes apply the next time a command runs.
    /// </summary>
    public class Settings
    {
        // Duplicate protection
        public double DuplicateToleranceMm = 50.0;
        public bool DuplicateSameTypeOnly = false;     // false: any type of the same family counts
        // DWG reading
        public bool IncludeNestedBlocks = false;
        public bool SimplifyBlockNames = true;         // group Revit-exported / file-prefixed names
        // Hosting
        public double HostSearchDistanceMm = 6000.0;   // never searches past the next level
        public double WallSearchDistanceMm = 500.0;
        public double SlabSearchToleranceMm = 500.0;   // Slab (below): search this far below the level
        public bool SearchRevitLinks = true;
        public bool FallbackToUnhosted = true;
        public bool DebugHosting = false;              // per-point hosting details in the log
        public bool CenterGeometryOnCadPoint = false;  // vertical planes: centre the family geometry on the CAD point (off: origin on the point)
        // Vertical planes: DWG wall-line score weights (see Core.WallLineScorer)
        public ScoreWeights LineScore = new ScoreWeights();
        /// <summary>After Preview/Run, draw the line chosen for each vertical-plane block as detail lines.</summary>
        public bool ShowDetection = false;
        // Auto-match by symbol geometry (see Core.SymbolMatcher)
        public SymbolScoreWeights SymbolScore = new SymbolScoreWeights();
        // Output
        /// <summary>Write into the Comments parameter of placed elements ("DMC: &lt;block&gt;", and
        /// "DMC: Host = Reference Plane" on fallback elements). Off by default: Comments is left untouched.</summary>
        public bool WriteComments = false;
        // Remembered between runs
        public string LastMappingPath = "";
        public string LastDwg = "";                    // DWG (link type name) picked last time: pre-selected next time
        // Mapping window (remembered)
        public string DefaultHost = "";                // Host default of the setup row ("" = None)
        public string WindowPlacement = "";            // left,top,width,height,maximized
        public string GridColumns = "";                // column key:width;...
        public string ShownColumns = "";               // optional columns shown (Columns menu)
        public bool AdvancedOpen = false;
        public string FamilyCategory = "";            // Family category filter of the mapping window ("" = all)
        public bool PreviewPanelIntroduced = false;    // 0.41: the preview panel is shown once for everyone

        public static string DefaultPath =>
            Path.Combine(AppStorage.Root, "settings.ini");

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static Settings Load(string path = null)
        {
            path = path ?? DefaultPath;
            var s = new Settings();
            if (!File.Exists(path))
            {
                TrySave(s, path);
                return s;
            }
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                var val = line.Substring(eq + 1).Trim();
                s.Apply(key, val);
            }
            return s;
        }

        void Apply(string key, string val)
        {
            double D(double old) => double.TryParse(val, NumberStyles.Float, Inv, out var d) ? d : old;
            bool B(bool old) => bool.TryParse(val, out var b) ? b : val == "1" ? true : val == "0" ? false : old;
            switch (key)
            {
                case "duplicatetolerancemm": DuplicateToleranceMm = D(DuplicateToleranceMm); break;
                case "duplicatesametypeonly": DuplicateSameTypeOnly = B(DuplicateSameTypeOnly); break;
                case "includenestedblocks": IncludeNestedBlocks = B(IncludeNestedBlocks); break;
                case "simplifyblocknames": SimplifyBlockNames = B(SimplifyBlockNames); break;
                case "hostsearchdistancemm": HostSearchDistanceMm = D(HostSearchDistanceMm); break;
                case "wallsearchdistancemm": WallSearchDistanceMm = D(WallSearchDistanceMm); break;
                case "slabsearchtolerancemm": SlabSearchToleranceMm = D(SlabSearchToleranceMm); break;
                case "searchrevitlinks": SearchRevitLinks = B(SearchRevitLinks); break;
                case "fallbacktounhosted": FallbackToUnhosted = B(FallbackToUnhosted); break;
                case "debughosting": DebugHosting = B(DebugHosting); break;
                // "CenterFamiliesOnCadPoint" (0.16-0.20, default true) is ignored on purpose: settings.ini files
                // written by those versions all say true, and centring by bounding box could push families far away.
                case "centergeometryoncadpoint": CenterGeometryOnCadPoint = B(CenterGeometryOnCadPoint); break;
                // "WriteBlockNameToComments" (up to 0.29, default true) is ignored on purpose: settings.ini files
                // written by those versions all say true. Comments are now left empty unless WriteComments = true.
                case "linescoretouch": LineScore.Touch = D(LineScore.Touch); break;
                case "linescoredistance": LineScore.Distance = D(LineScore.Distance); break;
                case "linescorelength": LineScore.Length = D(LineScore.Length); break;
                case "linescorecontinuity": LineScore.Continuity = D(LineScore.Continuity); break;
                case "linescorecontinuitymax": LineScore.ContinuityMax = (int)Math.Max(0, D(LineScore.ContinuityMax)); break;
                case "linescoreambiguouspercent": LineScore.AmbiguousPercent = D(LineScore.AmbiguousPercent); break;
                case "symbolscoreshape": SymbolScore.Shape = D(SymbolScore.Shape); break;
                case "symbolscorecounts": SymbolScore.Counts = D(SymbolScore.Counts); break;
                case "symbolscoreaspect": SymbolScore.Aspect = D(SymbolScore.Aspect); break;
                case "symbolscoreraster": SymbolScore.Raster = D(SymbolScore.Raster); break;
                case "symbolscorename": SymbolScore.Name = D(SymbolScore.Name); break;
                case "symbolautomatchscore": SymbolScore.AutoMatch = D(SymbolScore.AutoMatch); break;
                case "symbolminimumscore": SymbolScore.Minimum = D(SymbolScore.Minimum); break;
                case "symbolambiguouspercent": SymbolScore.AmbiguousPercent = D(SymbolScore.AmbiguousPercent); break;
                case "showdetection": ShowDetection = B(ShowDetection); break;
                case "writecomments": WriteComments = B(WriteComments); break;
                case "lastmappingpath": LastMappingPath = val; break;
                case "lastdwg": LastDwg = val; break;
                case "defaulthost": DefaultHost = val; break;
                case "windowplacement": WindowPlacement = val; break;
                case "gridcolumns": GridColumns = val; break;
                case "showncolumns": ShownColumns = val; break;
                case "advancedopen": AdvancedOpen = B(AdvancedOpen); break;
                case "familycategory": FamilyCategory = val; break;
                case "previewpanelintroduced": PreviewPanelIntroduced = B(PreviewPanelIntroduced); break;
            }
        }

        public string ToIni()
        {
            string F(double d) => d.ToString("0.###", Inv);
            string Bo(bool b) => b ? "true" : "false";
            var sb = new StringBuilder();
            sb.AppendLine("# DMC Remapper settings - edit in Notepad, then run the command again.");
            sb.AppendLine();
            sb.AppendLine("# Existing instance closer than this (mm, in plan) on the same level = duplicate, skipped.");
            sb.AppendLine("DuplicateToleranceMm = " + F(DuplicateToleranceMm));
            sb.AppendLine("# false: any type of the same family counts as a duplicate; true: only the same type.");
            sb.AppendLine("DuplicateSameTypeOnly = " + Bo(DuplicateSameTypeOnly));
            sb.AppendLine("# Default for the 'include nested blocks' checkbox.");
            sb.AppendLine("IncludeNestedBlocks = " + Bo(IncludeNestedBlocks));
            sb.AppendLine("# Group block names: remove the '<file>.dwg.' prefix and, for DWGs exported from Revit,");
            sb.AppendLine("# the '-<element id>-<view name>' suffix, so all instances of a block share one row.");
            sb.AppendLine("SimplifyBlockNames = " + Bo(SimplifyBlockNames));
            sb.AppendLine("# Max distance (mm) above the level to look for a ceiling/slab (never past the next level).");
            sb.AppendLine("HostSearchDistanceMm = " + F(HostSearchDistanceMm));
            sb.AppendLine("# Host_Type = wall: starting value of the window's Wall search distance (mm, plan distance to the wall).");
            sb.AppendLine("WallSearchDistanceMm = " + F(WallSearchDistanceMm));
            sb.AppendLine("# Slab (below) searches this far below the level (mm). Slab (above) uses the range set in the mapping window.");
            sb.AppendLine("SlabSearchToleranceMm = " + F(SlabSearchToleranceMm));
            sb.AppendLine("# Also host on faces in linked Revit models.");
            sb.AppendLine("SearchRevitLinks = " + Bo(SearchRevitLinks));
            sb.AppendLine("# No host found: true = place unhosted at the row offset; false = report as failed.");
            sb.AppendLine("FallbackToUnhosted = " + Bo(FallbackToUnhosted));
            sb.AppendLine("# true: add a DEBUG line per point to the log (linked yes/no, link, host element id and");
            sb.AppendLine("# category, face normal, final Host of the placed instance).");
            sb.AppendLine("DebugHosting = " + Bo(DebugHosting));
            sb.AppendLine("# Vertical planes: false (default) = the family's origin (insertion point) sits on the CAD point;");
            sb.AppendLine("# true = its geometry (bounding box) is centred on the point along the plane instead.");
            sb.AppendLine("CenterGeometryOnCadPoint = " + Bo(CenterGeometryOnCadPoint));
            sb.AppendLine("# Vertical planes with no Revit wall/column within the search: each DWG line (any layer, longer than");
            sb.AppendLine("# 300 mm, within the line search distance of the block outline) gets a score; the highest wins.");
            sb.AppendLine("# Touch: the line touches the block outline or passes within 20 mm of the insertion point.");
            sb.AppendLine("LineScoreTouch = " + F(LineScore.Touch));
            sb.AppendLine("# Distance: up to this much for a line on the outline, down to 0 at the search distance.");
            sb.AppendLine("LineScoreDistance = " + F(LineScore.Distance));
            sb.AppendLine("# Length: up to this much for a line of 3000 mm or longer.");
            sb.AppendLine("LineScoreLength = " + F(LineScore.Length));
            sb.AppendLine("# Continuity: this much per other block touching the same line (5 mm / 0.5 deg), at most ContinuityMax blocks.");
            sb.AppendLine("LineScoreContinuity = " + F(LineScore.Continuity));
            sb.AppendLine("LineScoreContinuityMax = " + LineScore.ContinuityMax.ToString(Inv));
            sb.AppendLine("# The two best lines closer than this (percent): Needs Review 'Ambiguous wall line'.");
            sb.AppendLine("LineScoreAmbiguousPercent = " + F(LineScore.AmbiguousPercent));
            sb.AppendLine("# Draw the chosen line of each vertical-plane block as detail lines after Preview/Run (also a checkbox in the window).");
            sb.AppendLine("ShowDetection = " + Bo(ShowDetection));
            sb.AppendLine("# Auto-match by symbol geometry: each CAD block symbol is compared with the symbol of every loaded");
            sb.AppendLine("# family (Ref. Level, Front or Back view). Score 0-100 = weighted mix of the parts below.");
            sb.AppendLine("# Shape: overlap of the two outlines (best of 4 rotations x mirrored).");
            sb.AppendLine("SymbolScoreShape = " + F(SymbolScore.Shape));
            sb.AppendLine("# Counts: element mix, the share of the line work that is curved (arcs, circles) vs straight.");
            sb.AppendLine("SymbolScoreCounts = " + F(SymbolScore.Counts));
            sb.AppendLine("# Aspect: width / height.");
            sb.AppendLine("SymbolScoreAspect = " + F(SymbolScore.Aspect));
            sb.AppendLine("# Raster: 64 x 64 picture overlap (backup). 0 = off.");
            sb.AppendLine("SymbolScoreRaster = " + F(SymbolScore.Raster));
            sb.AppendLine("# Name: similar block and family names add at most this many points (tie-breaker only).");
            sb.AppendLine("SymbolScoreName = " + F(SymbolScore.Name));
            sb.AppendLine("# Selected automatically at this score or more; below SymbolMinimumScore the block stays unmatched.");
            sb.AppendLine("SymbolAutoMatchScore = " + F(SymbolScore.AutoMatch));
            sb.AppendLine("SymbolMinimumScore = " + F(SymbolScore.Minimum));
            sb.AppendLine("# The two best families closer than this (percent): Needs Review 'Ambiguous symbol match'.");
            sb.AppendLine("SymbolAmbiguousPercent = " + F(SymbolScore.AmbiguousPercent));
            sb.AppendLine("# Write 'CAD: <block name>' into each placed element's Comments.");
            sb.AppendLine("WriteComments = " + Bo(WriteComments));
            sb.AppendLine();
            sb.AppendLine("# Remembered automatically.");
            sb.AppendLine("LastMappingPath = " + LastMappingPath);
            sb.AppendLine("LastDwg = " + LastDwg);
            sb.AppendLine("DefaultHost = " + DefaultHost);
            sb.AppendLine("WindowPlacement = " + WindowPlacement);
            sb.AppendLine("GridColumns = " + GridColumns);
            sb.AppendLine("ShownColumns = " + ShownColumns);
            sb.AppendLine("AdvancedOpen = " + Bo(AdvancedOpen));
            sb.AppendLine("FamilyCategory = " + FamilyCategory);
            sb.AppendLine("PreviewPanelIntroduced = " + Bo(PreviewPanelIntroduced));
            return sb.ToString();
        }

        public static bool TrySave(Settings s, string path = null)
        {
            try
            {
                path = path ?? DefaultPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, s.ToIni(), new UTF8Encoding(false));
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
