using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

namespace VgThumbnail
{
    // The self-test uses a generated JCD. No user document or file path is
    // included in the report. Every Shell request has a new cache identity.
    internal sealed class Diagnostics
    {
        internal int Status;
        internal string Heading;
        internal string Advice;
        internal string Report;
        internal bool IconsOnly;
        internal bool Policy;

        const int EmptyBitmap = unchecked((int)0x8007000D);
        const int TimedOut = unchecked((int)0x800705B4);
        const string ExplorerPolicy = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
        const string ShellPolicy = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";

        static bool Enabled(RegistryKey root, string key, string name)
        {
            using (var k = root.OpenSubKey(key)) return k != null && Equals(k.GetValue(name), 1);
        }
        static bool Restriction(string name)
        {
            return Enabled(Registry.CurrentUser, ExplorerPolicy, name) || Enabled(Registry.LocalMachine, ExplorerPolicy, name);
        }
        static bool Blocked(RegistryKey root)
        {
            using (var k = root.OpenSubKey(ShellPolicy))
                return k != null && k.GetValue(Integration.Id, null, RegistryValueOptions.DoNotExpandEnvironmentNames) != null;
        }

        internal static int ShellProbe(string path, bool refresh)
        {
            // Run in an STA helper so a stalled Shell provider cannot hang
            // the UI, the installer or another Explorer window.
            try
            {
                if (!String.Equals(Path.GetExtension(path), ".jcd", StringComparison.OrdinalIgnoreCase)) return 64;
                if (refresh) VgShellCheck.Refresh(path);
                int width, height;
                byte[] bgra = VgShellCheck.Image(path, 256, false, out width, out height);
                if (refresh) return 0; // Real models may fill the frame or have very thin lines.
                int visible = 0;
                for (int i = 3; i < bgra.Length; i += 4)
                    if (bgra[i] > 40) visible++;
                return (visible > width * height / 40 && visible < width * height * 9 / 10) ? 0 : EmptyBitmap;
            }
            catch (Exception ex) { return ex.GetBaseException().HResult; }
        }

