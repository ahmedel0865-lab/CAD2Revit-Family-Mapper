using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Autodesk.Revit.UI;
using DMCRemapper.Core;

namespace DMCRemapper.Revit
{
    /// <summary>
    /// Automatic updates inside Revit (logic in Core.Updater):
    /// start-up = background check + download; shutdown = start the hidden installer, which waits
    /// for every Revit window to close; next start-up = one "updated to x.y.z" message.
    /// Nothing here may ever break Revit start-up or shutdown, so every step swallows its errors.
    /// </summary>
    public static class UpdateService
    {
        static Task<string> _check;
        static readonly CancellationTokenSource Cancel = new CancellationTokenSource();

        public static Version Current => Updater.Normalize(Assembly.GetExecutingAssembly().GetName().Version);

        public static void OnStartup(UIControlledApplication app)
        {
            try
            {
                var notice = Updater.TakeInstalledNotice(Current);
                if (notice != null)
                    app.ControlledApplication.ApplicationInitialized += (s, e) => ShowUpdated(notice);

                var config = UpdateConfig.Load();
                var state = UpdateState.Load();
                if (config.AutoUpdate && Updater.IsDue(state, config, DateTime.UtcNow))
                    StartCheck(config);
            }
            catch (Exception ex)
            {
                Updater.Log("Start-up update step failed: " + ex.Message);
            }
        }

        /// <summary>Starts a background check (unless one is running); the About window awaits it.</summary>
        public static Task<string> StartCheck(UpdateConfig config = null)
        {
            if (_check != null && !_check.IsCompleted) return _check;
            var cfg = config ?? UpdateConfig.Load();
            _check = Task.Run(() => Updater.CheckAndStage(Current, cfg, ct: Cancel.Token));
            return _check;
        }

        public static void OnShutdown()
        {
            try
            {
                Cancel.Cancel();   // a download still running is simply retried next time
                var config = UpdateConfig.Load();
                if (!config.AutoUpdate) return;
                var state = UpdateState.Load();
                if (!Updater.StagedIsReady(state) || !Updater.IsNewer(Updater.ParseVersion(state.StagedVersion), Current)) return;
                var psi = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
                    Arguments = Updater.InstallArguments(state),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = state.StagedFolder,
                };
                if (!File.Exists(psi.FileName)) psi.FileName = "powershell.exe";
                Process.Start(psi);
                Updater.Log($"Revit is closing: installer for {state.StagedVersion} started (waits for every Revit window to close).");
            }
            catch (Exception ex)
            {
                Updater.Log("Could not start the installer: " + ex.Message);
            }
        }

        static void ShowUpdated(UpdateOffer notice)
        {
            try
            {
                var td = new TaskDialog("DMC Remapper")
                {
                    MainInstruction = $"DMC Remapper was updated to {notice.Version.ToString(3)}",
                    MainContent = string.IsNullOrWhiteSpace(notice.Notes)
                        ? "The new version is ready to use."
                        : "What's new:\n" + Trim(PlainText(notice.Notes), 1200),
                    CommonButtons = TaskDialogCommonButtons.Close,
                };
                td.Show();
            }
            catch (Exception) { }
        }

        /// <summary>Release notes are Markdown (the CHANGELOG section): drop the marks for the dialog.</summary>
        static string PlainText(string md) =>
            System.Text.RegularExpressions.Regex.Replace(md, @"^#+\s*", "", System.Text.RegularExpressions.RegexOptions.Multiline)
                .Replace("**", "").Replace("`", "").Replace("\r", "").Trim();

        static string Trim(string s, int max) => s.Length <= max ? s : s.Substring(0, max).TrimEnd() + "...";
    }
}
