using System;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace VgThumbnail
{
    // Each installation gets a fresh token, including repair installs of the
    // same version. Each account records completion in its own profile.
    internal static class PostInstall
    {
        const string Product = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\VgThumbnailMachine";
        const string Personal = @"Software\VgThumbnail";
        const string Stamp = "RefreshToken";

        internal static void Schedule(bool quiet)
        {
            if (!Integration.Administrator || !Integration.Current) throw new UnauthorizedAccessException();
            string exe = Integration.ProtectedManager();
            using (var key = Registry.LocalMachine.OpenSubKey(Product, true))
                key.SetValue(Stamp, Guid.NewGuid().ToString("N"));
            // Ask the desktop Shell to run the ordinary manager in its own
            // session. The installer must not render documents as the admin
            // who supplied credentials for somebody else's desktop.
            dynamic windows = Activator.CreateInstance(Type.GetTypeFromCLSID(
                new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"), true));
            object location = 0;
            object root = 0;
            int hwnd;
            dynamic desktop = windows.FindWindowSW(ref location, ref root, 8, out hwnd, 1);
            desktop.Document.Application.ShellExecute(exe, quiet ? "--pending-quiet" : "--pending",
                Environment.SystemDirectory, "open", quiet ? 0 : 1);
        }

        internal static int Pending(Form owner, bool quiet)
        {
            if (!Integration.Current || Integration.HasLegacy || Diagnostics.Restricted) return 0;
            string stamp;
            using (var key = Registry.LocalMachine.OpenSubKey(Product))
                stamp = key == null ? null : key.GetValue(Stamp) as string;
            if (String.IsNullOrEmpty(stamp)) return 0;

            using (var mutex = new Mutex(false, @"Local\VgThumbnail-Refresh-" + Integration.Id))
            {
                try { if (!mutex.WaitOne(0)) return 0; }
                catch (AbandonedMutexException) { }
                try
                {
                    using (var old = Registry.CurrentUser.OpenSubKey(Personal))
                        if (old != null && stamp == old.GetValue(Stamp) as string) return 0;
                    var job = new ThumbnailJob(true, null);
                    if (quiet) job.Run(); else JobWindow.RunJob(owner, job);
                    if (job.Error != null) return 3;
                    if (job.Cancel) return 1;
                    using (var k = Registry.CurrentUser.CreateSubKey(Personal))
                    {
                        k.SetValue("Refreshed", job.Changed);
                        k.SetValue("Failed", job.Failed);
                        k.SetValue("Skipped", job.Skipped);
                        k.SetValue(Stamp, stamp);
                    }
                    return job.Failed == 0 ? 0 : 2;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
