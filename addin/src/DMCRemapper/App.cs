using System;
using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace DMCRemapper
{
    /// <summary>Revit start-up: creates the "DMC Remapper" ribbon tab with its buttons.</summary>
    public class App : IExternalApplication
    {
        public const string TabName = "DMC Remapper";
        public const string Tagline = "CAD blocks \u2192 hosted Revit families";
        public const string Developer = "Ahmed Elgemeay";
        public const string RepoUrl = "https://github.com/ahmedel0865-lab/CAD2Revit-Family-Mapper";

        public Result OnStartup(UIControlledApplication app)
        {
            // Never fail start-up: a failed OnStartup removes the whole tab until Revit restarts.
            try
            {
                try { app.CreateRibbonTab(TabName); } catch (Exception) { /* tab already exists */ }
                var dll = Assembly.GetExecutingAssembly().Location;
                var version = Assembly.GetExecutingAssembly().GetName().Version;

                var panel = GetOrCreatePanel(app, "Host Placement");
                AddButton(panel, "DMCRemapper.PlaceFamilies", "Place\nFamilies", dll, typeof(Commands.PlaceFamiliesCommand).FullName, "PlaceFamilies",
                    "Turn the blocks of a linked DWG into hosted Revit families.",
                    "1. Choose the DWG and level.\n2. Map each CAD block to a family type (or click Auto-match families).\n" +
                    "3. Preview, then Place families. Hosts (slab, ceiling, wall, beam, reference plane) are found automatically.\n\n" +
                    $"DMC Remapper {version.ToString(3)}");

                AddButton(panel, "DMCRemapper.FixHostLine", "Fix Host\nLine", dll, typeof(Commands.FixHostLineCommand).FullName, "FixHostLine",
                    "Move a placed element onto the DWG line it belongs to.",
                    "Click a placed element, then the DWG line it should sit on: it moves onto a vertical plane on that line, " +
                    "facing away from the line toward its CAD block. Option: all elements of the same block on that line. Press Esc to finish.");

                var tools = GetOrCreatePanel(app, "Tools");
                AddButton(tools, "DMCRemapper.Settings", "Settings", dll, typeof(Commands.SettingsCommand).FullName, "Settings",
                    "Open the settings file in Notepad.",
                    "Duplicate tolerance, host search distances, fallbacks... Changes apply the next time you run a command.");
                AddButton(tools, "DMCRemapper.Help", "Help", dll, typeof(Commands.HelpCommand).FullName, "Help",
                    "User guide and quick links.",
                    "Opens the step-by-step guide, the logs folder or the saved project mappings.");
                AddButton(tools, "DMCRemapper.About", "About", dll, typeof(Commands.AboutCommand).FullName, "About",
                    "About DMC Remapper: version and developer.", null);
            }
            catch (Exception ex)
            {
                TaskDialog.Show("DMC Remapper", "Could not build the DMC Remapper ribbon tab:\n" + ex.Message);
            }
            Revit.UpdateService.OnStartup(app);   // background update check; never throws
            return Result.Succeeded;
        }

        /// <summary>The panel on the DMC Remapper tab, reused if it already exists (a second copy
        /// of the add-in may have created it first).</summary>
        static RibbonPanel GetOrCreatePanel(UIControlledApplication app, string name)
        {
            try
            {
                foreach (var p in app.GetRibbonPanels(TabName))
                    if (p.Name == name) return p;
                return app.CreateRibbonPanel(TabName, name);
            }
            catch (Exception)
            {
                return app.CreateRibbonPanel(TabName, "DMC Remapper " + name);
            }
        }

        public Result OnShutdown(UIControlledApplication app)
        {
            Revit.UpdateService.OnShutdown();
            return Result.Succeeded;
        }

        static void AddButton(RibbonPanel panel, string name, string text, string dll, string className, string icon, string tip, string longTip)
        {
            var data = new PushButtonData(name, text, dll, className)
            {
                ToolTip = tip,
                LongDescription = longTip ?? "",
                LargeImage = LoadIcon(icon + "32.png"),
                Image = LoadIcon(icon + "16.png"),
            };
            try { panel.AddItem(data); } catch (Exception) { /* button already on this panel */ }
        }

        /// <summary>An embedded image (Resources\*.png), e.g. "Logo32.png"; null if missing.</summary>
        public static BitmapSource LoadIcon(string file)
        {
            try
            {
                var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DMCRemapper.Resources." + file);
                if (stream == null) return null;
                var img = new BitmapImage();
                img.BeginInit();
                img.StreamSource = stream;
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                return img;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
