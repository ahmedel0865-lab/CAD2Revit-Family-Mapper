using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DMCRemapper.UI
{
    /// <summary>Small "About" page: logo, name, version, tagline, developer, supported Revit
    /// versions and licence, with a link to the user guide.</summary>
    public class AboutWindow : Window
    {
        const double S = Theme.Space;

        public static string Version =>
            Assembly.GetExecutingAssembly().GetName().Version is Version v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

        public AboutWindow(Window owner = null)
        {
            Dialogs.Prepare(this, "About DMC Remapper", 440, 380, owner);
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;

            var stack = new StackPanel { Margin = new Thickness(3 * S, 3 * S, 3 * S, 2 * S) };
            var logo = new Image { Source = App.LoadIcon("Logo64.png"), Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Left };
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            stack.Children.Add(logo);

            var name = Theme.Text("DMC Remapper", 22, bold: true);
            name.Margin = new Thickness(0, 2 * S, 0, 0);
            name.HorizontalAlignment = HorizontalAlignment.Left;
            stack.Children.Add(name);
            var tagline = Theme.Text(App.Tagline, 13, muted: true);
            tagline.HorizontalAlignment = HorizontalAlignment.Left;
            tagline.Margin = new Thickness(0, S / 2, 0, 2 * S);
            stack.Children.Add(tagline);

            var facts = new Grid();
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int row = 0;
            void Fact(string label, string value)
            {
                facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var l = Theme.Text(label, Theme.LabelSize, muted: true);
                l.Margin = new Thickness(0, 0, 0, S);
                l.HorizontalAlignment = HorizontalAlignment.Left;
                var v = Theme.Text(value, Theme.LabelSize, bold: true);
                v.Margin = new Thickness(0, 0, 0, S);
                v.HorizontalAlignment = HorizontalAlignment.Left;
                v.TextWrapping = TextWrapping.Wrap;
                Grid.SetRow(l, row); Grid.SetRow(v, row); Grid.SetColumn(v, 1);
                facts.Children.Add(l); facts.Children.Add(v);
                row++;
            }
            Fact("Version", Version);
            Fact("Developer", App.Developer);
            Fact("Revit", "2022, 2023, 2024, 2025, 2026");
            Fact("Licence", "MIT");
            stack.Children.Add(Theme.Card(facts, new Thickness(2 * S, 1.5 * S, 2 * S, S / 2)));

            var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 2 * S, 0, 0) };
            var guide = Theme.Button(this, "Open user guide", (o, e) => Dialogs.Start(this, App.RepoUrl + "#readme"),
                "Step-by-step guide and screenshots on GitHub", icon: Theme.Icons.Guide);
            DockPanel.SetDock(guide, Dock.Left);
            footer.Children.Add(guide);
            var close = Theme.Button(this, "Close", (o, e) => Close(), primary: true);
            close.Margin = new Thickness(0);
            close.IsDefault = true;
            DockPanel.SetDock(close, Dock.Right);
            footer.Children.Add(close);
            stack.Children.Add(footer);
            Content = stack;
            Loaded += (o, e) => close.Focus();
        }
    }
}
