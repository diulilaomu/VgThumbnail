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
        internal static readonly string Folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime");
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

        internal static void Extract()
        {
            Directory.CreateDirectory(Folder);
            if (!File.Exists(Library))
            {
                var temp = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    File.WriteAllBytes(temp, Image);
                    try { File.Move(temp, Library); }
                    catch (IOException) { if (!File.Exists(Library)) throw; }
                }
                finally { File.Delete(temp); }
            }
            var file = new FileInfo(Library);
            if (file.Length != Image.Length || Digest(File.ReadAllBytes(Library)) != Digest(Image))
                throw new InvalidDataException("安装文件校验失败，请检查 runtime 目录。");
        }

        internal static void RemoveIfUnused()
        {
            // Only remove this build's own matching file. A loaded DLL can
            // remain locked briefly after Windows has detached the handler.
            try
            {
                if (File.Exists(Library) && new FileInfo(Library).Length == Image.Length &&
                    Digest(File.ReadAllBytes(Library)) == Digest(Image))
                    File.Delete(Library);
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
            Extract();
            var handle = LoadLibraryEx(Library, IntPtr.Zero, 0x800);
            if (handle == IntPtr.Zero) throw new Win32Exception();
            byte[] bgra = new byte[side * side * 4];
            try
            {
                var address = GetProcAddress(handle, "VgPreview");
                if (address == IntPtr.Zero) throw new Win32Exception();
                var render = (Render)Marshal.GetDelegateForFunctionPointer(address, typeof(Render));
                if (render(bytes, (UIntPtr)bytes.Length, (uint)side, bgra, (UIntPtr)bgra.Length) != 0)
                    throw new InvalidDataException("无法生成预览。请检查模型是否可见、文件是否完整或过于复杂。");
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
        const string Id = "{68C3F661-0D2F-4713-9BAC-D5B3972A1D81}";
        const string Suffix = @"\ShellEx\{E357FCCD-A995-4576-B01F-234630154E96}";
        const string Classes = @"Software\Classes\";
        const string Class = Classes + @"CLSID\" + Id;
        const string Server = Class + @"\InprocServer32";
        const string Owner = "VgThumbnail.JCD.v1";
        const string Extension = Classes + ".jcd";
        const string Handler = Extension + Suffix;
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
        internal static bool Active
        {
            get { return Managed && Same(Value(Handler), Id) && File.Exists(Value(Server)); }
        }
        internal static bool Current { get { return Active && Same(Value(Server), Payload.Library); } }
        internal static bool IconsOnly
        {
            get
            {
                using (var key = User.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced"))
                    return key != null && Equals(key.GetValue("IconsOnly"), 1);
            }
        }

        // Back up the per-user value exactly once. Machine defaults are
        // inherited again by removing our overlay, never copied into HKCU.
        static void SaveOriginal()
        {
            string original = Value(Handler);
            using (var k = User.OpenSubKey(Handler))
            {
                if (k != null && k.GetValue("") != null &&
                    (k.GetValueKind("") != RegistryValueKind.String || original == null))
                    throw new InvalidOperationException("原来的缩略图关联格式未知，未修改。");
            }
            if (Exists(Class) || Same(original, Id))
                throw new InvalidOperationException("检测到异常的注册记录，未覆盖。");
            using (var key = User.CreateSubKey(Class))
            {
                if (original != null) key.SetValue("Previous", original);
                if (!Exists(Extension)) key.SetValue("NewExtension", "1");
                if (!Exists(Extension + @"\ShellEx")) key.SetValue("NewShell", "1");
                if (!Exists(Handler)) key.SetValue("NewHandler", "1");
                key.SetValue("", "VgThumbnail JCD 3D");
                key.SetValue("Owner", Owner);
            }
        }

        static void Install()
        {
            Payload.Extract();
            var previousDll = Value(Server);
            bool first = !Managed;
            if (first) SaveOriginal();
            else if (!Same(Value(Handler), Id))
                throw new InvalidOperationException("其他程序已更改缩略图关联。请先卸载本工具，再重新安装。");
            try
            {
                using (var k = User.CreateSubKey(Server))
                {
                    k.SetValue("", Payload.Library);
                    k.SetValue("ThreadingModel", "Apartment");
                }
                using (var k = User.CreateSubKey(Handler)) k.SetValue("", Id);
                if (!Current) throw new IOException("无法确认注册状态。");
            }
            catch
            {
                if (first) Uninstall();
                else if (previousDll != null)
                    using (var k = User.CreateSubKey(Server)) k.SetValue("", previousDll);
                throw;
            }
        }

        static void Uninstall()
        {
            if (!Managed) return;
            if (Same(Value(Handler), Id))
            {
                string previous = Value(Class, "Previous");
                using (var k = User.OpenSubKey(Handler, true))
                {
                    if (previous == null) k.DeleteValue("", false);
                    else k.SetValue("", previous);
                }
            }
            if (Value(Class, "NewHandler") == "1") DeleteEmpty(Handler);
            if (Value(Class, "NewShell") == "1") DeleteEmpty(Extension + @"\ShellEx");
            if (Value(Class, "NewExtension") == "1") DeleteEmpty(Extension);
            using (var k = User.OpenSubKey(Server, true))
            {
                if (k != null) { k.DeleteValue("", false); k.DeleteValue("ThreadingModel", false); }
            }
            DeleteEmpty(Server);
            using (var k = User.OpenSubKey(Class, true))
                foreach (var name in new[]{"", "Previous", "NewExtension", "NewShell", "NewHandler", "Owner"})
                    k.DeleteValue(name, false);
            DeleteEmpty(Class);
            Payload.RemoveIfUnused();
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
