using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace DMCRemapper.Core
{
    /// <summary>
    /// Where updates come from: %AppData%\DMCRemapper\update.ini (written by the installer from the
    /// package's update.ini only when the user has none, so a company setting is never overwritten
    /// by an update).
    ///   Source = github                      the latest GitHub release of <see cref="Repo"/>
    ///   Source = \\server\share\DMCRemapper  the newest DMCRemapper-x.y.z.zip in that folder
    /// </summary>
    public class UpdateConfig
    {
        public const string DefaultRepo = "ahmedel0865-lab/CAD2Revit-Family-Mapper";
        public bool AutoUpdate = true;
        public string Source = "github";
        public string Repo = DefaultRepo;
        public double CheckEveryHours = 12;

        public bool IsGitHub => string.IsNullOrWhiteSpace(Source) || Source.Trim().Equals("github", StringComparison.OrdinalIgnoreCase);

        public static string DefaultPath => Path.Combine(AppStorage.Root, "update.ini");

        public static UpdateConfig Load(string path = null)
        {
            path = path ?? DefaultPath;
            var c = new UpdateConfig();
            if (!File.Exists(path))
            {
                TrySave(c, path);
                return c;
            }
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                var key = line.Substring(0, eq).Trim().ToLowerInvariant();
                var val = line.Substring(eq + 1).Trim();
                switch (key)
                {
                    case "autoupdate":
                        if (bool.TryParse(val, out var b)) c.AutoUpdate = b;
                        else if (val == "0") c.AutoUpdate = false;
                        else if (val == "1") c.AutoUpdate = true;
                        break;
                    case "source": c.Source = val.Trim('"'); break;
                    case "repo": if (val.Length > 0) c.Repo = val; break;
                    case "checkeveryhours":
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h >= 0) c.CheckEveryHours = h;
                        break;
                }
            }
            return c;
        }

        public string ToIni()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# DMC Remapper automatic updates - edit in Notepad; applies the next time Revit starts.");
            sb.AppendLine("# true: Revit checks for a new version in the background, downloads it, and installs it");
            sb.AppendLine("# when the last Revit window is closed. false: never check.");
            sb.AppendLine("AutoUpdate = " + (AutoUpdate ? "true" : "false"));
            sb.AppendLine("# github = the latest release on GitHub (needs internet).");
            sb.AppendLine("# Or a folder (e.g. \\\\server\\share\\DMCRemapper): the newest DMCRemapper-x.y.z.zip in it is used.");
            sb.AppendLine("Source = " + Source);
            sb.AppendLine("# GitHub repository (owner/name), used when Source = github.");
            sb.AppendLine("Repo = " + Repo);
            sb.AppendLine("# Hours between two checks (0 = every time Revit starts).");
            sb.AppendLine("CheckEveryHours = " + CheckEveryHours.ToString("0.###", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static bool TrySave(UpdateConfig c, string path = null)
        {
            try
            {
                path = path ?? DefaultPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, c.ToIni(), new UTF8Encoding(false));
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>A newer version that can be downloaded.</summary>
    public class UpdateOffer
    {
        public Version Version;
        /// <summary>https URL (GitHub) or a file path (folder source).</summary>
        public string Location;
        /// <summary>Expected SHA-256 of the zip (hex, lower case), or null when the source gives none.</summary>
        public string Sha256;
        public string Notes = "";
    }

    /// <summary>
    /// Remembered between Revit sessions: %AppData%\DMCRemapper\updates\state.ini.
    /// </summary>
    public class UpdateState
    {
        public DateTime LastCheckUtc = DateTime.MinValue;
        /// <summary>Version downloaded and unpacked, waiting for Revit to close ("" = none).</summary>
        public string StagedVersion = "";
        /// <summary>Unpacked package folder (holds install.ps1).</summary>
        public string StagedFolder = "";
        public string StagedNotes = "";
        /// <summary>Last result shown in the About window.</summary>
        public string LastResult = "";
        /// <summary>Version whose "updated" message was already shown.</summary>
        public string NoticeShownFor = "";

        public static string DefaultPath => Path.Combine(Updater.UpdatesRoot, "state.ini");

        public static UpdateState Load(string path = null)
        {
            path = path ?? DefaultPath;
            var s = new UpdateState();
            try
            {
                if (!File.Exists(path)) return s;
                foreach (var raw in File.ReadAllLines(path))
                {
                    int eq = raw.IndexOf('=');
                    if (eq < 0) continue;
                    var key = raw.Substring(0, eq).Trim().ToLowerInvariant();
                    var val = raw.Substring(eq + 1).Trim();
                    switch (key)
                    {
                        case "lastcheckutc":
                            if (DateTime.TryParse(val, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t))
                                s.LastCheckUtc = t;
                            break;
                        case "stagedversion": s.StagedVersion = val; break;
                        case "stagedfolder": s.StagedFolder = val; break;
                        case "stagednotes": s.StagedNotes = Unescape(val); break;
                        case "lastresult": s.LastResult = val; break;
                        case "noticeshownfor": s.NoticeShownFor = val; break;
                    }
                }
            }
            catch (Exception)
            {
                // a broken state file only means "check again"
            }
            return s;
        }

        public void Save(string path = null)
        {
            path = path ?? DefaultPath;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var sb = new StringBuilder();
                sb.AppendLine("LastCheckUtc = " + LastCheckUtc.ToString("o", CultureInfo.InvariantCulture));
                sb.AppendLine("StagedVersion = " + StagedVersion);
                sb.AppendLine("StagedFolder = " + StagedFolder);
                sb.AppendLine("StagedNotes = " + Escape(StagedNotes));
                sb.AppendLine("LastResult = " + (LastResult ?? "").Replace("\r", " ").Replace("\n", " "));
                sb.AppendLine("NoticeShownFor = " + NoticeShownFor);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // not fatal
            }
        }

        static string Escape(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");
        static string Unescape(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    i++;
                    sb.Append(s[i] == 'n' ? '\n' : s[i]);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// Automatic updates. Revit keeps the add-in DLL locked, so an update happens in two steps:
    /// 1. <see cref="CheckAndStage"/> (background, at Revit start): finds a newer version, downloads
    ///    and checks the zip and unpacks it into %AppData%\DMCRemapper\updates\&lt;version&gt;.
    /// 2. When Revit closes, the add-in starts the unpacked install.ps1 with -WaitForRevit: it waits
    ///    until no Revit is running and installs the new version exactly like Install.bat.
    /// </summary>
    public static class Updater
    {
        public const string ZipPrefix = "DMCRemapper-";
        static readonly Regex ZipName = new Regex(@"^DMCRemapper-v?(\d+\.\d+(?:\.\d+)?)\.zip$", RegexOptions.IgnoreCase);

        public static string UpdatesRoot => Path.Combine(AppStorage.Root, "updates");
        public static string LogPath => Path.Combine(UpdatesRoot, "update.log");

        /// <summary>"v0.44.0", "0.44" or "0.44.0.0" -> 0.44.0; null if not a version.</summary>
        public static Version ParseVersion(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var t = text.Trim().TrimStart('v', 'V');
            if (!Version.TryParse(t, out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        public static Version Normalize(Version v) => v == null ? null : new Version(v.Major, v.Minor, Math.Max(0, v.Build));

        public static bool IsNewer(Version candidate, Version current) =>
            candidate != null && current != null && Normalize(candidate) > Normalize(current);

        public static bool IsDue(UpdateState state, UpdateConfig config, DateTime nowUtc) =>
            config.CheckEveryHours <= 0 || nowUtc - state.LastCheckUtc >= TimeSpan.FromHours(config.CheckEveryHours) || nowUtc < state.LastCheckUtc;

        // ---------- sources ----------

#pragma warning disable CS0649   // filled by the JSON serializer
        [DataContract]
        class GhRelease
        {
            [DataMember(Name = "tag_name")] public string TagName;
            [DataMember(Name = "body")] public string Body;
            [DataMember(Name = "draft")] public bool Draft;
            [DataMember(Name = "prerelease")] public bool Prerelease;
            [DataMember(Name = "assets")] public List<GhAsset> Assets;
        }

        [DataContract]
        class GhAsset
        {
            [DataMember(Name = "name")] public string Name;
            [DataMember(Name = "browser_download_url")] public string Url;
            [DataMember(Name = "digest")] public string Digest;
        }
#pragma warning restore CS0649

        /// <summary>Reads the JSON of GitHub's "latest release" API: the DMCRemapper-x.y.z.zip asset.
        /// Null when the release has no such asset or is a draft/pre-release.</summary>
        public static UpdateOffer ParseGitHubRelease(string json)
        {
            GhRelease rel;
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                rel = (GhRelease)new DataContractJsonSerializer(typeof(GhRelease)).ReadObject(ms);
            if (rel == null || rel.Draft || rel.Prerelease || rel.Assets == null) return null;
            UpdateOffer best = null;
            foreach (var a in rel.Assets)
            {
                if (a?.Name == null || a.Url == null) continue;
                var m = ZipName.Match(a.Name);
                if (!m.Success) continue;
                var v = ParseVersion(m.Groups[1].Value);
                if (v == null || (best != null && v <= best.Version)) continue;
                if (!a.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
                string sha = null;
                if (a.Digest != null && a.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    sha = a.Digest.Substring(7).Trim().ToLowerInvariant();
                best = new UpdateOffer { Version = v, Location = a.Url, Sha256 = sha, Notes = (rel.Body ?? "").Trim() };
            }
            return best;
        }

        /// <summary>The newest DMCRemapper-x.y.z.zip among <paramref name="files"/> (full paths);
        /// a "DMCRemapper-x.y.z.txt" next to it becomes the notes.</summary>
        public static UpdateOffer PickFromFolder(IEnumerable<string> files)
        {
            UpdateOffer best = null;
            foreach (var f in files)
            {
                var m = ZipName.Match(Path.GetFileName(f) ?? "");
                if (!m.Success) continue;
                var v = ParseVersion(m.Groups[1].Value);
                if (v == null || (best != null && v <= best.Version)) continue;
                best = new UpdateOffer { Version = v, Location = f };
            }
            if (best != null)
            {
                var notes = Path.ChangeExtension(best.Location, ".txt");
                try { if (File.Exists(notes)) best.Notes = File.ReadAllText(notes).Trim(); } catch (Exception) { }
            }
            return best;
        }

        static HttpClient NewClient()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch (Exception) { }
            var handler = new HttpClientHandler { UseProxy = true };
            try { handler.DefaultProxyCredentials = CredentialCache.DefaultCredentials; } catch (Exception) { }
            var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(5) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("DMCRemapper-Updater");
            return http;
        }

        /// <summary>The newest version the source offers (may be the current one), or null.</summary>
        public static UpdateOffer FindLatest(UpdateConfig config, CancellationToken ct = default)
        {
            if (!config.IsGitHub)
            {
                var folder = Environment.ExpandEnvironmentVariables(config.Source.Trim().Trim('"'));
                if (!Directory.Exists(folder)) throw new IOException("Update folder not found: " + folder);
                return PickFromFolder(Directory.GetFiles(folder, ZipPrefix + "*.zip"));
            }
            using (var http = NewClient())
            {
                var url = "https://api.github.com/repos/" + config.Repo.Trim('/') + "/releases/latest";
                using (var req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.Accept.ParseAdd("application/vnd.github+json");
                    var resp = http.SendAsync(req, ct).GetAwaiter().GetResult();
                    if (resp.StatusCode == HttpStatusCode.NotFound) return null;   // no release yet
                    resp.EnsureSuccessStatusCode();
                    var json = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                    return ParseGitHubRelease(json);
                }
            }
        }

        // ---------- download + unpack ----------

        public static string Sha256Of(string file)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(file))
                return string.Concat(sha.ComputeHash(fs).Select(b => b.ToString("x2")));
        }

        /// <summary>Copies or downloads the offer's zip to <paramref name="zipPath"/>.</summary>
        public static void Fetch(UpdateOffer offer, string zipPath, CancellationToken ct = default)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(zipPath));
            var tmp = zipPath + ".part";
            if (File.Exists(tmp)) File.Delete(tmp);
            if (offer.Location.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                using (var http = NewClient())
                using (var resp = http.GetAsync(offer.Location, HttpCompletionOption.ResponseHeadersRead, ct).GetAwaiter().GetResult())
                {
                    resp.EnsureSuccessStatusCode();
                    using (var src = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                    using (var dst = File.Create(tmp))
                        src.CopyTo(dst);
                }
            }
            else
            {
                File.Copy(offer.Location, tmp, true);
            }
            if (offer.Sha256 != null)
            {
                var got = Sha256Of(tmp);
                if (!got.Equals(offer.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(tmp);
                    throw new InvalidDataException("The downloaded file is damaged (checksum mismatch). It will be downloaded again next time.");
                }
            }
            if (File.Exists(zipPath)) File.Delete(zipPath);
            File.Move(tmp, zipPath);
        }

        /// <summary>Unpacks the package zip into <paramref name="folder"/> and returns the folder that
        /// holds install.ps1. Throws when the zip is not a DMC Remapper package of that version.</summary>
        public static string Unpack(string zipPath, string folder, Version expected)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var e in zip.Entries)
                {
                    var rel = e.FullName.Replace('\\', '/');
                    var dest = Path.GetFullPath(Path.Combine(folder, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Unsafe path in the update package: " + e.FullName);
                    if (rel.EndsWith("/")) { Directory.CreateDirectory(dest); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                }
            }
            var pkg = FindPackageRoot(folder);
            if (pkg == null) throw new InvalidDataException("The update package has no install.ps1 or add-in files.");
            var name = Path.GetFileName(pkg.TrimEnd(Path.DirectorySeparatorChar));
            var m = Regex.Match(name, @"^DMCRemapper-(\d+\.\d+(?:\.\d+)?)$", RegexOptions.IgnoreCase);
            if (m.Success && expected != null && ParseVersion(m.Groups[1].Value) != Normalize(expected))
                throw new InvalidDataException($"The update package is version {m.Groups[1].Value}, expected {expected.ToString(3)}.");
            return pkg;
        }

        /// <summary>The folder (the given one or one level down) with install.ps1 and at least one
        /// &lt;year&gt;\DMCRemapper\DMCRemapper.dll.</summary>
        public static string FindPackageRoot(string folder)
        {
            var candidates = new List<string> { folder };
            candidates.AddRange(Directory.GetDirectories(folder));
            foreach (var c in candidates)
            {
                if (!File.Exists(Path.Combine(c, "install.ps1"))) continue;
                bool dll = Directory.GetDirectories(c).Any(d =>
                    Regex.IsMatch(Path.GetFileName(d), @"^20\d\d$") &&
                    File.Exists(Path.Combine(d, "DMCRemapper", "DMCRemapper.dll")));
                if (dll) return c;
            }
            return null;
        }

        /// <summary>
        /// One check: when the source offers a version newer than <paramref name="current"/> (and
        /// newer than any already staged), downloads, checks and unpacks it, and records it in the
        /// state. Returns a short plain-English result. Never throws.
        /// </summary>
        public static string CheckAndStage(Version current, UpdateConfig config = null, UpdateState state = null,
            string updatesRoot = null, CancellationToken ct = default)
        {
            config = config ?? UpdateConfig.Load();
            updatesRoot = updatesRoot ?? UpdatesRoot;
            var statePath = Path.Combine(updatesRoot, "state.ini");
            state = state ?? UpdateState.Load(statePath);
            string result;
            try
            {
                var offer = FindLatest(config, ct);
                state.LastCheckUtc = DateTime.UtcNow;
                if (offer == null || !IsNewer(offer.Version, current))
                {
                    result = $"Up to date ({Normalize(current).ToString(3)}).";
                }
                else if (StagedIsReady(state, offer.Version))
                {
                    result = $"Version {offer.Version.ToString(3)} is ready. It installs when you close Revit.";
                }
                else
                {
                    var ver = offer.Version.ToString(3);
                    var zip = Path.Combine(updatesRoot, ZipPrefix + ver + ".zip");
                    Fetch(offer, zip, ct);
                    var pkg = Unpack(zip, Path.Combine(updatesRoot, ver), offer.Version);
                    try { File.Delete(zip); } catch (Exception) { }
                    state.StagedVersion = ver;
                    state.StagedFolder = pkg;
                    state.StagedNotes = offer.Notes ?? "";
                    result = $"Version {ver} downloaded. It installs when you close Revit.";
                }
            }
            catch (Exception ex)
            {
                result = "Could not check for updates: " + ex.Message;
            }
            state.LastResult = result;
            state.Save(statePath);
            Log(result, updatesRoot);
            return result;
        }

        public static bool StagedIsReady(UpdateState state, Version atLeast = null)
        {
            var v = ParseVersion(state.StagedVersion);
            if (v == null || string.IsNullOrEmpty(state.StagedFolder)) return false;
            if (atLeast != null && v < Normalize(atLeast)) return false;
            return File.Exists(Path.Combine(state.StagedFolder, "install.ps1"));
        }

        /// <summary>
        /// At Revit start: when the running version is the staged one (the update was installed),
        /// clears the staged files and returns the version + notes to show once; otherwise null.
        /// Also removes a staged version that is not newer than the running one.
        /// </summary>
        public static UpdateOffer TakeInstalledNotice(Version current, string updatesRoot = null)
        {
            updatesRoot = updatesRoot ?? UpdatesRoot;
            var statePath = Path.Combine(updatesRoot, "state.ini");
            var state = UpdateState.Load(statePath);
            var cur = Normalize(current).ToString(3);
            UpdateOffer notice = null;
            var staged = ParseVersion(state.StagedVersion);
            if (staged != null && !IsNewer(staged, current))
            {
                if (staged == Normalize(current) && state.NoticeShownFor != cur)
                {
                    notice = new UpdateOffer { Version = staged, Notes = state.StagedNotes };
                    state.NoticeShownFor = cur;
                }
                try
                {
                    var dir = Path.Combine(updatesRoot, state.StagedVersion);
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                }
                catch (Exception) { }
                state.StagedVersion = state.StagedFolder = state.StagedNotes = "";
                state.LastResult = $"Updated to {cur}.";
                state.Save(statePath);
            }
            return notice;
        }

        /// <summary>The PowerShell arguments that install the staged package once Revit has closed.</summary>
        public static string InstallArguments(UpdateState state, string updatesRoot = null)
        {
            updatesRoot = updatesRoot ?? UpdatesRoot;
            var script = Path.Combine(state.StagedFolder, "install.ps1");
            return "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\" -WaitForRevit" +
                   " -Log \"" + Path.Combine(updatesRoot, "update.log") + "\"";
        }

        public static void Log(string line, string updatesRoot = null)
        {
            try
            {
                updatesRoot = updatesRoot ?? UpdatesRoot;
                Directory.CreateDirectory(updatesRoot);
                var path = Path.Combine(updatesRoot, "update.log");
                if (File.Exists(path) && new FileInfo(path).Length > 200_000) File.Delete(path);
                File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + line + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}
