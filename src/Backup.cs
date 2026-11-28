using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace LRSteamManager
{
    /// <summary>Contents of a backup file (.json).</summary>
    public class BackupFile
    {
        public string app;
        public int format;
        public string version;
        public long exportedAt;
        public SettingsData settings;
        public List<Sim> sims;
        public Dictionary<string, string> drafts; // panel drafts kept in the browser storage (plan editor, Game Time selection)
    }

    /// <summary>Exports plans, sessions, settings and panel drafts to one file, and imports them on another install.</summary>
    static class Backup
    {
        const int Format = 1;
        const string Filter = "LR Steam Manager yedeği (*.json)|*.json|Tüm dosyalar (*.*)|*.*";

        static string Documents { get { return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); } }

        public static Dictionary<string, object> Export(Dictionary<string, string> drafts, out string error)
        {
            error = null;
            var data = new BackupFile
            {
                app = Program.Name,
                format = Format,
                version = Program.Version,
                exportedAt = Time.Unix(),
                settings = Settings.D,
                sims = Engine.Instance.Snapshot(null),
                drafts = CleanDrafts(drafts),
            };
            var path = (string)Program.RunOnUi(owner =>
            {
                using (var d = new SaveFileDialog())
                {
                    d.Title = "Yedeği kaydet";
                    d.Filter = Filter;
                    d.DefaultExt = "json";
                    d.AddExtension = true;
                    d.OverwritePrompt = true;
                    d.InitialDirectory = Documents;
                    d.FileName = Program.Name + " yedek " + DateTime.Now.ToString("yyyy-MM-dd") + ".json";
                    return Show(d, owner) ? d.FileName : null;
                }
            });
            if (path == null) return Cancelled();
            try { File.WriteAllText(path, Json.Write(data), new UTF8Encoding(false)); }
            catch (Exception ex) { error = "Dosya kaydedilemedi: " + ex.Message; return null; }
            Log.Write("Yedek kaydedildi: " + path);
            var r = Json.Ok();
            r["file"] = Path.GetFileName(path);
            r["sims"] = data.sims.Count;
            return r;
        }

        public static Dictionary<string, object> Import(out string error)
        {
            error = null;
            var path = (string)Program.RunOnUi(owner =>
            {
                using (var d = new OpenFileDialog())
                {
                    d.Title = "Yedek dosyasını seç";
                    d.Filter = Filter;
                    d.CheckFileExists = true;
                    d.InitialDirectory = Documents;
                    return Show(d, owner) ? d.FileName : null;
                }
            });
            if (path == null) return Cancelled();

            BackupFile data = null;
            try
            {
                if (new FileInfo(path).Length > 32L * 1024 * 1024) { error = "Dosya çok büyük, bir yedek dosyası değil."; return null; }
                data = Json.Read<BackupFile>(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception ex) { Log.Write("Yedek okunamadı: " + ex.Message); }
            if (data == null || data.app != Program.Name || data.sims == null) { error = "Bu dosya bir " + Program.Name + " yedeği değil."; return null; }
            if (data.format > Format) { error = "Bu yedek daha yeni bir sürümle oluşturulmuş. Önce uygulamayı güncelle."; return null; }

            var n = Engine.Instance.Import(data.sims);
            if (data.settings != null)
            {
                Settings.D.autoResume = data.settings.autoResume;
                Settings.D.startWithWindows = data.settings.startWithWindows;
                Settings.D.notifications = data.settings.notifications;
                if (data.settings.extraApps != null)
                    foreach (var id in data.settings.extraApps)
                        if (id != 0 && !Settings.D.extraApps.Contains(id)) Settings.D.extraApps.Add(id);
                Settings.Save();
            }
            Log.Write("Yedek içe aktarıldı: " + path + " (" + n[0] + " plan, " + n[1] + " oturum, " + n[3] + " zaten vardı)");
            var r = Json.Ok();
            r["file"] = Path.GetFileName(path);
            r["plans"] = n[0];
            r["sessions"] = n[1];
            r["paused"] = n[2];
            r["skipped"] = n[3];
            r["drafts"] = CleanDrafts(data.drafts);
            return r;
        }

        static Dictionary<string, object> Cancelled()
        {
            var r = Json.Ok();
            r["cancelled"] = true;
            return r;
        }

        // Only the panel's own draft keys, with sane sizes.
        static Dictionary<string, string> CleanDrafts(Dictionary<string, string> drafts)
        {
            var r = new Dictionary<string, string>();
            if (drafts == null) return r;
            foreach (var kv in drafts.Take(1000))
                if (kv.Key != null && kv.Value != null && kv.Value.Length < 1000000 && (kv.Key.StartsWith("lr.plan.") || kv.Key.StartsWith("lr.time.")))
                    r[kv.Key] = kv.Value;
            return r;
        }

        // Shows the dialog over the panel window; without one (browser mode, window hidden) a hidden top-most owner keeps it in front.
        static bool Show(CommonDialog d, IWin32Window owner)
        {
            if (owner != null) return d.ShowDialog(owner) == DialogResult.OK;
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            using (var f = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                TopMost = true,
                Opacity = 0,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(area.Left + area.Width / 2, area.Top + area.Height / 3, 1, 1),
            })
            {
                f.Show();
                f.Activate();
                return d.ShowDialog(f) == DialogResult.OK;
            }
        }
    }
}
