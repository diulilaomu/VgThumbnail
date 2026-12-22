using System;
using System.IO;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Reflection;

[assembly: AssemblyTitle("VgThumbnail")]
[assembly: AssemblyDescription("JCD 立体缩略图")]
[assembly: AssemblyVersion("0.1.2.0")]
[assembly: AssemblyFileVersion("0.1.2.0")]

namespace VgThumbnail
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                if (args.Length == 2 && (args[0] == "--shell-probe" || args[0] == "--refresh"))
                    return Diagnostics.ShellProbe(args[1], args[0] == "--refresh");
                if (args.Length == 1)
                {
                    switch (args[0])
                    {
                        case "--probe-provider": return MachineSupport.Probe(false);
                        case "--probe-cache": return MachineSupport.Probe(true);
                        case "--repair":
                        case "--diagnose":
                            if (args[0] == "--repair") Integration.Change(true);
                            Diagnostics report = Diagnostics.Run();
                            using (var writer = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)))
                                writer.WriteLine(report.Heading + Environment.NewLine + report.Report);
                            return report.Status;
                        case "--install": Integration.Change(true); return 0;
                        case "--disable": Integration.Change(false); return 0;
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
