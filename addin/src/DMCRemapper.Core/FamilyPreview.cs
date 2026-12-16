using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DMCRemapper.Core
{
    /// <summary>The 2D look of a Revit family for the preview panel: its line work as the family
    /// view shows it (feet), the view it came from, or why there is none.</summary>
    public class FamilyPreview
    {
        public string Family = "";
        /// <summary>Line work in the view's own plane (feet); empty when the family has none.</summary>
        public BlockSymbol Symbol = new BlockSymbol();
        /// <summary>Family view the line work was read from, e.g. "Ref. Level" or "Front (3D)".</summary>
        public string View = "";
        /// <summary>Why there is no line work (system family, could not be opened...); "" otherwise.</summary>
        public string Note = "";

        public bool IsEmpty => Symbol == null || Symbol.IsEmpty;
        /// <summary>Read from 3D geometry (the family has no 2D symbol).</summary>
        public bool IsOutline3D => (View ?? "").EndsWith(SymbolSignature.Outline3DSuffix, StringComparison.Ordinal);
    }

    /// <summary>
    /// Family previews kept between runs next to the signature cache (%TEMP%\DMCRemapper\SymbolCache\
    /// previews.txt), keyed like <see cref="SignatureCache"/> (family name + change stamp), so a family
    /// is only opened again when it is new or changed. Deleting the file is safe.
    /// </summary>
    public class FamilyPreviewCache
    {
        public const string FileName = "previews.txt";
        public const int Version = 1;

        readonly string _path;
        readonly Dictionary<string, string> _lines = new Dictionary<string, string>(StringComparer.Ordinal);
        bool _dirty;

        public FamilyPreviewCache(string folder = null)
        {
            _path = Path.Combine(folder ?? SignatureCache.DefaultFolder, FileName);
            try
            {
                if (!File.Exists(_path)) return;
                foreach (var line in File.ReadAllLines(_path, Encoding.UTF8))
                {
                    var f = line.Split(new[] { '\t' }, 3);
                    if (f.Length == 3 && f[0] == "v" + Version) _lines[f[1]] = f[2];
                }
            }
            catch (Exception) { /* unreadable cache = empty cache */ }
        }

        public string FilePath => _path;
        public int Count => _lines.Count;

        /// <summary>True when the family is cached (its preview may be empty: no line work).</summary>
        public bool TryGet(string key, out FamilyPreview preview)
        {
            preview = null;
            if (!_lines.TryGetValue(key, out var text)) return false;
            var f = text.Split(new[] { '\t' }, 2);
            var sym = f.Length == 2 ? BlockSymbol.FromText(f[1]) : null;
            if (sym == null)
            {
                _lines.Remove(key);   // damaged line: read again
                return false;
            }
            preview = new FamilyPreview { View = f[0], Symbol = sym };
            return true;
        }

        public void Put(string key, BlockSymbol symbol, string view)
        {
            _lines[key] = (view ?? "").Replace('\t', ' ') + "\t" + (symbol ?? new BlockSymbol()).ToText();
            _dirty = true;
        }

        /// <summary>Writes the file (creating the folder). Returns false when it cannot be written.</summary>
        public bool Save()
        {
            if (!_dirty) return true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                var tmp = _path + ".tmp";
                File.WriteAllLines(tmp, _lines.Select(kv => "v" + Version + "\t" + kv.Key + "\t" + kv.Value), new UTF8Encoding(false));
                if (File.Exists(_path)) File.Delete(_path);
                File.Move(tmp, _path);
                _dirty = false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
