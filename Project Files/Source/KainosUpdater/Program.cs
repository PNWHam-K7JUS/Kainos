/*  KainosUpdater - Program.cs

This file is part of Kainos, a program that implements a Software-Defined Radio.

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
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Kainos.Updater
{
    // Swaps in the files of a small Kainos update (KainosDeltaUpdate.cs downloads and checks them first).
    //
    // Kainos copies this program to the update's folder in %TEMP% and starts it as it closes, so the installed copy of
    // this program can be updated too. It waits for Kainos to exit, then copies the new files over the install. A
    // file that can't be replaced puts every file already copied back, so the install is never left half-updated.
    // Kainos is in Program Files, so the copying runs as a second, elevated copy of this program (one UAC prompt);
    // Kainos is restarted from this first, non-elevated one so it doesn't run as administrator.
    //
    //   KainosUpdater --staging <folder> --target <install folder> --version <x.y.z> [--pid <Kainos's pid>]
    //                 [--restart <Kainos.exe> --args <base64 of its command line>]
    //   KainosUpdater --apply --staging <folder> --target <install folder> --version <x.y.z>   (the elevated half)
    //
    // The staging folder holds plan.txt ("relative path<TAB>sha256" per line) and the new files under new\. The log
    // is staging\update.log, copied to %APPDATA%\OpenHPSDR\Kainos-x64\update.log at the end.
    internal static class Program
    {
        private const int EXIT_OK = 0, EXIT_FAILED = 1, EXIT_CANCELLED = 2;
        private static string _log;

        [STAThread]
        private static int Main(string[] argv)
        {
            Dictionary<string, string> a = parse(argv);
            string staging = get(a, "staging"), target = get(a, "target"), version = get(a, "version");
            if (staging == null || target == null || version == null || !Directory.Exists(staging) || !Directory.Exists(target))
            {
                MessageBox.Show("KainosUpdater is started by Kainos when it installs an update.", "Kainos update", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return EXIT_FAILED;
            }
            _log = Path.Combine(staging, "update.log");

            if (a.ContainsKey("apply")) return apply(staging, target, version);

            log("Kainos update to " + version + ": " + target);
            int rc = EXIT_FAILED;
            try
            {
                if (!waitForKainos(get(a, "pid")))
                {
                    log("Kainos didn't close");
                    tell("Kainos didn't close, so the update wasn't installed. Kainos is unchanged: it will offer the update again.", MessageBoxIcon.Warning);
                    return EXIT_CANCELLED;
                }
                if (canWrite(target)) rc = apply(staging, target, version);
                else rc = applyElevated(staging, target, version);
            }
            catch (Exception ex) { log("failed: " + ex); rc = EXIT_FAILED; }

            if (rc == EXIT_CANCELLED) tell("The update was cancelled, so Kainos is unchanged. It will offer the update again.", MessageBoxIcon.Information);
            else if (rc != EXIT_OK) tell("The update couldn't be installed, so Kainos is unchanged. The full installer is on the Kainos releases page.\r\n\r\nThe details are in " + savedLog(), MessageBoxIcon.Warning);
            savedLog();

            string exe = get(a, "restart");
            if (exe != null && File.Exists(exe))
            {
                string args = "";
                try { if (get(a, "args") != null) args = Encoding.UTF8.GetString(Convert.FromBase64String(get(a, "args"))); } catch { }
                try { Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = true }); log("restarted Kainos " + args); }
                catch (Exception ex) { log("couldn't restart Kainos: " + ex.Message); }
                savedLog();
            }
            return rc;
        }

        // ---- the first half (not elevated) ----

        // Kainos starts this as it closes: up to 3 minutes for it to save its settings and exit
        private static bool waitForKainos(string pid)
        {
            int id;
            if (pid == null || !int.TryParse(pid, out id)) return true;
            try
            {
                using (Process p = Process.GetProcessById(id))
                {
                    if (!p.WaitForExit(180000)) return false;
                }
            }
            catch (ArgumentException) { }   // already gone
            Thread.Sleep(500);
            return true;
        }

        private static bool canWrite(string folder)
        {
            string probe = Path.Combine(folder, ".kainos-update-" + Guid.NewGuid().ToString("N"));
            try { File.WriteAllText(probe, ""); File.Delete(probe); return true; }
            catch { return false; }
        }

        private static int applyElevated(string staging, string target, string version)
        {
            log("the install folder needs administrator rights: asking");
            ProcessStartInfo si = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName,
                "--apply --staging " + quote(staging) + " --target " + quote(target) + " --version " + quote(version))
            { UseShellExecute = true, Verb = "runas", WorkingDirectory = staging };
            try
            {
                using (Process p = Process.Start(si))
                {
                    p.WaitForExit();
                    log("elevated copy finished: " + p.ExitCode);
                    return p.ExitCode;
                }
            }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { log("UAC declined"); return EXIT_CANCELLED; }
        }

        // ---- the copy (elevated when the install needs it) ----

        private static int apply(string staging, string target, string version)
        {
            List<KeyValuePair<string, string>> plan = new List<KeyValuePair<string, string>>();
            string newDir = Path.Combine(staging, "new");
            string fullTarget = Path.GetFullPath(target).TrimEnd('\\') + "\\";
            foreach (string line in File.ReadAllLines(Path.Combine(staging, "plan.txt")))
            {
                string[] f = line.Split('\t');
                if (f.Length != 2 || f[0].Length == 0) continue;
                string dest = Path.GetFullPath(Path.Combine(target, f[0]));
                if (!dest.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase)) { log("refused: " + f[0] + " is outside the install"); return EXIT_FAILED; }
                plan.Add(new KeyValuePair<string, string>(f[0], f[1].ToLowerInvariant()));
            }
            log("copying " + plan.Count + " file(s)");

            // every new file is checked again here, just before it's used
            foreach (KeyValuePair<string, string> f in plan)
            {
                string src = Path.Combine(newDir, f.Key);
                if (!File.Exists(src) || sha256(src) != f.Value) { log("the downloaded " + f.Key + " doesn't match: nothing changed"); return EXIT_FAILED; }
            }

            // a file Kainos (or a module's helper) still has open: up to 30 s for it to be let go
            foreach (KeyValuePair<string, string> f in plan)
            {
                string dest = Path.Combine(target, f.Key);
                if (!waitUnlocked(dest)) { log(f.Key + " is still in use: nothing changed"); return EXIT_FAILED; }
            }

            string backup = Path.Combine(staging, "backup");
            Directory.CreateDirectory(backup);
            List<KeyValuePair<string, bool>> done = new List<KeyValuePair<string, bool>>();   // path, existed before
            try
            {
                foreach (KeyValuePair<string, string> f in plan)
                {
                    string dest = Path.Combine(target, f.Key);
                    bool existed = File.Exists(dest);
                    if (existed)
                    {
                        string b = Path.Combine(backup, f.Key);
                        Directory.CreateDirectory(Path.GetDirectoryName(b));
                        File.Copy(dest, b, true);
                    }
                    done.Add(new KeyValuePair<string, bool>(f.Key, existed));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (Environment.GetEnvironmentVariable("KAINOS_UPDATER_TEST_FAIL") == f.Key) throw new IOException("test: refusing " + f.Key);
                    File.Copy(Path.Combine(newDir, f.Key), dest, true);
                    if (sha256(dest) != f.Value) throw new IOException(f.Key + " didn't copy correctly");
                    log("  " + f.Key);
                }
            }
            catch (Exception ex)
            {
                log("failed: " + ex.Message + ": putting back " + done.Count + " file(s)");
                foreach (KeyValuePair<string, bool> d in done)
                {
                    string dest = Path.Combine(target, d.Key);
                    try
                    {
                        if (d.Value) File.Copy(Path.Combine(backup, d.Key), dest, true);
                        else if (File.Exists(dest)) File.Delete(dest);
                    }
                    catch (Exception rex) { log("  couldn't put back " + d.Key + ": " + rex.Message); }
                }
                return EXIT_FAILED;
            }

            setAppsListVersion(target, version);
            log("done: Kainos " + version);
            return EXIT_OK;
        }

        private static bool waitUnlocked(string path)
        {
            if (!File.Exists(path)) return true;
            for (int i = 0; i < 60; i++)
            {
                try { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true; }
                catch (IOException) { Thread.Sleep(500); }
                catch (UnauthorizedAccessException) { return true; }    // read-only: the copy reports it
            }
            return false;
        }

        // Windows's Apps list shows the installer's version: it's set to the update's (only the shown number: the
        // installer still knows it as the version it installed, and the next full installer replaces it as usual)
        private static void setAppsListVersion(string target, string version)
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey un = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                {
                    if (un == null) return;
                    foreach (string name in un.GetSubKeyNames())
                    {
                        using (RegistryKey k = un.OpenSubKey(name))
                        {
                            string shown = k == null ? null : k.GetValue("DisplayName") as string;
                            if (shown == null || !shown.StartsWith("Kainos", StringComparison.OrdinalIgnoreCase)) continue;
                            if (!installedHere(name, target)) continue;
                        }
                        using (RegistryKey w = un.OpenSubKey(name, true))
                        {
                            w.SetValue("DisplayVersion", version);
                            log("Apps list shows " + version);
                        }
                    }
                }
            }
            catch (Exception ex) { log("Apps list version not changed: " + ex.Message); }
        }

        // the entry is this install when Windows Installer has Kainos.exe in the target folder for that product
        private static bool installedHere(string productCode, string target)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WindowsInstaller.Installer");
                object inst = Activator.CreateInstance(t);
                string loc = (string)t.InvokeMember("ProductInfo", System.Reflection.BindingFlags.GetProperty, null, inst, new object[] { productCode, "InstallLocation" });
                if (!string.IsNullOrEmpty(loc)) return string.Equals(Path.GetFullPath(loc).TrimEnd('\\'), Path.GetFullPath(target).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch { }
            // no install location recorded: the usual folder
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return string.Equals(Path.GetFullPath(target).TrimEnd('\\'), Path.Combine(pf, "OpenHPSDR", "Kainos-HL2"), StringComparison.OrdinalIgnoreCase);
        }

        // ---- small things ----

        private static string sha256(string path)
        {
            using (SHA256 h = SHA256.Create())
            using (FileStream s = File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        private static Dictionary<string, string> parse(string[] argv)
        {
            Dictionary<string, string> a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < argv.Length; i++)
            {
                if (!argv[i].StartsWith("--")) continue;
                string k = argv[i].Substring(2);
                if (i + 1 < argv.Length && !argv[i + 1].StartsWith("--")) a[k] = argv[++i];
                else a[k] = "";
            }
            return a;
        }

        private static string get(Dictionary<string, string> a, string k) { string v; return a.TryGetValue(k, out v) && v.Length > 0 ? v : null; }

        private static string quote(string s) { return "\"" + s.TrimEnd('\\') + "\""; }

        private static void log(string s)
        {
            try { File.AppendAllText(_log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine); } catch { }
        }

        private static string savedLog()
        {
            string dest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenHPSDR", "Kainos-x64", "update.log");
            try { Directory.CreateDirectory(Path.GetDirectoryName(dest)); File.Copy(_log, dest, true); return dest; }
            catch { return _log; }
        }

        private static void tell(string text, MessageBoxIcon icon)
        {
            MessageBox.Show(text, "Kainos update", MessageBoxButtons.OK, icon);
        }
    }
}
