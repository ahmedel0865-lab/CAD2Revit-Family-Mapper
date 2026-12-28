using System;
using System.IO;
using System.IO.Compression;
using DMCRemapper.Core;
using Xunit;

namespace DMCRemapper.Core.Tests
{
    public class UpdaterTests : IDisposable
    {
        readonly string _tmp = Path.Combine(Path.GetTempPath(), "dmc-upd-" + Guid.NewGuid().ToString("N"));

        public UpdaterTests() => Directory.CreateDirectory(_tmp);
        public void Dispose() { try { Directory.Delete(_tmp, true); } catch (Exception) { } }

        static readonly Version V43 = new Version(0, 43, 0);

        /// <summary>A zip laid out like package.sh makes it: DMCRemapper-x.y.z/install.ps1, 2024/DMCRemapper/DMCRemapper.dll.</summary>
        string MakePackage(string folder, string version, string innerVersion = null, string extraEntry = null)
        {
            Directory.CreateDirectory(folder);
            var zip = Path.Combine(folder, "DMCRemapper-" + version + ".zip");
            var top = "DMCRemapper-" + (innerVersion ?? version) + "/";
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                void Add(string name, string text)
                {
                    using (var w = new StreamWriter(z.CreateEntry(name).Open())) w.Write(text);
                }
                Add(top + "install.ps1", "# installer");
                Add(top + "2024/DMCRemapper.addin", "<RevitAddIns/>");
                Add(top + "2024/DMCRemapper/DMCRemapper.dll", "dll");
                if (extraEntry != null) Add(extraEntry, "x");
            }
            return zip;
        }

        UpdateConfig FolderConfig(string folder) => new UpdateConfig { Source = folder, CheckEveryHours = 0 };

        [Theory]
        [InlineData("v0.44.0", "0.44.0")]
        [InlineData("0.44", "0.44.0")]
        [InlineData("0.44.1.0", "0.44.1")]
        public void ParsesVersions(string text, string expected) =>
            Assert.Equal(Version.Parse(expected), Updater.ParseVersion(text));

        [Fact]
        public void BadVersionIsNull() => Assert.Null(Updater.ParseVersion("latest"));

        [Fact]
        public void NewerIgnoresRevisionNumber()
        {
            Assert.True(Updater.IsNewer(new Version(0, 44, 0), new Version(0, 43, 0, 0)));
            Assert.False(Updater.IsNewer(new Version(0, 43, 0), new Version(0, 43, 0, 0)));
            Assert.False(Updater.IsNewer(new Version(0, 42, 9), V43));
        }

        [Fact]
        public void ReadsGitHubLatestRelease()
        {
            var json = @"{""tag_name"":""v0.44.0"",""body"":""Automatic updates"",""draft"":false,""prerelease"":false,
              ""assets"":[{""name"":""notes.txt"",""browser_download_url"":""https://x/notes.txt""},
                          {""name"":""DMCRemapper-0.44.0.zip"",""browser_download_url"":""https://github.com/o/r/releases/download/v0.44.0/DMCRemapper-0.44.0.zip"",
                           ""digest"":""sha256:ABCDEF""}]}";
            var o = Updater.ParseGitHubRelease(json);
            Assert.Equal(new Version(0, 44, 0), o.Version);
            Assert.EndsWith("DMCRemapper-0.44.0.zip", o.Location);
            Assert.Equal("abcdef", o.Sha256);
            Assert.Equal("Automatic updates", o.Notes);
        }

        [Fact]
        public void GitHubReleaseWithoutZipOrPrereleaseGivesNothing()
        {
            Assert.Null(Updater.ParseGitHubRelease(@"{""tag_name"":""v1"",""assets"":[]}"));
            Assert.Null(Updater.ParseGitHubRelease(@"{""tag_name"":""v1"",""prerelease"":true,""assets"":[{""name"":""DMCRemapper-1.0.0.zip"",""browser_download_url"":""https://a/b""}]}"));
            Assert.Null(Updater.ParseGitHubRelease(@"{""tag_name"":""v1"",""assets"":[{""name"":""DMCRemapper-1.0.0.zip"",""browser_download_url"":""http://a/b""}]}"));
        }

        [Fact]
        public void FolderPicksNewestZip()
        {
            var o = Updater.PickFromFolder(new[] { "s/DMCRemapper-0.9.0.zip", "s/DMCRemapper-0.44.0.zip", "s/DMCRemapper-0.43.0.zip", "s/Other-9.0.0.zip" });
            Assert.Equal(new Version(0, 44, 0), o.Version);
            Assert.Null(Updater.PickFromFolder(new[] { "readme.txt" }));
        }

        [Fact]
        public void CheckIsDueAfterInterval()
        {
            var now = new DateTime(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);
            var cfg = new UpdateConfig { CheckEveryHours = 12 };
            Assert.True(Updater.IsDue(new UpdateState(), cfg, now));
            Assert.False(Updater.IsDue(new UpdateState { LastCheckUtc = now.AddHours(-2) }, cfg, now));
            Assert.True(Updater.IsDue(new UpdateState { LastCheckUtc = now.AddHours(-13) }, cfg, now));
            Assert.True(Updater.IsDue(new UpdateState { LastCheckUtc = now.AddHours(5) }, cfg, now));   // clock went back
        }

