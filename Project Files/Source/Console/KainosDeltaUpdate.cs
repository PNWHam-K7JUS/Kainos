/*  KainosDeltaUpdate.cs

This file is part of Kainos, a program that implements a Software-Defined Radio.
Kainos is based on Thetis : https://github.com/ramdor/Thetis

Copyright (C) 2026 Justin Cron K7JUS

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <https://www.gnu.org/licenses/>.
*/

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace Thetis
{
    // Small updates: only the files that changed, instead of the whole installer.
    //
    // Each release has kainos-update.json beside its installer (made by Thetis-Installer\make-update.ps1): every file
    // the installer puts in the install folder, with its size, SHA-256 and where its compressed copy is (the release
    // that last changed it, so someone a few versions behind still gets only what differs). Kainos hashes its own
    // files, downloads the ones that differ to %TEMP%\KainosUpdate\<version>, checks them, and KainosUpdater.exe
    // copies them in once Kainos has closed (KainosUpdater\Program.cs).
    //
    // The full installer is offered instead when the update can't be small: the release adds or removes files
    // (minDeltaFrom: the oldest version with the same set of files), a file is missing here, most files differ (a
    // build that isn't a release), or the manifest can't be read.
    //
    // Testing: KAINOS_UPDATE_TEST=http://localhost:port/ reads version.json and kainos-<version>/kainos-update.json
    // from there instead of GitHub.
    internal class KainosDeltaPlan
    {
        internal class Entry { public string Path, Sha256, Url; public long Size, Packed; }

        public string Version;
        public string Reason;                       // why it can't be a small update (null: it can)
        public List<Entry> Files = new List<Entry>();
        public long DownloadBytes, FullBytes;
        public bool Ok { get { return Reason == null; } }

        public static KainosDeltaPlan No(string version, string reason) { return new KainosDeltaPlan { Version = version, Reason = reason }; }
    }

    internal static class KainosDeltaUpdate
    {
        private const string RELEASE_DOWNLOADS = "https://github.com/PNWHam-K7JUS/Kainos/releases/download/";
        public const string UPDATER = "KainosUpdater.exe";

        public static string TestBase
        {
            get
            {
                string b = Environment.GetEnvironmentVariable("KAINOS_UPDATE_TEST");
                return string.IsNullOrEmpty(b) ? null : b.TrimEnd('/') + "/";
            }
        }

        public static string ManifestUrl(string version) { return (TestBase ?? RELEASE_DOWNLOADS) + "kainos-" + version + "/kainos-update.json"; }

        public static string Staging(string version) { return Path.Combine(Path.GetTempPath(), "KainosUpdate", version); }

        // what a small update to this version would download (or why it can't be one)
        public static async Task<KainosDeltaPlan> Prepare(HttpClient http, string version)
        {
            string json;
            try { json = await http.GetStringAsync(ManifestUrl(version)); }
            catch { return KainosDeltaPlan.No(version, "this release has no small update"); }

            JObject m = JObject.Parse(json);
            string min = (string)m["minDeltaFrom"] ?? version;
            if (Common.CompareVersions(KainosVersion.Number, min) < 0)
                return KainosDeltaPlan.No(version, "Kainos's files changed in " + min + ", so this update needs the installer");

            string install = Application.StartupPath;
            if (!File.Exists(Path.Combine(install, UPDATER))) return KainosDeltaPlan.No(version, UPDATER + " is missing");

            List<KainosDeltaPlan.Entry> all = new List<KainosDeltaPlan.Entry>();
            foreach (JObject f in (JArray)m["files"])
                all.Add(new KainosDeltaPlan.Entry { Path = (string)f["path"], Sha256 = ((string)f["sha256"]).ToLowerInvariant(), Url = (string)f["url"], Size = (long)f["size"], Packed = (long)f["packed"] });

            // hashing every file (about 170 MB) takes a second or two: off the UI thread
            return await Task.Run(() =>
            {
                KainosDeltaPlan p = new KainosDeltaPlan { Version = version };
                foreach (KainosDeltaPlan.Entry e in all)
                {
                    p.FullBytes += e.Packed;
                    string local = Path.Combine(install, e.Path);
                    if (!File.Exists(local)) return KainosDeltaPlan.No(version, e.Path + " isn't installed here, so this update needs the installer");
                    if (sha256(local) != e.Sha256) { p.Files.Add(e); p.DownloadBytes += e.Packed; }
                }
                if (p.Files.Count == 0) return KainosDeltaPlan.No(version, "Kainos's files already match " + version);
                if (p.DownloadBytes > p.FullBytes * 6 / 10) return KainosDeltaPlan.No(version, "most of Kainos's files differ from the release's");
                return p;
            });
        }

        // downloads, unpacks and checks the files into the staging folder; progress is in compressed bytes
        public static async Task Download(KainosDeltaPlan plan, IProgress<long> progress, CancellationToken cancel)
        {
            string staging = Staging(plan.Version);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            string dir = Path.Combine(staging, "new");
            Directory.CreateDirectory(dir);
            long total = 0;
            using (HttpClient http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
            {
                foreach (KainosDeltaPlan.Entry e in plan.Files)
                {
                    string dest = Path.Combine(dir, e.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (HttpResponseMessage r = await http.GetAsync(e.Url, HttpCompletionOption.ResponseHeadersRead, cancel))
                    {
                        r.EnsureSuccessStatusCode();
                        long before = total;
                        using (Stream net = await r.Content.ReadAsStreamAsync())
                        using (CountingStream counted = new CountingStream(net, n => { total = before + n; progress.Report(total); }))
                        using (GZipStream gz = new GZipStream(counted, CompressionMode.Decompress))
                        using (FileStream fs = File.Create(dest))
                            await gz.CopyToAsync(fs, 81920, cancel);
                        total = before + e.Packed;
                        progress.Report(total);
                    }
                    if (sha256(dest) != e.Sha256) throw new IOException(e.Path + " didn't download correctly");
                }
            }
            File.WriteAllLines(Path.Combine(staging, "plan.txt"), plan.Files.Select(e => e.Path + "\t" + e.Sha256));
        }

        // ---- installing it as Kainos closes ----

        private static KainosDeltaPlan _pending;
        private static bool _restart;

        // installed when Kainos closes (restart: then started again, with the same command line)
        public static void InstallOnClose(KainosDeltaPlan plan, bool restart) { _pending = plan; _restart = restart; }

        // the console's FormClosed
        public static void Closed()
        {
            if (_pending == null) return;
            try
            {
                string staging = Staging(_pending.Version);
                string updater = Path.Combine(staging, UPDATER);
                File.Copy(Path.Combine(Application.StartupPath, UPDATER), updater, true);
                StringBuilder a = new StringBuilder();
                a.Append("--staging ").Append(quote(staging)).Append(" --target ").Append(quote(Application.StartupPath))
                 .Append(" --version ").Append(quote(_pending.Version)).Append(" --pid ").Append(Process.GetCurrentProcess().Id);
                if (_restart)
                {
                    string args = string.Join(" ", Environment.GetCommandLineArgs().Skip(1).Select(s => s.IndexOf(' ') >= 0 ? "\"" + s + "\"" : s));
                    a.Append(" --restart ").Append(quote(Application.ExecutablePath)).Append(" --args ").Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(args)));
                }
                Process.Start(new ProcessStartInfo(updater, a.ToString()) { UseShellExecute = false, WorkingDirectory = staging });
            }
            catch (Exception ex)
            {
                MessageBox.Show("The Kainos update couldn't be started (" + ex.Message + "). Kainos is unchanged: it will offer the update again.",
                                "Kainos update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            _pending = null;
        }

        private static string quote(string s) { return "\"" + s.TrimEnd('\\') + "\""; }

        private static string sha256(string path)
        {
            using (SHA256 h = SHA256.Create())
            using (FileStream s = File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        public static string Size(long bytes)
        {
            return bytes >= 1024 * 1024 ? (bytes / 1048576.0).ToString(bytes >= 10 * 1048576 ? "0" : "0.0") + " MB" : Math.Max(1, bytes / 1024) + " KB";
        }

        // counts what's read from the network (the compressed size) for the progress bar
        private class CountingStream : Stream
        {
            private readonly Stream _s; private readonly Action<long> _read; private long _n;
            public CountingStream(Stream s, Action<long> read) { _s = s; _read = read; }
            public override int Read(byte[] buffer, int offset, int count) { int r = _s.Read(buffer, offset, count); _n += r; _read(_n); return r; }
            public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) { int r = await _s.ReadAsync(buffer, offset, count, ct); _n += r; _read(_n); return r; }
            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { return _n; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin so) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
            public override void Write(byte[] b, int o, int c) { throw new NotSupportedException(); }
            protected override void Dispose(bool d) { if (d) _s.Dispose(); base.Dispose(d); }
        }
    }

    // The download's progress, then Restart now / When I close Kainos. Not modal: Kainos keeps running meanwhile.
    internal class KainosUpdateProgress : Form
    {
        private readonly KainosDeltaPlan _plan;
        private readonly Form _console;
        private readonly string _releases;
        private readonly Label _what;
        private readonly ProgressBar _bar;
        private readonly KainosWizardButton _left, _right;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private bool _ready;

        public KainosUpdateProgress(KainosDeltaPlan plan, Form console, string releases)
        {
            _plan = plan; _console = console; _releases = releases;
            Text = "Kainos update";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;      // CenterParent is only for ShowDialog: centred over Kainos on Load
            BackColor = KainosWindowTheme.WindowBg;
            ForeColor = KainosWindowTheme.Text;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(520, 170);
            Load += (s, e) => Location = new Point(_console.Left + (_console.Width - Width) / 2, _console.Top + (_console.Height - Height) / 2);

            Controls.Add(new Label { Text = "Kainos " + plan.Version, Location = new Point(20, 14), Size = new Size(480, 28), Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = KainosUI.GoldHi });
            _what = new Label { Location = new Point(20, 46), Size = new Size(480, 40), ForeColor = KainosWindowTheme.TextMid };
            _bar = new ProgressBar { Location = new Point(20, 90), Size = new Size(480, 16), Maximum = 1000 };
            _left = new KainosWizardButton("Cancel") { Location = new Point(20, 122), Size = new Size(190, 32) };
            _right = new KainosWizardButton("Restart now") { Location = new Point(330, 122), Size = new Size(170, 32), Accent = true, Visible = false };
            _left.Click += (s, e) => left();
            _right.Click += (s, e) => right();
            Controls.AddRange(new Control[] { _what, _bar, _left, _right });
            FormClosing += (s, e) => { if (!_ready) _cancel.Cancel(); };
            Shown += async (s, e) => await download();
        }

        private async Task download()
        {
            _what.Text = "Downloading " + _plan.Files.Count + " changed file" + (_plan.Files.Count == 1 ? "" : "s") + ", " + KainosDeltaUpdate.Size(_plan.DownloadBytes) +
                         " (the full installer is " + KainosDeltaUpdate.Size(_plan.FullBytes) + "). Kainos keeps running meanwhile.";
            try
            {
                Progress<long> p = new Progress<long>(n => { if (!IsDisposed) _bar.Value = (int)Math.Min(1000, n * 1000 / Math.Max(1, _plan.DownloadBytes)); });
                await KainosDeltaUpdate.Download(_plan, p, _cancel.Token);
            }
            catch (Exception ex)
            {
                if (IsDisposed || _cancel.IsCancellationRequested) return;
                _what.Text = "The update couldn't be downloaded (" + ex.Message + "). Kainos is unchanged; the full installer is on the releases page.";
                _left.Text = "Close";
                _right.Text = "Releases page";
                _right.Visible = true;
                return;
            }
            if (IsDisposed) return;
            _ready = true;
            _bar.Value = 1000;
            _what.Text = "Ready. Kainos will close, update and reopen in a few seconds (Windows may ask for permission first).";
            _left.Text = "When I close Kainos";
            _right.Visible = true;
        }

        private void left()
        {
            if (_ready) KainosDeltaUpdate.InstallOnClose(_plan, false);
            Close();
        }

        private void right()
        {
            if (!_ready)
            {
                try { Process.Start(new ProcessStartInfo(_releases) { UseShellExecute = true }); } catch { }
                Close();
                return;
            }
            KainosDeltaUpdate.InstallOnClose(_plan, true);
            Close();
            _console.Close();
        }
    }
}