        static int CheckWindows(byte[] sample)
        {
            string path = Path.Combine(Path.GetTempPath(), "VgThumbnail-" + Guid.NewGuid().ToString("N") + ".jcd");
            bool created = false;
            try
            {
                using (var temp = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    temp.Write(sample, 0, sample.Length);
                }
                return Request(path, false);
            }
            finally
            {
                if (created) try { File.Delete(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // Bound both a test of a new synthetic file and a user-requested
        // refresh of an existing JCD, including slow network files.
        internal static int Request(string path, bool refresh)
        {
            if (path.IndexOf('"') != -1) return 64;
            var args = (refresh ? "--refresh" : "--shell-probe") + " \"" + Path.GetFullPath(path) + "\"";
            var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden
            };
            using (var worker = Process.Start(start))
            {
                if (worker.WaitForExit(12000)) return worker.ExitCode;
                try { worker.Kill(); worker.WaitForExit(1000); } catch (InvalidOperationException) { }
                return TimedOut;
            }
        }

        static string WindowsBuild()
        {
            using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                return k == null ? "?" : Convert.ToString(k.GetValue("CurrentBuildNumber", "?"));
        }

        static string Code(int hr) { return "0x" + unchecked((uint)hr).ToString("X8"); }
        static string Yes(bool value) { return value ? "正常" : "缺失或不匹配"; }

        internal static Diagnostics Run()
        {
            var result = new Diagnostics();
            var text = new StringBuilder();
            text.Append("VgThumbnail ").Append(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            try
            {
                text.Append("  ·  Windows ").Append(WindowsBuild()).AppendLine("  ·  x64");
                bool registered = Integration.Current;
                bool blocked = Blocked(Registry.CurrentUser) || Blocked(Registry.LocalMachine);
                result.IconsOnly = Integration.IconsOnly;
                result.Policy = blocked || Restriction("DisableThumbnails");
                bool network = Restriction("DisableThumbnailsOnNetworkFolders");
                text.AppendLine("当前用户注册    " + Yes(Integration.Managed));
                text.AppendLine("组件路径          " + Yes(Integration.ServerReady));
                text.AppendLine("JCD 缩略图关联  " + Yes(Integration.DirectBinding));
                text.AppendLine("系统备用关联    " + Yes(Integration.AlternateBinding));
                text.AppendLine("文件夹设置       " + (result.IconsOnly ? "仅显示图标" : "允许缩略图"));
                text.AppendLine("系统策略          " + (blocked ? "已阻止扩展" : result.Policy ? "禁用缩略图" : network ? "禁用共享盘缩略图" : "未发现禁用项"));
                var bytes = Fixture();
                int direct = 0;
                try
                {
                    using (var image = Payload.RenderBytes(bytes, 256))
                        if (image.Width != 256 || image.Height != 256) direct = EmptyBitmap;
                }
                catch (Exception e) { direct = e.GetBaseException().HResult; }
                text.AppendLine("示例模型渲染    " + (direct == 0 ? "成功" : "失败  " + Code(direct)));
                int shell;
                try { shell = CheckWindows(bytes); }
                catch (Exception e) { shell = e.GetBaseException().HResult; }
                text.AppendLine("Windows 取图    " + (shell == 0 ? "成功" : "失败  " + Code(shell)));

                if (direct != 0)
                    result.Set(11, "本地渲染组件未能运行", "点击“修复并复检”，还原损坏的组件。若仍失败，请检查安装目录的权限或重新安装。");
                else if (result.Policy)
                    result.Set(12, "系统策略限制缩略图", "请联系电脑管理员检查缩略图和扩展策略。本工具不会更改系统策略。");
                else if (!registered)
                    result.Set(13, "当前用户的注册不完整", "点击“修复并复检”，为当前 Windows 账户重新启用 JCD 缩略图。");
                else if (result.IconsOnly)
                    result.Set(14, "Windows 仅显示图标", "在文件夹选项的“查看”中取消“始终显示图标，从不显示缩略图”，然后刷新文件夹。");
                else if (shell != 0)
                {
                    bool uacOff = !Enabled(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA");
                    text.AppendLine("用户账户控制    " + (uacOff ? "关闭或未知" : "开启"));
                    string tip = uacOff ? "请用普通用户权限打开管理工具和资源管理器。管理员模式可能忽略当前用户的扩展注册。"
                        : shell == TimedOut || shell == unchecked((int)0x8004B201) ? "Windows 取图超时，请稍后重试。"
                        : shell == unchecked((int)0x8004B202) ? "Windows 缩略图宿主不可用，请重新登录后再试。"
                        : shell == unchecked((int)0x8004B206) ? "Windows 阻止了缩略图提取，请联系管理员确认扩展策略。"
                        : "点击“修复并复检”。若仍失败，请复制检测结果，注明 Windows 版本和文件所在位置。";
                    result.Set(15, "本地渲染成功，系统取图失败", tip);
                }
                else result.Set(0, "本地渲染和系统取图正常", network ? "系统策略限制了共享盘缩略图，请在本地文件夹查看。"
                        : "打开“大图标”视图并按 F5。若仍无图，把 JCD 拖入管理窗口，点击“刷新此文件的缩略图”。");
            }
            catch (Exception e)
            {
                text.AppendLine().AppendLine("检测中断  " + Code(e.GetBaseException().HResult));
                result.Set(16, "检测未完成", "请确认当前账户有权读取安装目录及写入临时目录。");
            }
            result.Report = text.AppendLine().Append(result.Advice).ToString();
            return result;
        }

        static byte[] Fixture()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("fixture"))
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }
        }
        void Set(int status, string heading, string advice)
        {
            Status = status;
            Heading = heading;
            Advice = advice;
        }
    }
}
