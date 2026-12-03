using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UIVault
{
    /// <summary>One account's character order file and WoW's own ".old" copy of it.</summary>
    public class CharacterOrderFix
    {
        public string Account;
        public string CurrentPath;   // character-list-order.txt (may not exist)
        public string OldPath;       // WoW's previous copy
        public DateTime OldDate;
        public bool AlreadySame;     // current already matches the .old copy
    }

    /// <summary>
    /// Small repairs for things WoW itself sometimes gets wrong.
    /// </summary>
    public static class WowFixes
    {
        public const string OrderFile = "character-list-order.txt";
        public const string BeforeFixSuffix = ".uivault-before-fix";
        static readonly string[] OldNames = { "character-list-order.txt.old", "character-list-order.old" };

        /// <summary>
        /// WoW sometimes resets the character select order. It keeps the previous order in a ".old" file
        /// next to character-list-order.txt in each WTF\Account\&lt;account&gt; folder. This finds those.
        /// </summary>
        public static List<CharacterOrderFix> FindCharacterOrderFixes(string gameDir)
        {
            var list = new List<CharacterOrderFix>();
            var accountRoot = Path.Combine(Path.Combine(gameDir ?? "", "WTF"), "Account");
            if (!Directory.Exists(accountRoot)) return list;

            foreach (var acc in Directory.GetDirectories(accountRoot).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                string old = OldNames.Select(n => Path.Combine(acc, n)).Where(File.Exists)
                                     .OrderByDescending(File.GetLastWriteTime).FirstOrDefault();
                if (old == null) continue;

                string current = Path.Combine(acc, OrderFile);
                list.Add(new CharacterOrderFix
                {
                    Account = Path.GetFileName(acc),
                    CurrentPath = current,
                    OldPath = old,
                    OldDate = File.GetLastWriteTime(old),
                    AlreadySame = File.Exists(current) && SameBytes(current, old)
                });
            }
            return list;
        }

        /// <summary>
        /// Puts WoW's ".old" order back as the current order. The current file is kept as
        /// character-list-order.txt.uivault-before-fix so this can be undone. The .old file is left in place.
        /// </summary>
        public static void ApplyCharacterOrderFix(CharacterOrderFix fix)
        {
            if (File.Exists(fix.CurrentPath))
            {
                File.SetAttributes(fix.CurrentPath, FileAttributes.Normal);
                File.Copy(fix.CurrentPath, fix.CurrentPath + BeforeFixSuffix, true);
            }
            File.Copy(fix.OldPath, fix.CurrentPath, true);
            File.SetAttributes(fix.CurrentPath, FileAttributes.Normal);
            File.SetLastWriteTime(fix.CurrentPath, DateTime.Now);
        }

        /// <summary>True if the TradeSkillMaster addon (or its desktop-app helper) is installed for this WoW version.</summary>
        public static bool HasTradeSkillMaster(string gameDir)
        {
            try
            {
                var addons = Path.Combine(Path.Combine(gameDir ?? "", "Interface"), "AddOns");
                return Directory.Exists(Path.Combine(addons, "TradeSkillMaster")) ||
                       Directory.Exists(Path.Combine(addons, "TradeSkillMaster_AppHelper"));
            }
            catch { return false; }
        }

        static bool SameBytes(string a, string b)
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            return File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }
    }
}
