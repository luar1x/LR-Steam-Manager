using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace LRSteamManager
{
    /// <summary>Locates the Steam installation, the logged-in user and library folders.</summary>
    static class SteamEnv
    {
        public const ulong SteamId64Base = 76561197960265728UL;

        public static string SteamPath
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    {
                        var p = k == null ? null : k.GetValue("SteamPath") as string;
                        if (!string.IsNullOrEmpty(p)) return System.IO.Path.GetFullPath(p.Replace('/', '\\'));
                    }
                }
                catch { }
                try
                {
                    using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam"))
                    {
                        var p = k == null ? null : k.GetValue("InstallPath") as string;
                        if (!string.IsNullOrEmpty(p)) return p;
                    }
                }
                catch { }
                return null;
            }
        }

        static int ActiveValue(string name)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\ActiveProcess"))
                {
                    if (k == null) return 0;
                    var v = k.GetValue(name);
                    return v is int ? (int)v : 0;
                }
            }
            catch { return 0; }
        }

        public static uint ActiveUser { get { return unchecked((uint)ActiveValue("ActiveUser")); } }

        /// <summary>True when the Steam client reports this app as running (per-app "Running" flag or the current game).</summary>
        public static bool IsAppRunning(uint appid)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\" + appid))
                {
                    var v = k == null ? null : k.GetValue("Running");
                    if (v is int && (int)v == 1) return true;
                }
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                {
                    var v = k == null ? null : k.GetValue("RunningAppID");
                    if (v is int && unchecked((uint)(int)v) == appid) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>The game Steam currently shows on the profile as "in game" (0 = none).</summary>
        public static uint ShownAppId
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    {
                        var v = k == null ? null : k.GetValue("RunningAppID");
                        return v is int ? unchecked((uint)(int)v) : 0;
                    }
                }
                catch { return 0; }
            }
        }

        public static bool IsSteamRunning()
        {
            int pid = ActiveValue("pid");
            if (pid <= 0) return false;
            try
            {
                using (var p = Process.GetProcessById(pid))
                {
                    if (p.HasExited) return false;
                    if (!p.ProcessName.StartsWith("steam", StringComparison.OrdinalIgnoreCase)) return false;
                }
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { /* access denied – process exists */ }
            return ActiveUser != 0;
        }

        static readonly object loginLock = new object();
        static KV loginUsers;
        static string loginFile;
        static DateTime loginTime;

        // parsed once and reused until Steam rewrites the file (the panel asks for the account every few seconds)
        static KV LoginUsers()
        {
            var sp = SteamPath;
            if (sp == null) return null;
            var f = System.IO.Path.Combine(sp, "config", "loginusers.vdf");
            try
            {
                if (!File.Exists(f)) return null;
                var mt = File.GetLastWriteTimeUtc(f);
                lock (loginLock)
                {
                    if (loginUsers != null && loginFile == f && loginTime == mt) return loginUsers;
                    loginUsers = KV.ParseText(File.ReadAllText(f, Encoding.UTF8))["users"];
                    loginFile = f;
                    loginTime = mt;
                    return loginUsers;
                }
            }
            catch { return null; }
        }

        /// <summary>32-bit account id of the logged in (or most recent) user.</summary>
        public static uint AccountId()
        {
            uint a = ActiveUser;
            if (a != 0) return a;
            var users = LoginUsers();
            if (users != null)
            {
                KV pick = null;
                foreach (var u in users.Children)
                {
                    if (pick == null) pick = u;
                    if (u.Str("MostRecent") == "1" || u.Str("mostrecent") == "1") { pick = u; break; }
                }
                ulong id;
                if (pick != null && ulong.TryParse(pick.Key, out id) && id > SteamId64Base) return (uint)(id - SteamId64Base);
            }
            return 0;
        }

        public static string PersonaName(uint account)
        {
            var users = LoginUsers();
            if (users == null || account == 0) return null;
            var u = users[(SteamId64Base + account).ToString()];
            return u == null ? null : u.Str("PersonaName");
        }

        public static string Language
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam"))
                    {
                        var l = k == null ? null : k.GetValue("Language") as string;
                        if (!string.IsNullOrEmpty(l)) return l;
                    }
                }
                catch { }
                return "english";
            }
        }

        public static List<string> Libraries()
        {
            var list = new List<string>();
            var sp = SteamPath;
            if (sp == null) return list;
            list.Add(sp);
            var f = System.IO.Path.Combine(sp, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(f)) return list;
            try
            {
                var kv = KV.ParseText(File.ReadAllText(f, Encoding.UTF8));
                var root = kv["libraryfolders"];
                if (root == null) return list;
                foreach (var c in root.Children)
                {
                    string p = c.Value ?? c.Str("path");
                    if (string.IsNullOrEmpty(p) || !Directory.Exists(p)) continue;
                    p = System.IO.Path.GetFullPath(p);
                    bool dup = false;
                    foreach (var x in list) if (string.Equals(x.TrimEnd('\\'), p.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) dup = true;
                    if (!dup) list.Add(p);
                }
            }
            catch { }
            return list;
        }
    }

    /// <summary>Finds a usable 64-bit steam_api64.dll (flat API) on the machine.</summary>
    static class SteamApiDll
    {
        public static string DllPath;
        public static string Status = "Aranıyor…";
        public static string Source;
        static readonly object L = new object();

        public static void Ensure(bool rescan)
        {
            lock (L)
            {
                try
                {
                    var exeDir = System.IO.Path.GetDirectoryName(Program.ExePath);
                    var local = System.IO.Path.Combine(exeDir, "steam_api64.dll");
                    if (Score(local) > 0) { DllPath = local; Source = local; Status = "Hazır"; return; }

                    var cached = System.IO.Path.Combine(Program.DataDir, "steam_api64.dll");
                    if (!rescan && Score(cached) > 0)
                    {
                        DllPath = cached;
                        if (Source == null) Source = ReadSourceNote() ?? cached;
                        Status = "Hazır";
                        return;
                    }

                    Status = "Kütüphaneler taranıyor…";
                    var found = new List<string>();
                    foreach (var lib in SteamEnv.Libraries())
                    {
                        var common = System.IO.Path.Combine(lib, "steamapps", "common");
                        if (Directory.Exists(common)) Scan(common, 0, found);
                    }
                    string best = null; int bestScore = 0; DateTime bestTime = DateTime.MinValue;
                    foreach (var f in found)
                    {
                        int s = Score(f);
                        if (s <= 0) continue;
                        var t = File.GetLastWriteTimeUtc(f);
                        if (s > bestScore || (s == bestScore && t > bestTime)) { best = f; bestScore = s; bestTime = t; }
                    }
                    if (best == null)
                    {
                        if (Score(cached) > 0) { DllPath = cached; Status = "Hazır"; return; }
                        DllPath = null;
                        Status = "steam_api64.dll bulunamadı. Herhangi bir oyunun klasöründen bu dosyayı LRSteamManager.exe'nin yanına kopyala.";
                        return;
                    }
                    try
                    {
                        File.Copy(best, cached, true);
                        File.WriteAllText(System.IO.Path.Combine(Program.DataDir, "steam_api64.source.txt"), best);
                        DllPath = cached;
                    }
                    catch
                    {
                        DllPath = Score(cached) > 0 ? cached : best;
                    }
                    Source = best;
                    Status = "Hazır";
                    Log.Write("steam_api64.dll seçildi: " + best);
                }
                catch (Exception ex)
                {
                    Status = "Hata: " + ex.Message;
                    Log.Write("SteamApiDll: " + ex);
                }
            }
        }

        static string ReadSourceNote()
        {
            try { return File.ReadAllText(System.IO.Path.Combine(Program.DataDir, "steam_api64.source.txt")).Trim(); } catch { return null; }
        }

        static void Scan(string dir, int depth, List<string> found)
        {
            if (depth > 7) return;
            try
            {
                foreach (var f in Directory.GetFiles(dir, "steam_api64.dll")) found.Add(f);
                foreach (var d in Directory.GetDirectories(dir))
                {
                    try
                    {
                        if ((new DirectoryInfo(d).Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch { continue; }
                    Scan(d, depth + 1, found);
                }
            }
            catch { }
        }

        /// <summary>0 = unusable, 1 = ISteamUserStats v011/v012 flat API, 2 = v013.</summary>
        public static int Score(string file)
        {
            try
            {
                if (!File.Exists(file)) return 0;
                var b = File.ReadAllBytes(file);
                if (b.Length < 1024 || b[0] != 'M' || b[1] != 'Z') return 0;
                int pe = BitConverter.ToInt32(b, 0x3C);
                if (pe <= 0 || pe + 6 > b.Length || BitConverter.ToUInt16(b, pe + 4) != 0x8664) return 0;
                var s = Encoding.ASCII.GetString(b);
                if (s.IndexOf("SteamAPI_ISteamUserStats_SetAchievement", StringComparison.Ordinal) < 0) return 0;
                if (s.IndexOf("SteamAPI_SteamUserStats_v013", StringComparison.Ordinal) >= 0) return 2;
                if (s.IndexOf("SteamAPI_SteamUserStats_v012", StringComparison.Ordinal) >= 0) return 1;
                if (s.IndexOf("SteamAPI_SteamUserStats_v011", StringComparison.Ordinal) >= 0) return 1;
                return 0;
            }
            catch { return 0; }
        }
    }
}
