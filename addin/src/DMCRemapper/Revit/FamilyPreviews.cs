using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using DMCRemapper.Core;

namespace DMCRemapper.Revit
{
    /// <summary>
    /// The 2D look of a loaded family for the mapping window's preview panel: the same line work
    /// Auto-match reads (<see cref="FamilySignatures.Lines"/>: plan symbol first, then Front/Back,
    /// then the 3D outline). A family is opened (Edit Family, closed without saving) only the first
    /// time; after that it comes from memory or from the disk cache (<see cref="FamilyPreviewCache"/>)
    /// until the family is changed or reloaded.
    /// </summary>
    static class FamilyPreviews
    {
        static FamilyPreviewCache _cache;
        static FamilyPreviewCache Cache => _cache ?? (_cache = new FamilyPreviewCache());

        static readonly Dictionary<string, FamilyPreview> _memory = new Dictionary<string, FamilyPreview>(StringComparer.Ordinal);
        static Document _doc;
        static Dictionary<string, Family> _families;

        /// <summary>Stores line work read elsewhere (Auto-match opens every family anyway).</summary>
        public static void Remember(Family family, BlockSymbol lines, string view)
        {
            try
            {
                var key = SignatureCache.Key(family.Name, FamilySignatures.Stamp(family));
                _memory[key] = new FamilyPreview { Family = family.Name, Symbol = lines ?? new BlockSymbol(), View = view ?? "" };
                Cache.Put(key, lines, view);
            }
            catch (Exception) { /* a preview is never worth an error */ }
        }

        /// <summary>True when the family's preview is ready without opening it (memory or disk).</summary>
        public static bool IsReady(Document doc, string familyName)
        {
            var family = Find(doc, familyName);
            if (family == null) return true;   // nothing to open: Get answers at once
            var key = Key(family);
            return _memory.ContainsKey(key) || Cache.TryGet(key, out _);
        }

        /// <summary>The preview of <paramref name="familyName"/>; opens the family when it is not cached.</summary>
        public static FamilyPreview Get(Document doc, string familyName)
        {
            var name = (familyName ?? "").Trim();
            var family = Find(doc, name);
            if (family == null) return new FamilyPreview { Family = name, Note = "Family not found in the model." };
            if (family.IsInPlace) return new FamilyPreview { Family = name, Note = "In-place family: no preview." };
            if (!family.IsEditable) return new FamilyPreview { Family = name, Note = "System family: it cannot be opened for a preview." };

            var key = Key(family);
            if (_memory.TryGetValue(key, out var known)) return known;
            if (Cache.TryGet(key, out var cached))
            {
                cached.Family = name;
                return _memory[key] = cached;
            }

            var preview = new FamilyPreview { Family = name };
            Document fam = null;
            try
            {
                fam = doc.EditFamily(family);
                if (fam != null)
                {
                    preview.Symbol = FamilySignatures.Lines(fam, out string view) ?? new BlockSymbol();
                    preview.View = view;
                    Cache.Put(key, preview.Symbol, view);
                    Cache.Save();
                }
                else preview.Note = "The family could not be opened.";
            }
            catch (Exception ex)
            {
                // Not remembered: tried again next time.
                return new FamilyPreview { Family = name, Note = "The family could not be opened: " + ex.Message };
            }
            finally
            {
                try { fam?.Close(false); } catch (Exception) { }
            }
            return _memory[key] = preview;
        }

        /// <summary>Writes previews read during Auto-match to disk.</summary>
        public static void Save()
        {
            try { _cache?.Save(); } catch (Exception) { }
        }

        static string Key(Family family) => SignatureCache.Key(family.Name, FamilySignatures.Stamp(family));

        static Family Find(Document doc, string name)
        {
            if (doc == null || string.IsNullOrWhiteSpace(name)) return null;
            if (!ReferenceEquals(doc, _doc) || _families == null || !_families.TryGetValue(name.Trim(), out var f) || !f.IsValidObject)
            {
                _doc = doc;
                _families = new Dictionary<string, Family>(StringComparer.OrdinalIgnoreCase);
                foreach (var fam in new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>())
                {
                    var n = (fam.Name ?? "").Trim();
                    if (n.Length > 0 && !_families.ContainsKey(n)) _families[n] = fam;
                }
                _families.TryGetValue(name.Trim(), out f);
            }
            return f;
        }
    }
}
