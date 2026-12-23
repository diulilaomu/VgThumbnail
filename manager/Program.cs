using System;
using System.IO;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("VgThumbnail")]
[assembly: AssemblyDescription("JCD 立体缩略图")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]

namespace VgThumbnail
{
    static class Program
    {
        static int Batch(bool generate, string folder)
        {
            var job = new ThumbnailJob(generate, folder);
            job.Run();
            using (var writer = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)))
                writer.WriteLine(job.Summary);
            return job.Error != null ? 3 : job.Failed == 0 ? 0 : 2;
        }
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 2)
                {
                    switch (args[0])
                    {
                        case "--prepare-folder": return Batch(true, args[1]);
                        case "--clear-folder": return Batch(false, args[1]);
                        case "--shell-probe":
                        case "--refresh":
                        case "--refill":
                        case "--open-factory":
                        case "--probe-default":
                        case "--probe-host":
                        case "--probe-local":
                        case "--control-png":
                            return Diagnostics.ShellProbe(args[1], args[0]);
                    }
                }
                if (args.Length == 1)
                {
                    switch (args[0])
                    {
                        case "--post-install":
                        case "--post-install-quiet":
                            PostInstall.Schedule(args[0] == "--post-install-quiet");
                            return 0;
                        case "--pending":
                        case "--pending-quiet":
                            Application.EnableVisualStyles();
                            Application.SetCompatibleTextRenderingDefault(false);
                            return PostInstall.Pending(null, args[0] == "--pending-quiet");
                        case "--probe-provider": return MachineSupport.Probe(false);
                        case "--probe-cache": return MachineSupport.Probe(true);
                        case "--repair":
                        case "--diagnose":
                        case "--diagnose-full":
                            if (args[0] == "--repair") Integration.Change(true);
                            Diagnostics report = Diagnostics.Run(args[0] == "--diagnose-full");
                            using (var writer = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)))
                                writer.WriteLine(report.Heading + Environment.NewLine + report.Report);
                            return report.Status;
                        case "--install": Integration.Change(true); return 0;
                        case "--disable-registration": Integration.Change(false); return 0;
                        case "--disable":
                            Integration.Change(false);
                            Integration.FinishDisable();
                            return Batch(false, null);
                        case "--uninstall": Integration.Change(false, true); return 0;
                        case "--status": return Integration.Current ? 0 : (Integration.Managed ? 2 : 1);
                    }
                }
                if (args.Length == 3 && args[0] == "--preview")
                {
                    if (!String.Equals(Path.GetExtension(args[2]), ".png", StringComparison.OrdinalIgnoreCase))
                        return 64;
                    using (var image = Payload.Preview(args[1], 256))
                    using (var output = new FileStream(args[2], FileMode.CreateNew, FileAccess.Write))
                        image.Save(output, ImageFormat.Png);
                    return 0;
                }
                if (args.Length > 1 || (args.Length == 1 && args[0].StartsWith("--"))) return 64;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Window(args.Length == 0 ? null : args[0]));
                return 0;
            }
            catch (Exception e)
            {
                if (args.Length == 0)
                    MessageBox.Show(e.Message, "VgThumbnail", MessageBoxButtons.OK, MessageBoxIcon.Error);
                else Console.Error.WriteLine(e.Message);
                return e is UnauthorizedAccessException ? 5 : 3;
            }
        }
    }
}
