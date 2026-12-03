using System;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace UIVault
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        const string MutexName = "UIVault-SingleInstance-7f3c";
        const string ShowEventName = "UIVault-ShowWindow-7f3c";

        public static bool JustUpdated;
        public static bool StartedByWindows;

        [STAThread]
        static void Main(string[] args)
        {
            JustUpdated = args.Any(a => a.Equals("--updated", StringComparison.OrdinalIgnoreCase));
            StartedByWindows = args.Any(a => a.Equals(WindowsStartup.StartupArg, StringComparison.OrdinalIgnoreCase));

            // GitHub requires TLS 1.2+. Older .NET Framework defaults may not include it.
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }

            bool first;
            using (var mutex = new Mutex(true, MutexName, out first))
            {
                if (!first)
                {
                    if (JustUpdated)
                    {
                        // We were started by the old version right before it quit. Wait for it to finish closing.
                        try { first = mutex.WaitOne(15000); }
                        catch (AbandonedMutexException) { first = true; }
                    }
                    if (!first)
                    {
                        // Already running (probably in the tray): ask that copy to show itself and quit.
                        try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                        return;
                    }
                }

                try { if (Environment.OSVersion.Platform == PlatformID.Win32NT) SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                var form = new MainForm();
                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    var listener = new Thread(() =>
                    {
                        while (true)
                        {
                            showEvent.WaitOne();
                            try { form.BeginInvoke(new Action(form.ShowFromTray)); } catch { return; }
                        }
                    }) { IsBackground = true };
                    listener.Start();
                    Application.Run(form);
                }
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }
}
