using Microsoft.Win32;
using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace VgThumbnail
{
    internal static class Payload
    {
        private static readonly byte[] Image = ReadImage();
        internal static readonly string Folder = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "runtime");
        internal static readonly string Library = Path.Combine(Folder, "VgThumbnail-" + Digest(Image) + ".dll");

        static byte[] ReadImage()
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("handler"))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }

        static string Digest(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        internal static bool Matches()
        {
            return File.Exists(Library) && new FileInfo(Library).Length == Image.Length &&
                   Digest(File.ReadAllBytes(Library)) == Digest(Image);
        }

        internal static void Extract(bool repair = false)
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(Library) || (repair && !Matches()))
            {
                var temp = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllBytes(temp, Image);
                    if (repair && File.Exists(Library) && !Matches())
                    {
                        // Only replace this build's exact, content-addressed file.
                        // Retain the old contents in case the user needs them.
                        if ((File.GetAttributes(Library) & FileAttributes.ReparsePoint) != 0)
                            throw new IOException("组件文件是链接，已保留原文件。");
                        File.Replace(temp, Library, temp + ".bak");
                    }
                    else
                    {
                        try { File.Move(temp, Library); }
                        catch (IOException) { if (!File.Exists(Library)) throw; }
                    }
                }
                finally { File.Delete(temp); }
            }
            if (!Matches())
                throw new InvalidDataException("安装文件校验失败，请检查 runtime 目录。");
        }

        internal static void RemoveIfUnused()
        {
            // Only remove this build's own matching file. A loaded DLL can
            // remain locked briefly after Windows has detached the handler.
            try
            {
                if (Matches()) File.Delete(Library);
                if (Directory.Exists(Folder)) Directory.Delete(Folder, false);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string proc);
        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr module);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int Render([In] byte[] bytes, UIntPtr length, uint side, [Out] byte[] pixels, UIntPtr capacity);

        internal static Bitmap Preview(string path, int side)
        {
            if (!String.Equals(Path.GetExtension(path), ".jcd", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请选一个 .jcd 文件。");
            byte[] bytes;
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long length = file.Length;
                if (length < 17 || length > 64 * 1024 * 1024)
                    throw new InvalidDataException("文件不完整或超过 64 MB。");
                bytes = new BinaryReader(file).ReadBytes((int)length);
                if (bytes.Length != length) throw new IOException("文件正在更改，请稍后再试。");
            }
            return RenderBytes(bytes, side);
        }

        internal static Bitmap RenderBytes(byte[] bytes, int side)
        {
            if (!Matches()) throw new InvalidDataException("缩略图组件缺失或损坏，请打开“检测与修复”。");
            var handle = LoadLibraryEx(Library, IntPtr.Zero, 0x800);
            if (handle == IntPtr.Zero) throw new Win32Exception();
            byte[] bgra = new byte[side * side * 4];
            try
            {
                var address = GetProcAddress(handle, "VgPreview");
                if (address == IntPtr.Zero) throw new Win32Exception();
                var render = (Render)Marshal.GetDelegateForFunctionPointer(address, typeof(Render));
                int hr = render(bytes, (UIntPtr)bytes.Length, (uint)side, bgra, (UIntPtr)bgra.Length);
                if (hr != 0)
                {
                    string message;
                    switch (unchecked((uint)hr))
                    {
                        case 0x80070032: message = "文件不是受支持的 JCD 格式。"; break;
                        case 0x8007000D: message = "模型数据不完整，或包含暂不支持的记录。"; break;
                        case 0x800700E8: message = "未找到可显示的几何，请检查文件内容和对象显隐。"; break;
                        case 0x80070718: message = "模型较复杂，本次渲染超过时间或容量上限。"; break;
                        default: message = "预览组件无法生成图像。"; break;
                    }
                    throw new ExternalException(message + "  (0x" + hr.ToString("X8") + ")", hr);
                }
            }
            finally { FreeLibrary(handle); }

            var bitmap = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, side, side), ImageLockMode.WriteOnly, bitmap.PixelFormat);
            try { Marshal.Copy(bgra, 0, data.Scan0, bgra.Length); }
            finally { bitmap.UnlockBits(data); }
            return bitmap;
        }
    }


    internal static class Integration
    {
        internal const string Id = "{68C3F661-0D2F-4713-9BAC-D5B3972A1D81}";
        const string Advanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
        static readonly Registration Machine = new Registration(Registry.LocalMachine, "VgThumbnail.Machine.v1", Payload.Library);
        static readonly Registration OldUser = new Registration(Registry.CurrentUser, "VgThumbnail.JCD.v1", null);

        internal static bool Managed { get { return Machine.Managed; } }
        internal static bool DirectBinding { get { return Machine.DirectBinding; } }
        internal static bool AlternateBinding { get { return Machine.AlternateBinding; } }
        internal static bool ServerReady { get { return Machine.ServerReady; } }
        internal static bool Current { get { return Machine.Current; } }
        internal static bool HasLegacy { get { return OldUser.Managed; } }
        internal static bool Administrator
        {
            get
            {
                using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                    return new System.Security.Principal.WindowsPrincipal(identity)
                        .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
        }

        internal static bool IconsOnly
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Advanced))
                    return key != null && Equals(key.GetValue("IconsOnly"), 1);
            }
        }

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
        static void NotifyChanged() { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }

        internal static void EnableThumbnails()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Advanced, true))
                if (k != null && Equals(k.GetValue("IconsOnly"), 1)) k.SetValue("IconsOnly", 0, RegistryValueKind.DWord);
            NotifyChanged();
        }

        // Run in the affected user's session. Never execute or delete a program
        // referenced by the legacy per-user registry while elevated.
        internal static void ReleaseLegacy()
        {
            if (!Current || !OldUser.Managed) return;
            OldUser.Uninstall();
            NotifyChanged();
        }

        internal static bool IsEffectiveProvider()
        {
            string id;
            if (VgShellCheck.Handler(".jcd", out id) != 0 || !String.Equals(id, Id, StringComparison.OrdinalIgnoreCase)) return false;
            using (var key = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + Id + @"\InprocServer32"))
                return key != null && String.Equals(key.GetValue("") as string, Payload.Library, StringComparison.OrdinalIgnoreCase);
        }

        internal static void FinishDisable()
        {
            // This is the initiating user's session, not a credential provider's account.
            if (Machine.Managed) throw new InvalidOperationException("仍有系统注册，请先停用缩略图。");
            if (OldUser.Managed) OldUser.Uninstall();
            NotifyChanged();
        }

        internal static string ProtectedManager()
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "VgThumbnail");
            string exe = Path.Combine(directory, "VgThumbnail.exe");
            if (!Environment.Is64BitProcess || !String.Equals(Assembly.GetExecutingAssembly().Location, exe, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("请用管理员安装包安装到系统程序目录，然后从开始菜单打开 VgThumbnail。");
            foreach (string path in new[] { directory, exe, Payload.Folder })
                if ((Directory.Exists(path) || File.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("安装路径含有重解析点，已停止系统注册。");
            return exe;
        }

        // A limited UI requests elevation only after confirmation. The elevated
        // child accepts a fixed operation, never a DLL path supplied by the caller.
        internal static void RequestChange(bool enable)
        {
            string exe = ProtectedManager();
            if (Administrator) { Change(enable); return; }
            var start = new System.Diagnostics.ProcessStartInfo(exe, enable ? "--install" : "--disable-registration")
            {
                Verb = "runas", UseShellExecute = true, WorkingDirectory = Environment.SystemDirectory
            };
            try
            {
                using (var p = System.Diagnostics.Process.Start(start))
                {
                    if (p == null) throw new InvalidOperationException("无法启动管理员操作。");
                    p.WaitForExit();
                    if (p.ExitCode != 0)
                        throw new InvalidOperationException("系统注册未完成，请检查管理员权限、安装目录和其他缩略图程序的关联。");
                }
            }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode == 1223) throw new InvalidOperationException("已取消管理员授权。");
                throw;
            }
        }

        internal static void Change(bool install, bool remove = false)
        {
            if (!Administrator) throw new UnauthorizedAccessException("此操作需要管理员权限。");
            ProtectedManager();
            using (var mutex = new Mutex(false, @"Global\VgThumbnail-" + Id))
            {
                try
                {
                    if (!mutex.WaitOne(4000)) throw new IOException("另一项安装操作正在进行。");
                }
                catch (AbandonedMutexException) { }
                try
                {
                    if (install)
                    {
                        Payload.Extract(true);
                        Machine.Install();
                    }
                    else
                    {
                        Machine.Uninstall();
                        if (remove) Payload.RemoveIfUnused();
                    }
                    NotifyChanged();
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
