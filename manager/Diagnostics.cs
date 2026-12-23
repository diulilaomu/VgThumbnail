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

        const int ClassNotRegistered = unchecked((int)0x80040154);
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

        internal static bool Restricted
        {
            get { return Restriction("DisableThumbnails") || Blocked(Registry.CurrentUser) || Blocked(Registry.LocalMachine); }
        }

        internal static bool MayGenerate()
        {
            return Integration.Current && !Integration.HasLegacy && !Restricted &&
                Integration.IsEffectiveProvider() && Payload.Matches();
        }

        // The diagnostic probes use fresh filenames so the result never comes
        // from a previous probe. Never switch off isolation in Explorer.
        internal static int ShellProbe(string path, string operation)
        {
            // Run in an STA helper so a stalled Shell provider cannot hang
            // the UI, the installer or another Explorer window.
            try
            {
                bool png = operation == "--control-png";
                if (!String.Equals(Path.GetExtension(path), png ? ".png" : ".jcd", StringComparison.OrdinalIgnoreCase)) return 64;
                if (operation == "--open-factory") return VgShellCheck.OpenFactory(path);
                if (operation == "--refresh" || operation == "--refill") return Fill(path, operation == "--refill");
                bool testCache = operation == "--probe-default" || operation == "--probe-host" || operation == "--probe-local";
                if (testCache)
                {
                    if (!MayGenerate()) return 5;
                    uint mode = operation == "--probe-local" ? VgShellCheck.InWorker :
                        operation == "--probe-host" ? VgShellCheck.SeparateHost : 0;
                    using (var cache = new VgShellCheck.CacheSession())
                    {
                        int hr = cache.Extract(path, 256, VgShellCheck.Force | mode);
                        if (hr != 0) return hr;
                    }
                }
                int width, height;
                byte[] bgra = VgShellCheck.Image(path, 256, testCache, out width, out height);
                if (png) return 0;
                int visible = 0;
                for (int i = 3; i < bgra.Length; i += 4)
                    if (bgra[i] > 40) visible++;
                return (visible > width * height / 40 && visible < width * height * 9 / 10) ? 0 : EmptyBitmap;
            }
            catch (Exception ex) { return ex.GetBaseException().HResult; }
        }

        // Used in a disposable helper, only for the verified VgThumbnail
        // handler. A working cache-only read is required after extraction.
        static int Fill(string path, bool rebuild)
        {
            if (!MayGenerate()) return 5;
            using (var cache = new VgShellCheck.CacheSession())
            {
                // A new host cannot retain the previous version's loaded DLL.
                int hr = cache.Extract(path, 256, VgShellCheck.Force | (rebuild ? VgShellCheck.SeparateHost : 0));
                if (rebuild && hr == unchecked((int)0x80070057)) hr = cache.Extract(path, 256, VgShellCheck.Force);
                if (hr == ClassNotRegistered || hr == unchecked((int)0x8004B202))
                {
                    if (!rebuild) hr = cache.Extract(path, 256, VgShellCheck.Force | VgShellCheck.SeparateHost);
                    if (hr != 0 && hr != unchecked((int)0x8004B206) && hr != unchecked((int)0x80070005))
                        hr = cache.Extract(path, 256, VgShellCheck.Force | VgShellCheck.InWorker);
                }
                if (hr != 0) return hr;
                int w, h;
                VgShellCheck.Image(path, 256, true, out w, out h);
                VgShellCheck.Updated(path);
                return 0;
            }
        }

        static int CheckWindows(byte[] sample, string operation = "--shell-probe")
        {
            string path = Path.Combine(Path.GetTempPath(), "VgThumbnail-" + Guid.NewGuid().ToString("N") + (operation == "--control-png" ? ".png" : ".jcd"));
            bool created = false;
            try
            {
                using (var temp = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    temp.Write(sample, 0, sample.Length);
                }
                return Worker(operation + " \"" + path + "\"");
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
        internal static int Request(string path, bool refresh, bool rebuild = false)
        {
            if (path.IndexOf('"') != -1) return 64;
            var args = (rebuild ? "--refill" : refresh ? "--refresh" : "--shell-probe") + " \"" + Path.GetFullPath(path) + "\"";
            return Worker(args);
        }

        static int Worker(string args)
        {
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

        static string Uac()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Policies\System"))
                {
                    object value = k == null ? null : k.GetValue("EnableLUA");
                    return Equals(value, 1) ? "开启" : Equals(value, 0) ? "关闭" : "未知";
                }
            }
            catch (Exception) { return "未知"; }
        }

        static string Outcome(int hr) { return hr == 0 ? "成功" : "失败  " + Code(hr); }

        internal static Diagnostics Run(bool extended = false)
        {
            var result = new Diagnostics();
            var text = new StringBuilder();
            text.Append("VgThumbnail ").Append(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
            try
            {
                text.Append("  ·  Windows ").Append(WindowsBuild()).AppendLine("  ·  x64");
                bool registered = Integration.Current;
                bool legacy = Integration.HasLegacy;
                text.AppendLine("当前权限          " + (Integration.Administrator ? "管理员" : "普通用户") + "  ·  UAC " + Uac());
                bool blocked = Blocked(Registry.CurrentUser) || Blocked(Registry.LocalMachine);
                result.IconsOnly = Integration.IconsOnly;
                result.Policy = blocked || Restriction("DisableThumbnails");
                bool network = Restriction("DisableThumbnailsOnNetworkFolders");
                text.AppendLine("系统注册          " + Yes(Integration.Managed));
                if (legacy) text.AppendLine("旧版用户注册    已检测到");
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
                text.AppendLine("Windows 取图    " + Outcome(shell));
                int provider = 0, cache = 0;
                if ((shell != 0 || extended) && !result.Policy)
                {
                    cache = Worker("--probe-cache");
                    text.AppendLine("系统缓存 COM   " + Outcome(cache));
                    if (registered && !legacy && direct == 0)
                    {
                        provider = Worker("--probe-provider");
                        text.AppendLine("插件 COM         " + Outcome(provider));
                    }
                }

                if (result.Policy)
                    result.Set(12, "系统策略限制缩略图", "请联系电脑管理员检查缩略图和扩展策略。本工具不会更改系统策略。");
                else if (!registered)
                    result.Set(13, "系统注册不完整", "点击“管理员修复”，为所有用户恢复 JCD 缩略图。如果还没有安装系统版，请运行新版安装包。");
                else if (direct != 0)
                    result.Set(11, "本地渲染组件未能运行", "点击“管理员修复”，还原损坏的组件。若仍失败，请检查安装目录或重新安装。");
                else if (legacy)
                    result.Set(17, "检测到旧版用户注册", "请先卸载当前账户的 0.1.0 或 0.1.1，或点击“清理旧版关联”移除旧版注册。此操作保留系统版和原文件。");
                else if (result.IconsOnly)
                    result.Set(14, "Windows 仅显示图标", "在文件夹选项的“查看”中取消“始终显示图标，从不显示缩略图”，然后刷新文件夹。");
                else if (shell != 0 && (provider != 0 || cache != 0 || shell != ClassNotRegistered))
                    result.ShellError(shell, provider, cache);
                else if (shell == ClassNotRegistered)
                    result.ExamineShell(text, bytes, true);
                else result.Set(0, "本地渲染和系统取图正常", network ? "系统策略限制了共享盘缩略图，请在本地文件夹查看。"
                        : "打开“大图标”视图并按 F5。若仍无图，把 JCD 拖入管理窗口，点击“刷新此文件的缩略图”。");
                if (extended && result.Status == 0) result.ExamineShell(text, bytes, false);
            }
            catch (Exception e)
            {
                text.AppendLine().AppendLine("检测中断  " + Code(e.GetBaseException().HResult));
                result.Set(16, "检测未完成", "请确认当前账户有权读取安装目录及写入临时目录。");
            }
            result.Report = text.AppendLine().Append(result.Advice).ToString();
            return result;
        }

        internal bool CanFill { get { return Status == 21 || Status == 22; } }

        void ExamineShell(StringBuilder text, byte[] sample, bool classify)
        {
            string id;
            int assoc = VgShellCheck.Handler(".jcd", out id);
            bool ours = Integration.IsEffectiveProvider();
            text.AppendLine("实际处理程序    " + (assoc != 0 ? Code(assoc) : ours ? "VgThumbnail" : "被其他注册覆盖"));
            int factory = CheckWindows(sample, "--open-factory");
            int png = CheckWindows(Fixture("demo"), "--control-png");
            text.AppendLine("创建文件图像接口  " + Outcome(factory));
            text.AppendLine("PNG 对照取图    " + Outcome(png));
            if (!ours)
            {
                if (classify) Set(23, "Windows 使用的关联不匹配",
                    "请检查当前账户的 .jcd 缩略图程序和默认应用关联。已保留其他程序的设置。");
                return;
            }
            int standard = CheckWindows(sample, "--probe-default");
            int isolated = CheckWindows(sample, "--probe-host");
            int local = CheckWindows(sample, "--probe-local");
            text.AppendLine("默认宿主取图    " + Outcome(standard));
            text.AppendLine("独立宿主取图    " + Outcome(isolated));
            text.AppendLine("工具进程取图    " + Outcome(local));
            if (classify) ClassifyExtraction(factory, png, standard, isolated, local);
        }

        internal void ClassifyExtraction(int factory, int png, int standard, int isolated, int local)
        {
            if (standard == 0)
                Set(21, "系统取图失败，可预先生成", "Windows 缓存接口可以取图。点击“按文件夹生成”后，回到文件夹按 F5。");
            else if ((standard == ClassNotRegistered || standard == unchecked((int)0x8004B202)) &&
                     (isolated == 0 || (local == 0 && isolated != unchecked((int)0x8004B206) && isolated != unchecked((int)0x80070005))))
                Set(22, "默认宿主失败，兼容取图成功",
                    "可点击“按文件夹生成”预先写入选定目录的 JCD 缩略图。新增或修改模型后可再次生成。");
            else if (factory != 0 || png != 0)
                Set(24, "Windows 图像接口异常", "请联系管理员检查系统图像接口和缩略图宿主。建议同时检查资源管理器里的 PNG 预览。");
            else
                Set(20, "Windows 仍无法提取 JCD 缩略图", "请复制检测结果，包括三种取图测试的错误码，以便核对 Windows 宿主和文件关联。");
        }

        internal void ShellError(int shell, int provider, int cache)
        {
            if (cache != 0)
                Set(18, cache == ClassNotRegistered ? "Windows 缩略图缓存类未注册" : "Windows 缩略图缓存不可用",
                    "请把检测结果交给电脑管理员检查 Windows 缩略图缓存组件。重复注册 JCD 插件无法修复该系统组件。");
            else if (provider == ClassNotRegistered)
                Set(19, "JCD 插件的 COM 类未注册", "请点击“管理员修复”重新注册 x64 系统组件，然后在日常使用的账户中复检。");
            else if (shell == ClassNotRegistered && provider == 0)
                Set(20, "Windows 取图报告类未注册", "插件与缓存均可单独加载。请重新登录后再试，若仍失败请复制检测结果，检查资源管理器的缩略图宿主和文件关联。");
            else
            {
                string tip = shell == TimedOut || shell == unchecked((int)0x8004B201) ? "Windows 取图超时，请稍后重试。"
                    : shell == unchecked((int)0x8004B202) ? "Windows 缩略图宿主不可用，请重新登录后再试。"
                    : shell == unchecked((int)0x8004B206) ? "Windows 阻止了缩略图提取，请联系管理员确认扩展策略。"
                    : "若修复后仍失败，请复制检测结果，注明文件在本地还是共享盘。";
                Set(15, "本地渲染成功，系统取图失败", tip);
            }
        }

        internal bool CanRepair { get { return Status == 11 || Status == 13 || Status == 15 || Status == 19; } }

        static byte[] Fixture(string name = "fixture")
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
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
