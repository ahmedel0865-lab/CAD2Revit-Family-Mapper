using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using DMCRemapper.Core;
using Settings = DMCRemapper.Core.Settings;

namespace DMCRemapper.Commands
{
    static class Shell
    {
        public const string GuideUrl = App.RepoUrl + "#readme";

        public static void Open(string target, string args = null)
        {
            try
            {
                Process.Start(new ProcessStartInfo(target, args ?? "") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                TaskDialog.Show("DMC Remapper", "Windows could not open this:\n" + target + "\n\n(" + ex.Message + ")");
            }
        }

        public static string LogsFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DMCRemapper", "Logs");
    }

    /// <summary>Opens settings.ini in Notepad (created with defaults if missing).</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class SettingsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            Settings.Load();   // makes sure the file exists
            Shell.Open("notepad.exe", "\"" + Settings.DefaultPath + "\"");
            return Result.Succeeded;
        }
    }

    /// <summary>Version, user guide, and quick links to the logs / settings / saved mappings.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class HelpCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            var version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            var td = new TaskDialog("DMC Remapper - Help")
            {
                MainInstruction = "DMC Remapper " + version + "\n" + App.Tagline,
                MainContent =
                    "Place Families, in three steps:\n" +
                    "  1. Choose the DWG and the level.\n" +
                    "  2. Map each CAD block to a family type (or click Auto-match families).\n" +
                    "  3. Preview, then Place families (one Ctrl+Z undoes a whole run).\n\n" +
                    "Tip: select several rows in the mapping window to set Host Type, Level or Elevation for all of them.",
                FooterText = "Settings: " + Settings.DefaultPath,
                CommonButtons = TaskDialogCommonButtons.Close,
            };
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink1, "Open the user guide", "README and step-by-step guide on GitHub");
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink2, "Open the logs folder", Shell.LogsFolder);
            td.AddCommandLink(TaskDialogCommandLinkId.CommandLink3, "Open the saved project mappings", ProjectStore.Folder);
            switch (td.Show())
            {
                case TaskDialogResult.CommandLink1:
                    Shell.Open(Shell.GuideUrl);
                    break;
                case TaskDialogResult.CommandLink2:
                    Directory.CreateDirectory(Shell.LogsFolder);
                    Shell.Open(Shell.LogsFolder);
                    break;
                case TaskDialogResult.CommandLink3:
                    Directory.CreateDirectory(ProjectStore.Folder);
                    Shell.Open(ProjectStore.Folder);
                    break;
            }
            return Result.Succeeded;
        }
    }

    /// <summary>The About page: name, version, developer.</summary>
    [Transaction(TransactionMode.ReadOnly)]
    public class AboutCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UI.RevitOwner.MainHandle = data.Application.MainWindowHandle;
#if REVIT2024_OR_GREATER
            try { UI.Theme.Dark = UIThemeManager.CurrentTheme == UITheme.Dark; } catch (Exception) { UI.Theme.Dark = false; }
#endif
            new UI.AboutWindow().ShowDialog();
            return Result.Succeeded;
        }
    }
}
