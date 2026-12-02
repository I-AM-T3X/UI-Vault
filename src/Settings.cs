using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace UIVault
{
    public static class Json
    {
        public static readonly JavaScriptSerializer S = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public static Dictionary<string, object> Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return new Dictionary<string, object>();
            try { return S.DeserializeObject(s) as Dictionary<string, object> ?? new Dictionary<string, object>(); }
            catch { return new Dictionary<string, object>(); }
        }

        public static string Stringify(object o) { return S.Serialize(o); }

        public static string Str(this Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
                return Convert.ToString(v, CultureInfo.InvariantCulture);
            return null;
        }

        public static long Long(this Dictionary<string, object> d, string key)
        {
            long n;
            var s = d.Str(key);
            return s != null && long.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out n) ? n : 0;
        }

        public static Dictionary<string, object> Obj(this Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v)) return v as Dictionary<string, object>;
            return null;
        }

        public static IEnumerable<Dictionary<string, object>> Arr(this Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v)) yield break;
            var arr = v as System.Collections.IEnumerable;
            if (arr == null) yield break;
            foreach (var x in arr)
            {
                var item = x as Dictionary<string, object>;
                if (item != null) yield return item;
            }
        }

        public static DateTime Date(this Dictionary<string, object> d, string key)
        {
            DateTime dt;
            var s = d.Str(key);
            if (s != null && DateTime.TryParse(s, CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dt))
                return dt.ToLocalTime();
            return DateTime.MinValue;
        }
    }

    public class AppSettings
    {
        public string WowRoot { get; set; }
        public string Flavor { get; set; }
        public string LocalBackupDir { get; set; }
        public bool IncludeInterface { get; set; }
        public bool IncludeWtf { get; set; }
        public bool SafetyBackup { get; set; }
        public int KeepLast { get; set; }
        public bool MinimizeToTray { get; set; }
        public bool CloseToTray { get; set; }
        public bool ShownTrayTip { get; set; }

        public AppSettings()
        {
            IncludeInterface = true;
            IncludeWtf = true;
            SafetyBackup = true;
            KeepLast = 10;
            MinimizeToTray = true;
        }

        public static string AppDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UIVault"); }
        }

        static string FilePath { get { return Path.Combine(AppDir, "settings.json"); } }

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return Json.S.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(AppDir);
                File.WriteAllText(FilePath, Json.Stringify(this));
            }
            catch { }
        }
    }
}
