using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace LRSteamManager
{
    public class GameInfo
    {
        public uint appid;
        public string name;
        public int playtime;      // minutes
        public long lastPlayed;   // unix
        public bool installed;
        public int achievements;  // -1 = unknown
        public string type;
    }

    public class SchemaAch
    {
        public string id, name, desc, icon, iconGray;
        public bool hidden;
    }

    public class Schema
    {
        public string gameName;
        public List<SchemaAch> achs = new List<SchemaAch>();
    }

    public class SettingsData
    {
        public bool autoResume = true;
        public bool startWithWindows = false;
        public bool notifications = true;
        public List<uint> extraApps = new List<uint>();
    }

    static class Settings
    {
        public static SettingsData D = new SettingsData();
        static string FilePath { get { return Path.Combine(Program.DataDir, "settings.json"); } }

        public static void Load()
        {
            try { if (File.Exists(FilePath)) D = Json.Read<SettingsData>(File.ReadAllText(FilePath, Encoding.UTF8)) ?? new SettingsData(); }
            catch (Exception ex) { Log.Write("Settings: " + ex.Message); D = new SettingsData(); }
            if (D.extraApps == null) D.extraApps = new List<uint>();
        }

        public static void Save()
        {
            try { File.WriteAllText(FilePath, Json.Write(D), Encoding.UTF8); } catch (Exception ex) { Log.Write("Settings save: " + ex.Message); }
            ApplyAutostart();
        }

        public static void ApplyAutostart()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (k == null) return;
                    if (k.GetValue("PlaySim") != null) k.DeleteValue("PlaySim", false); // value written by older builds
                    if (D.startWithWindows) k.SetValue(Program.AppId, "\"" + Program.ExePath + "\" --background");
                    else if (k.GetValue(Program.AppId) != null) k.DeleteValue(Program.AppId, false);
                }
            }
            catch { }
        }
    }

    /// <summary>Builds the game list from local Steam data (no API key needed).</summary>
    static class Library
    {
        static readonly object L = new object();
        static List<GameInfo> games;
        static Dictionary<uint, int[]> ptCache;
        static string ptFile;
        static DateTime ptTime;
        static readonly Dictionary<uint, Dictionary<string, double>> pctCache = new Dictionary<uint, Dictionary<string, double>>();
        static readonly Dictionary<string, string> imgCache = new Dictionary<string, string>();

        public static List<GameInfo> GetGames(bool refresh)
        {
            lock (L)
            {
                if (games == null || refresh) Build();
                var pt = Playtimes();
                foreach (var g in games)
                {
                    int[] v;
                    if (pt.TryGetValue(g.appid, out v)) { g.playtime = v[0]; g.lastPlayed = v[1]; }
                }
                return games.OrderByDescending(g => g.lastPlayed).ThenBy(g => g.name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }
        }

        public static GameInfo Find(uint appid)
        {
            foreach (var g in GetGames(false)) if (g.appid == appid) return g;
            return null;
        }

        static void Build()
        {
            var list = new List<GameInfo>();
            var sp = SteamEnv.SteamPath;
            if (sp == null) { games = list; return; }

            var ids = new HashSet<uint>();
            var installed = new Dictionary<uint, string>();
            foreach (var lib in SteamEnv.Libraries())
            {
                var sa = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(sa)) continue;
                foreach (var acf in Directory.GetFiles(sa, "appmanifest_*.acf"))
                {
                    try
                    {
                        var st = KV.ParseText(File.ReadAllText(acf, Encoding.UTF8))["AppState"];
                        uint id;
                        if (st != null && uint.TryParse(st.Str("appid"), out id)) { installed[id] = st.Str("name"); ids.Add(id); }
                    }
                    catch { }
                }
            }
            var lc = Path.Combine(sp, "appcache", "librarycache");
            if (Directory.Exists(lc))
                foreach (var d in Directory.GetDirectories(lc))
                {
                    uint id;
                    if (uint.TryParse(Path.GetFileName(d), out id)) ids.Add(id);
                }
            foreach (var kv in Playtimes()) if (kv.Value[0] > 0) ids.Add(kv.Key);
            foreach (var id in Settings.D.extraApps) ids.Add(id);

            var info = AppInfoReader.Read(Path.Combine(sp, "appcache", "appinfo.vdf"), ids);
            var extra = new HashSet<uint>(Settings.D.extraApps);
            foreach (var id in ids)
            {
                AppInfoReader.Info ai;
                info.TryGetValue(id, out ai);
                string type = ai != null ? ai.Type : "";
                var schemaFile = SchemaPath(id);
                bool hasSchema = schemaFile != null && File.Exists(schemaFile);
                bool keep = type == "game" || extra.Contains(id) || (type == "" && (installed.ContainsKey(id) || hasSchema)) || (hasSchema && type != "tool" && type != "config");
                if (!keep) continue;
                string name = null;
                installed.TryGetValue(id, out name);
                if (string.IsNullOrEmpty(name) && ai != null) name = ai.Name;
                int count = -1;
                if (hasSchema)
                {
                    var sc = ReadSchema(id);
                    if (sc != null)
                    {
                        count = sc.achs.Count;
                        if (string.IsNullOrEmpty(name)) name = sc.gameName;
                    }
                }
                if (string.IsNullOrEmpty(name)) name = "App " + id;
                list.Add(new GameInfo { appid = id, name = name, installed = installed.ContainsKey(id), achievements = count, type = type });
            }
            games = list;
        }

        public static string SchemaPath(uint appid)
        {
            var sp = SteamEnv.SteamPath;
            return sp == null ? null : Path.Combine(sp, "appcache", "stats", "UserGameStatsSchema_" + appid + ".bin");
        }

        static readonly Dictionary<uint, KeyValuePair<DateTime, Schema>> schemaCache = new Dictionary<uint, KeyValuePair<DateTime, Schema>>();

        /// <summary>Achievement schema of a game; parsed once and reused until Steam rewrites the file.</summary>
        public static Schema ReadSchema(uint appid)
        {
            var f = SchemaPath(appid);
            if (f == null || !File.Exists(f)) return null;
            DateTime mt;
            try { mt = File.GetLastWriteTimeUtc(f); } catch { return null; }
            lock (schemaCache)
            {
                KeyValuePair<DateTime, Schema> c;
                if (schemaCache.TryGetValue(appid, out c) && c.Key == mt) return c.Value;
            }
            var s = ParseSchema(appid, f);
            if (s != null) lock (schemaCache) schemaCache[appid] = new KeyValuePair<DateTime, Schema>(mt, s);
            return s;
        }

        static Schema ParseSchema(uint appid, string f)
        {
            try
            {
                var root = KV.ParseBinary(File.ReadAllBytes(f));
                if (root.Children.Count == 0) return null;
                var top = root.Children[0];
                var s = new Schema { gameName = top.Str("gamename") };
                var stats = top["stats"];
                if (stats != null)
                    foreach (var st in stats.Children)
                    {
                        var bits = st["bits"];
                        if (bits == null) continue;
                        foreach (var b in bits.Children)
                        {
                            var a = new SchemaAch { id = b.Str("name") };
                            if (a.id == null) continue;
                            var disp = b["display"];
                            if (disp != null)
                            {
                                a.name = Loc(disp["name"]);
                                a.desc = Loc(disp["desc"]);
                                a.hidden = disp.Str("hidden") == "1";
                                a.icon = disp.Str("icon");
                                a.iconGray = disp.Str("icon_gray");
                            }
                            s.achs.Add(a);
                        }
                    }
                return s;
            }
            catch (Exception ex) { Log.Write("Schema " + appid + ": " + ex.Message); return null; }
        }

        static string Loc(KV n)
        {
            if (n == null) return null;
            if (n.Value != null) return n.Value;
            var v = n.Str(SteamEnv.Language) ?? n.Str("english");
            if (v != null) return v;
            foreach (var c in n.Children) if (c.Key != "token" && c.Value != null) return c.Value;
            return null;
        }

        /// <summary>appid → [minutes, lastPlayedUnix] from userdata/&lt;id&gt;/config/localconfig.vdf.</summary>
        public static Dictionary<uint, int[]> Playtimes()
        {
            lock (L)
            {
                var res = new Dictionary<uint, int[]>();
                var sp = SteamEnv.SteamPath;
                uint acct = SteamEnv.AccountId();
                if (sp == null || acct == 0) return res;
                var f = Path.Combine(sp, "userdata", acct.ToString(), "config", "localconfig.vdf");
                if (!File.Exists(f)) return res;
                var mt = File.GetLastWriteTimeUtc(f);
                if (ptCache != null && ptFile == f && ptTime == mt) return ptCache;
                try
                {
                    var root = KV.ParseText(File.ReadAllText(f, Encoding.UTF8));
                    var apps = root.Path("UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
                    if (apps != null)
                        foreach (var a in apps.Children)
                        {
                            uint id;
                            if (!uint.TryParse(a.Key, out id)) continue;
                            int pt; long lp;
                            int.TryParse(a.Str("Playtime"), out pt);
                            long.TryParse(a.Str("LastPlayed"), out lp);
                            if (pt > 0 || lp > 0) res[id] = new[] { pt, (int)lp };
                        }
                    ptCache = res; ptFile = f; ptTime = mt;
                }
                catch (Exception ex) { Log.Write("localconfig: " + ex.Message); }
                return res;
            }
        }

        public static int Playtime(uint appid)
        {
            int[] v;
            return Playtimes().TryGetValue(appid, out v) ? v[0] : 0;
        }

        /// <summary>Percentages if known (memory or disk); otherwise starts a background download and returns an empty set.</summary>
        public static Dictionary<string, double> CachedPercents(uint appid)
        {
            lock (pctCache)
            {
                Dictionary<string, double> c;
                if (pctCache.TryGetValue(appid, out c)) return c;
            }
            var disk = FromDisk(appid);
            if (disk != null) return disk;
            System.Threading.ThreadPool.QueueUserWorkItem(_ => GlobalPercents(appid));
            return new Dictionary<string, double>();
        }

        static readonly Dictionary<uint, object> pctGates = new Dictionary<uint, object>();
        static readonly HashSet<uint> pctRefreshing = new HashSet<uint>();
        const double PctMaxAgeDays = 3; // rarity changes slowly: older copies are shown and refreshed in the background

        static string PctFile(uint appid) { return Path.Combine(Program.DataDir, "cache", "pct_" + appid + ".json"); }

        // Saved percentages (also put in memory). Stale ones are returned too and refreshed in the background.
        static Dictionary<string, double> FromDisk(uint appid)
        {
            try
            {
                var f = PctFile(appid);
                if (!File.Exists(f)) return null;
                var d = Json.Read<Dictionary<string, double>>(File.ReadAllText(f, Encoding.UTF8));
                if (d == null) return null;
                lock (pctCache) pctCache[appid] = d;
                if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays > PctMaxAgeDays)
                {
                    bool start;
                    lock (pctRefreshing) start = pctRefreshing.Add(appid);
                    if (start) System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                    {
                        try { var fresh = Download(appid); if (fresh != null) { lock (pctCache) pctCache[appid] = fresh; ToDisk(appid, fresh); } }
                        finally { lock (pctRefreshing) pctRefreshing.Remove(appid); }
                    });
                }
                return d;
            }
            catch { return null; }
        }

        static void ToDisk(uint appid, Dictionary<string, double> d)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PctFile(appid)));
                File.WriteAllText(PctFile(appid), Json.Write(d), Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>Global unlock percentages: memory, then disk, then the public Steam Web API (no key, only the appid is sent).
        /// Requests for the same game wait for one download instead of starting their own.</summary>
        public static Dictionary<string, double> GlobalPercents(uint appid)
        {
            Dictionary<string, double> c;
            lock (pctCache) { if (pctCache.TryGetValue(appid, out c)) return c; }
            object gate;
            lock (pctGates) { if (!pctGates.TryGetValue(appid, out gate)) pctGates[appid] = gate = new object(); }
            lock (gate)
            {
                lock (pctCache) { if (pctCache.TryGetValue(appid, out c)) return c; }
                var disk = FromDisk(appid);
                if (disk != null) return disk;
                var res = Download(appid);
                if (res == null) return new Dictionary<string, double>();
                lock (pctCache) pctCache[appid] = res;
                ToDisk(appid, res);
                return res;
            }
        }

        // null when the request failed (it is tried again next time)
        static Dictionary<string, double> Download(uint appid)
        {
            var res = new Dictionary<string, double>();
            try
            {
                var req = (HttpWebRequest)WebRequest.Create("https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v0002/?gameid=" + appid + "&format=json");
                req.Timeout = 6000;
                req.ReadWriteTimeout = 6000;
                req.UserAgent = "LRSteamManager/" + Program.Version;
                using (var resp = req.GetResponse())
                using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    var root = Json.Obj(sr.ReadToEnd());
                    var ap = root.ContainsKey("achievementpercentages") ? root["achievementpercentages"] as Dictionary<string, object> : null;
                    foreach (var o in Json.Arr(ap, "achievements"))
                    {
                        var d = o as Dictionary<string, object>;
                        var n = Json.Str(d, "name");
                        if (n != null) res[n] = Json.Num(d, "percent", 0);
                    }
                }
            }
            catch (Exception ex) { Log.Write("GlobalPercents " + appid + ": " + ex.Message); return null; }
            return res;
        }

        static readonly Dictionary<string, string[]> ImgNames = new Dictionary<string, string[]>
        {
            { "capsule", new[] { "library_600x900.jpg", "library_capsule.jpg" } },
            { "hero", new[] { "library_hero.jpg" } },
            { "logo", new[] { "logo.png" } },
            { "header", new[] { "header.jpg", "library_header.jpg" } },
        };

        /// <summary>Returns a local file path for a library image, or null (caller then redirects to the CDN).</summary>
        public static string Image(uint appid, string kind, out string cdnName)
        {
            string[] names;
            cdnName = null;
            if (!ImgNames.TryGetValue(kind, out names)) return null;
            cdnName = names[0];
            var key = appid + "/" + kind;
            lock (imgCache)
            {
                string c;
                if (imgCache.TryGetValue(key, out c)) return c;
            }
            string found = null;
            var sp = SteamEnv.SteamPath;
            if (sp != null)
            {
                var dir = Path.Combine(sp, "appcache", "librarycache", appid.ToString());
                if (Directory.Exists(dir))
                {
                    foreach (var n in names)
                    {
                        try
                        {
                            var hits = Directory.GetFiles(dir, n, SearchOption.AllDirectories);
                            if (hits.Length > 0) { found = hits[0]; break; }
                        }
                        catch { }
                    }
                }
            }
            lock (imgCache) imgCache[key] = found;
            return found;
        }
    }
}
