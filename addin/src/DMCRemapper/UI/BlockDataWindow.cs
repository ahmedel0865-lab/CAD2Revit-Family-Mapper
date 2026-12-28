using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DMCRemapper.Core;
using Microsoft.Win32;

namespace DMCRemapper.UI
{
    /// <summary>
    /// Block data: pick the file exported from AutoCAD (Data Extraction CSV), then choose for each
    /// of its columns the Revit parameter it is copied to, or "(Don't copy)". The choices are saved
    /// for the project and used by every Preview / Place families.
    /// </summary>
    public class BlockDataWindow : Window
    {
        const double S = Theme.Space;
        public const string DontCopy = "(Don't copy)";

        readonly MappingSession _s;
        readonly List<string> _parameters;
        readonly TextBox _file = new TextBox { IsReadOnly = true, MinWidth = 360 };
        readonly TextBlock _status = Theme.Text("", Theme.LabelSize, muted: true);
        readonly Grid _columns = new Grid();
        readonly TextBox _tolerance = new TextBox { Width = 90 };
        readonly CheckBox _enabled = new CheckBox { Content = "Copy block data when placing families" };
        readonly Dictionary<string, ComboBox> _choices = new Dictionary<string, ComboBox>(StringComparer.OrdinalIgnoreCase);
        BlockDataTable _table;

        public bool Saved { get; private set; }