        [Fact]
        public void ConfigRoundTrips()
        {
            var path = Path.Combine(_tmp, "update.ini");
            UpdateConfig.TrySave(new UpdateConfig { AutoUpdate = false, Source = @"\\srv\tools\DMC", CheckEveryHours = 4 }, path);
            var c = UpdateConfig.Load(path);
            Assert.False(c.AutoUpdate);
            Assert.False(c.IsGitHub);
            Assert.Equal(@"\\srv\tools\DMC", c.Source);
            Assert.Equal(4, c.CheckEveryHours);
            Assert.Equal(UpdateConfig.DefaultRepo, c.Repo);
        }

        [Fact]
        public void ShippedUpdateIniMatchesDefaults()
        {
            var ini = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "package", "update.ini");
            var c = UpdateConfig.Load(Path.GetFullPath(ini));
            Assert.True(c.AutoUpdate);
            Assert.True(c.IsGitHub);
            Assert.Equal(UpdateConfig.DefaultRepo, c.Repo);
        }

        [Fact]
        public void FolderUpdateIsDownloadedUnpackedAndThenAnnouncedOnce()
        {
            var share = Path.Combine(_tmp, "share");
            var root = Path.Combine(_tmp, "updates");
            MakePackage(share, "0.43.0");
            MakePackage(share, "0.44.0");
            File.WriteAllText(Path.Combine(share, "DMCRemapper-0.44.0.txt"), "New: updates itself");

            var r = Updater.CheckAndStage(V43, FolderConfig(share), updatesRoot: root);
            Assert.Contains("0.44.0 downloaded", r);
            var st = UpdateState.Load(Path.Combine(root, "state.ini"));
            Assert.Equal("0.44.0", st.StagedVersion);
            Assert.True(Updater.StagedIsReady(st));
            Assert.True(File.Exists(Path.Combine(st.StagedFolder, "2024", "DMCRemapper", "DMCRemapper.dll")));
            Assert.Equal("New: updates itself", st.StagedNotes);
            Assert.Contains("-WaitForRevit", Updater.InstallArguments(st, root));

            // A second check does not download again.
            Assert.Contains("is ready", Updater.CheckAndStage(V43, FolderConfig(share), updatesRoot: root));

            // Revit restarted on the old version (install not done yet): nothing to announce, still staged.
            Assert.Null(Updater.TakeInstalledNotice(V43, root));
            Assert.True(Updater.StagedIsReady(UpdateState.Load(Path.Combine(root, "state.ini"))));

            // Revit restarted on 0.44.0: announced once, staged files removed.
            var n = Updater.TakeInstalledNotice(new Version(0, 44, 0, 0), root);
            Assert.Equal(new Version(0, 44, 0), n.Version);
            Assert.Equal("New: updates itself", n.Notes);
            Assert.False(Directory.Exists(Path.Combine(root, "0.44.0")));
            Assert.Null(Updater.TakeInstalledNotice(new Version(0, 44, 0, 0), root));
            Assert.Contains("Up to date", Updater.CheckAndStage(new Version(0, 44, 0), FolderConfig(share), updatesRoot: root));
        }

        [Fact]
        public void UpToDateWhenFolderHasNothingNewer()
        {
            var share = Path.Combine(_tmp, "share");
            MakePackage(share, "0.43.0");
            var r = Updater.CheckAndStage(V43, FolderConfig(share), updatesRoot: Path.Combine(_tmp, "u"));
            Assert.StartsWith("Up to date", r);
        }

        [Fact]
        public void MissingFolderIsReportedNotThrown()
        {
            var r = Updater.CheckAndStage(V43, FolderConfig(Path.Combine(_tmp, "nope")), updatesRoot: Path.Combine(_tmp, "u"));
            Assert.StartsWith("Could not check for updates", r);
        }

        [Fact]
        public void RejectsPackageWhoseInsideVersionDiffers()
        {
            var share = Path.Combine(_tmp, "share");
            MakePackage(share, "0.44.0", innerVersion: "0.42.0");
            var root = Path.Combine(_tmp, "u");
            var r = Updater.CheckAndStage(V43, FolderConfig(share), updatesRoot: root);
            Assert.StartsWith("Could not check for updates", r);
            Assert.False(Updater.StagedIsReady(UpdateState.Load(Path.Combine(root, "state.ini"))));
        }

        [Fact]
        public void RejectsPathsOutsideTheUpdateFolder()
        {
            var share = Path.Combine(_tmp, "share");
            MakePackage(share, "0.44.0", extraEntry: "../../evil.txt");
            var r = Updater.CheckAndStage(V43, FolderConfig(share), updatesRoot: Path.Combine(_tmp, "u"));
            Assert.StartsWith("Could not check for updates", r);
            Assert.False(File.Exists(Path.Combine(_tmp, "evil.txt")));
        }

        [Fact]
        public void ChecksumMismatchIsRejected()
        {
            var share = Path.Combine(_tmp, "share");
            var zip = MakePackage(share, "0.44.0");
            var offer = new UpdateOffer { Version = new Version(0, 44, 0), Location = zip, Sha256 = "00" };
            var dest = Path.Combine(_tmp, "d", "x.zip");
            Assert.Throws<InvalidDataException>(() => Updater.Fetch(offer, dest));
            Assert.False(File.Exists(dest));
            offer.Sha256 = Updater.Sha256Of(zip);
            Updater.Fetch(offer, dest);
            Assert.True(File.Exists(dest));
        }

        [Fact]
        public void StateKeepsMultiLineNotes()
        {
            var path = Path.Combine(_tmp, "state.ini");
            new UpdateState { StagedVersion = "0.44.0", StagedNotes = "line 1\nC:\\path\nline 3" }.Save(path);
            Assert.Equal("line 1\nC:\\path\nline 3", UpdateState.Load(path).StagedNotes);
        }
    }
}
