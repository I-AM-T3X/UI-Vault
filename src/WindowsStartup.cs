using System;
using Microsoft.Win32;

namespace UIVault
{
    /// <summary>
    /// "Start with Windows" using the current user's Run key (no admin rights needed).
    /// It shows up in Task Manager > Startup apps, where it can also be turned off.
    /// </summary>
    public static class WindowsStartup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string ValueName = "UI Vault";
        public const string StartupArg = "--startup";

        static string CommandFor(string exePath)
        {
            return "\"" + exePath + "\" " + StartupArg;
        }

        public static bool IsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(ValueName) != null;
            }
            catch { return false; }
        }

        public static void Set(bool enabled, string exePath)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (k == null) throw new Exception("Couldn't open the Windows startup list.");
                if (enabled) k.SetValue(ValueName, CommandFor(exePath));
                else k.DeleteValue(ValueName, false);
            }
        }

        /// <summary>If UI Vault was moved, point the startup entry at where it lives now.</summary>
        public static void RepairPath(string exePath)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    var cur = k.GetValue(ValueName) as string;
                    if (cur != null && cur != CommandFor(exePath)) k.SetValue(ValueName, CommandFor(exePath));
                }
            }
            catch { }
        }
    }
}