        public BlockDataWindow(MappingSession session, Window owner)
        {
            _s = session;
            Dialogs.Prepare(this, "DMC Remapper - Block data", 760, 640, owner);
            MinWidth = 620;
            MinHeight = 480;
            try { _parameters = session.ParameterNames?.Invoke() ?? new List<string>(); }
            catch (Exception) { _parameters = new List<string>(); }

            var root = new DockPanel { Margin = new Thickness(3 * S, 2 * S, 3 * S, 2 * S) };

            var top = new StackPanel();
            var head = Theme.Text("Copy block data to Revit parameters", 15, bold: true);
            head.HorizontalAlignment = HorizontalAlignment.Left;
            top.Children.Add(head);
            var intro = Theme.Text("Revit cannot read block attributes (circuit, panel, load...) from a linked DWG. Export them from AutoCAD, " +
                "pick the file here and choose the parameter each column goes to. Every placed element gets the row of its block at the same location.",
                Theme.LabelSize, muted: true);
            intro.TextWrapping = TextWrapping.Wrap;
            intro.Margin = new Thickness(0, S / 2, 0, 1.5 * S);
            top.Children.Add(intro);

            var fileRow = new DockPanel { Margin = new Thickness(0, 0, 0, S / 2) };
            var browse = Theme.Button(this, "Browse...", (o, e) => Browse(), "Pick the CSV, TXT or XLSX file exported from AutoCAD", icon: Theme.Icons.Open);
            browse.Margin = new Thickness(S, 0, 0, 0);
            DockPanel.SetDock(browse, Dock.Right);
            fileRow.Children.Add(browse);
            fileRow.Children.Add(_file);
            top.Children.Add(fileRow);
            _status.TextWrapping = TextWrapping.Wrap;
            _status.HorizontalAlignment = HorizontalAlignment.Left;
            _status.Margin = new Thickness(0, 0, 0, S);
            top.Children.Add(_status);

            var how = new Expander
            {
                Header = Theme.Text("How to export the block data from AutoCAD", Theme.LabelSize, bold: true),
                Margin = new Thickness(0, 0, 0, 1.5 * S),
            };
            var steps = Theme.Text(
                "1. Open the same DWG in AutoCAD and type DATAEXTRACTION. Create a new data extraction and select this drawing.\n" +
                "2. Objects: tick Display blocks only, then the blocks you need.\n" +
                "3. Properties: tick Name, Position X, Position Y and the attributes (CIRCUIT, PANEL, LOAD...).\n" +
                "4. Refine data: untick \"Combine identical rows\" (each block needs its own row with its position).\n" +
                "5. Output: \"Output data to external file\", save as .csv, then pick that file here.\n\n" +
                "Rows are matched to blocks by name and position, within the match distance below. If the file was exported in another " +
                "UCS or unit, it is lined up automatically.", Theme.LabelSize);
            steps.TextWrapping = TextWrapping.Wrap;
            steps.HorizontalAlignment = HorizontalAlignment.Left;
            steps.Margin = new Thickness(S, S, 0, 0);
            how.Content = steps;
            top.Children.Add(how);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            // Footer: options and buttons.
            var bottom = new StackPanel { Margin = new Thickness(0, 1.5 * S, 0, 0) };
            var opts = new WrapPanel();
            var tolLabel = Theme.Text("Match distance (mm)", Theme.LabelSize, muted: true);
            tolLabel.VerticalAlignment = VerticalAlignment.Center;
            tolLabel.Margin = new Thickness(0, 0, S, 0);
            opts.Children.Add(tolLabel);
            _tolerance.ToolTip = "A row is used for a block when its position is within this distance of the block's insertion point.";
            _tolerance.Margin = new Thickness(0, 0, 3 * S, 0);
            opts.Children.Add(_tolerance);
            _enabled.VerticalAlignment = VerticalAlignment.Center;
            _enabled.ToolTip = "Untick to keep these choices but not copy anything for now.";
            opts.Children.Add(_enabled);
            bottom.Children.Add(opts);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 2 * S, 0, 0) };
            var save = Theme.Button(this, "Save", (o, e) => Save(), "Use these choices for Preview and Place families (saved for this project)", primary: true, icon: Theme.Icons.Done);
            save.IsDefault = true;
            var cancel = Theme.Button(this, "Cancel", (o, e) => Close(), "Close without changing anything", icon: Theme.Icons.Close);
            cancel.Margin = new Thickness(0);
            buttons.Children.Add(save);
            buttons.Children.Add(cancel);
            bottom.Children.Add(buttons);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            _columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 140 });
            _columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            _columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star), MinWidth = 220 });
            root.Children.Add(Theme.Card(new ScrollViewer { Content = _columns, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }));
            Content = root;

            var bd = session.BlockData ?? new BlockDataSettings();
            _tolerance.Text = bd.ToleranceMm.ToString("0.#", CultureInfo.InvariantCulture);
            _enabled.IsChecked = bd.Enabled || string.IsNullOrWhiteSpace(bd.File);
            LoadFile(bd.File, bd.Columns);
        }

        void Browse()
        {
            var dlg = new OpenFileDialog
            {
                Title = "Block data exported from AutoCAD",
                Filter = "Block data (*.csv;*.txt;*.xlsx)|*.csv;*.txt;*.xlsx|All files (*.*)|*.*",
            };
            try
            {
                var dir = Path.GetDirectoryName(_file.Text);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) dlg.InitialDirectory = dir;
            }
            catch (Exception) { }
            if (dlg.ShowDialog(this) != true) return;
            _enabled.IsChecked = true;
            LoadFile(dlg.FileName, CurrentChoices());
        }

        Dictionary<string, string> CurrentChoices()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in _choices)
            {
                var v = (kv.Value.Text ?? "").Trim();
                if (v.Length > 0 && v != DontCopy) d[kv.Key] = v;
            }
            if (_choices.Count == 0 && _s.BlockData != null)
                foreach (var kv in _s.BlockData.Columns) d[kv.Key] = kv.Value;
            return d;
        }

        void LoadFile(string path, Dictionary<string, string> choices)
        {
            _file.Text = path ?? "";
            _table = null;
            _choices.Clear();
            _columns.Children.Clear();
            _columns.RowDefinitions.Clear();
            if (string.IsNullOrWhiteSpace(path))
            {
                Status("No file yet: click Browse... and pick the CSV exported from AutoCAD.", false);
                return;
            }
            try
            {
                if (!File.Exists(path)) throw new FileNotFoundException("The file was not found: " + path);
                _table = BlockDataTable.Load(path);
            }
            catch (Exception ex)
            {
                Status(ex is IOException && !(ex is FileNotFoundException) && !(ex is InvalidDataException)
                    ? "The file could not be opened (is it open in Excel?). " + ex.Message : ex.Message, true);
                return;
            }
            var names = _table.Rows.Select(r => r.Name).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            Status($"{_table.Rows.Count} rows, {names} block names. Block name: {_table.NameColumn ?? "(none, matched by position only)"} · " +
                   $"X: {_table.XColumn} · Y: {_table.YColumn}" + (_table.BadRows > 0 ? $" · {_table.BadRows} rows without a position were left out" : ""), false);

            AddRow(0, Theme.Text("Column in the file", Theme.SmallSize, muted: true), Theme.Text("Example", Theme.SmallSize, muted: true),
                   Theme.Text("Revit parameter (pick or type a name)", Theme.SmallSize, muted: true));
            int row = 1;
            // Attribute columns first, AutoCAD's own properties (Layer, Count...) after them.
            foreach (var col in _table.DataColumns.OrderBy(c => BlockDataTable.IsStandardColumn(c) ? 1 : 0))
            {
                var combo = new ComboBox { IsEditable = true, IsTextSearchEnabled = true, MinWidth = 220 };
                combo.Items.Add(DontCopy);
                foreach (var p in _parameters) combo.Items.Add(p);
                string chosen = choices != null && choices.TryGetValue(col, out var c) ? c : null;
                if (chosen == null && !BlockDataTable.IsStandardColumn(col))
                    chosen = _parameters.FirstOrDefault(p => string.Equals(p, col, StringComparison.OrdinalIgnoreCase));
                combo.Text = chosen ?? DontCopy;
                combo.ToolTip = "The instance parameter this column is written to. Pick one from the list (project parameters and the " +
                                "parameters of the families in this model) or type its exact name.";
                _choices[col] = combo;
                var name = Theme.Text(col, Theme.LabelSize, bold: !BlockDataTable.IsStandardColumn(col));
                var sample = Theme.Text(_table.Sample(col), Theme.LabelSize, muted: true);
                sample.TextTrimming = TextTrimming.CharacterEllipsis;
                AddRow(row++, name, sample, combo);
            }
            if (row == 1)
                Status("The file has only the block name and position: there is no column to copy.", true);
        }

        void AddRow(int row, FrameworkElement a, FrameworkElement b, FrameworkElement c)
        {
            _columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int col = 0;
            foreach (var e in new[] { a, b, c })
            {
                e.Margin = new Thickness(0, S / 2, 2 * S, S / 2);
                e.VerticalAlignment = VerticalAlignment.Center;
                e.HorizontalAlignment = e is ComboBox ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
                Grid.SetRow(e, row);
                Grid.SetColumn(e, col++);
                _columns.Children.Add(e);
            }
        }

        void Status(string text, bool problem)
        {
            _status.Text = text;
            _status.SetResourceReference(TextBlock.ForegroundProperty, problem ? "Sh.Danger" : "Sh.Muted");
        }

        void Save()
        {
            var tol = BlockDataTable.Number(_tolerance.Text);
            if (!tol.HasValue || tol.Value <= 0)
            {
                MessageBox.Show(this, "Match distance must be a number of mm greater than 0.", "DMC Remapper", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var bd = new BlockDataSettings
            {
                Enabled = _enabled.IsChecked == true,
                File = _file.Text ?? "",
                ToleranceMm = tol.Value,
                Columns = CurrentChoices(),
            };
            if (bd.Enabled && _table != null && bd.Columns.Count == 0)
            {
                MessageBox.Show(this, "Choose a Revit parameter for at least one column, or untick \"Copy block data when placing families\".",
                    "DMC Remapper", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            _s.BlockData = bd;
            if (!string.IsNullOrEmpty(_s.BlockDataPath)) bd.TrySave(_s.BlockDataPath);
            Saved = true;
            Close();
        }

        /// <summary>The footer button's text: "Block data" or "Block data: on".</summary>
        public static string ButtonText(BlockDataSettings bd) => bd != null && bd.IsActive ? "Block data: on" : "Block data...";

        public static string ButtonTip(BlockDataSettings bd)
        {
            if (bd == null || !bd.IsActive)
                return "Copy block attributes exported from AutoCAD (circuit, panel, load...) to Revit parameters you choose";
            var cols = string.Join(", ", bd.Columns.Select(kv => kv.Key + " > " + kv.Value));
            return $"Block data from {Path.GetFileName(bd.File)}: {cols}. Click to change.";
        }
    }
}
