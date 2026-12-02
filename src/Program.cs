using System;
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

        [STAThread]
        static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, MutexName, out first))
            {
                if (!first)
                {
                    // Already running (probably in the tray): ask that copy to show itself and quit.
                    try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                    return;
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
            }
        }
    }
}
