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

        static bool Matches()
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
            Extract();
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
        const string Suffix = @"\ShellEx\{E357FCCD-A995-4576-B01F-234630154E96}";
        const string Classes = @"Software\Classes\";
        const string Class = Classes + @"CLSID\" + Id;
        const string Server = Class + @"\InprocServer32";
        const string Owner = "VgThumbnail.JCD.v1";
        const string Extension = Classes + ".jcd";
        const string SystemExtension = Classes + @"SystemFileAssociations\.jcd";
        const string Handler = Extension + Suffix;
        const string Fallback = SystemExtension + Suffix;
        static readonly RegistryKey User = Registry.CurrentUser;

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);

        static string Value(string key, string name = "")
        {
            using (var k = User.OpenSubKey(key))
                return k == null ? null : k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
        static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static bool Exists(string path) { using (var k = User.OpenSubKey(path)) return k != null; }
        static void DeleteEmpty(string path)
        {
            using (var k = User.OpenSubKey(path))
                if (k == null || k.ValueCount != 0 || k.SubKeyCount != 0) return;
            User.DeleteSubKey(path, false);
        }

        internal static bool Managed { get { return Value(Class, "Owner") == Owner; } }
        internal static bool DirectBinding { get { return Same(Value(Handler), Id); } }
        internal static bool AlternateBinding { get { return Same(Value(Fallback), Id); } }
        internal static bool ServerReady
        {
            get { return Same(Value(Server), Payload.Library) && Same(Value(Server, "ThreadingModel"), "Apartment")
                      && File.Exists(Payload.Library); }
        }
        internal static bool Current { get { return Managed && DirectBinding && AlternateBinding && ServerReady; } }
        internal static bool IconsOnly
        {
            get
            {
                using (var key = User.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                    return key != null && Equals(key.GetValue("IconsOnly"), 1);
            }
        }

        // Keep the v0.1.0 backup names for the primary binding. SystemFileAssociations
        // provides an extension-specific fallback when the opening app changes.
        static string ReadBinding(string path)
        {
            using (var k = User.OpenSubKey(path))
            {
                if (k == null || k.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null) return null;
                if (k.GetValueKind("") != RegistryValueKind.String)
                    throw new InvalidOperationException("缩略图关联的格式未知，已保留原值。");
                return (string)k.GetValue("");
            }
        }

        static void Backup(RegistryKey key, string ext, string prefix, string original)
        {
            if (original != null && !Same(original, Id)) key.SetValue(prefix + "Previous", original);
            if (!Exists(ext)) key.SetValue(prefix + "NewExtension", "1");
            if (!Exists(ext + @"\ShellEx")) key.SetValue(prefix + "NewShell", "1");
            if (!Exists(ext + Suffix)) key.SetValue(prefix + "NewHandler", "1");
        }

        static void Restore(string ext, string prefix)
        {
            string path = ext + Suffix;
            if (Same(Value(path), Id)) SetBinding(path, Value(Class, prefix + "Previous"));
            if (Value(Class, prefix + "NewHandler") == "1") DeleteEmpty(path);
            if (Value(Class, prefix + "NewShell") == "1") DeleteEmpty(ext + @"\ShellEx");
            if (Value(Class, prefix + "NewExtension") == "1") DeleteEmpty(ext);
        }

        static void SetBinding(string path, string value)
        {
            if (value == null)
            {
                using (var k = User.OpenSubKey(path, true)) if (k != null) k.DeleteValue("", false);
            }
            else using (var k = User.CreateSubKey(path)) k.SetValue("", value);
        }

        static void Install()
        {
            Payload.Extract(true);
            string direct = ReadBinding(Handler), alternate = ReadBinding(Fallback);
            bool first = !Managed;
            bool hasAlternate = Value(Class, "AlternateRecorded") == "1";
            if (first && Exists(Class))
                throw new InvalidOperationException("组件注册信息归属不明，已保留原值。");
            // Repair missing values, but never override a later provider choice.
            if (!first && ((!String.IsNullOrEmpty(direct) && !Same(direct, Id)) ||
                (hasAlternate && !String.IsNullOrEmpty(alternate) && !Same(alternate, Id))))
                throw new InvalidOperationException("其他程序已接管缩略图。已保留它的设置。如需切换，请先停用本工具，再重新启用。");
            string previousDll = Value(Server);
            try
            {
                using (var key = User.CreateSubKey(Class))
                {
                    if (first)
                    {
                        Backup(key, Extension, "", direct);
                        key.SetValue("", "VgThumbnail JCD 3D");
                        key.SetValue("Owner", Owner);
                    }
                    if (!hasAlternate)
                    {
                        Backup(key, SystemExtension, "Alt", alternate);
                        if (!Exists(Classes + "SystemFileAssociations")) key.SetValue("NewSystemRoot", "1");
                        key.SetValue("AlternateRecorded", "1");
                    }
                }
                using (var k = User.CreateSubKey(Server))
                {
                    k.SetValue("", Payload.Library);
                    k.SetValue("ThreadingModel", "Apartment");
                }
                SetBinding(Handler, Id);
                SetBinding(Fallback, Id);
                if (!Current) throw new IOException("无法确认注册状态。");
            }
            catch
            {
                if (first) Uninstall();
                else
                {
                    if (Same(Value(Handler), Id)) SetBinding(Handler, direct);
                    if (Same(Value(Fallback), Id)) SetBinding(Fallback, alternate);
                    if (previousDll != null) SetBinding(Server, previousDll);
                }
                throw;
            }
        }

        static void Uninstall()
        {
            if (!Managed) return;
            Restore(Extension, "");
            if (Value(Class, "AlternateRecorded") == "1")
            {
                Restore(SystemExtension, "Alt");
                if (Value(Class, "NewSystemRoot") == "1") DeleteEmpty(Classes + "SystemFileAssociations");
            }
            using (var k = User.OpenSubKey(Server, true))
            {
                if (k != null) { k.DeleteValue("", false); k.DeleteValue("ThreadingModel", false); }
            }
            DeleteEmpty(Server);
            using (var k = User.OpenSubKey(Class, true))
                foreach (var name in new[]{"", "Previous", "NewExtension", "NewShell", "NewHandler",
                                "AltPrevious", "AltNewExtension", "AltNewShell", "AltNewHandler",
                                "NewSystemRoot", "AlternateRecorded", "Owner"})
                    k.DeleteValue(name, false);
            DeleteEmpty(Class);
            Payload.RemoveIfUnused();
        }

        // Called only after the user confirms the system-wide display effect.
        internal static void EnableThumbnails()
        {
            using (var k = User.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", true))
                if (k != null && Equals(k.GetValue("IconsOnly"), 1)) k.SetValue("IconsOnly", 0, RegistryValueKind.DWord);
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
        }

        internal static void Change(bool install)
        {
            using (var mutex = new Mutex(false, @"Local\VgThumbnail-" + Id))
            {
                try
                {
                    if (!mutex.WaitOne(4000)) throw new IOException("另一项安装操作正在进行。");
                }
                catch (AbandonedMutexException) { }
                try
                {
                    if (install) Install(); else Uninstall();
                    SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
