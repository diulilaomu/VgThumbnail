using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace VgThumbnail
{
    // Scan names and attributes only. Never follow junctions, recall cloud
    // placeholders, change document timestamps or open any thumbnail database.
    internal sealed class ThumbnailJob
    {
        readonly string folder;
        internal readonly bool Generate;
        internal bool Rebuild { get { return Generate && folder == null; } }
        internal volatile bool Cancel, Done;
        internal volatile int Folders, Candidates, Changed, Failed, Skipped;
        internal volatile string Error;
        internal volatile int LastError;

        internal ThumbnailJob(bool generate, string directory)
        {
            Generate = generate;
            folder = directory == null ? null : Path.GetFullPath(directory);
        }

        internal string Summary
        {
            get
            {
                string result = "文件夹 " + Folders + "    JCD " + Candidates + "    " +
                    (Generate ? "已生成 " : "已清理 ") + Changed + Environment.NewLine +
                    "跳过 " + Skipped + "    失败 " + Failed;
                if (Failed != 0) result += "    最近错误 0x" + LastError.ToString("X8");
                if (Error != null) result += Environment.NewLine + Error;
                return result;
            }
        }

        static IEnumerable<string> LocalRoots()
        {
            foreach (var drive in DriveInfo.GetDrives())
                if (drive.DriveType == DriveType.Fixed && drive.IsReady) yield return drive.Name;
        }

        internal void Start()
        {
            var worker = new Thread(Run) { IsBackground = true };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        internal static void RequireDisabled()
        {
            string id;
            int hr = VgShellCheck.Handler(".jcd", out id);
            if (Integration.Managed || Integration.HasLegacy || hr == 0)
                throw new InvalidOperationException("仍有 JCD 缩略图程序在使用，已停止清理。请先检查关联。");
            if (hr != VgShellCheck.NoAssociation && hr != unchecked((int)0x80070002))
                throw new InvalidOperationException("无法确认 JCD 关联。错误码 0x" + hr.ToString("X8"));
        }

        internal void Run()
        {
            try
            {
                if (!Generate) RequireDisabled();
                else if (!Diagnostics.MayGenerate())
                    throw new InvalidOperationException("当前组件、缩略图关联或系统策略不允许生成，请先检测。");

                using (var cache = new VgShellCheck.CacheSession())
                {
                    foreach (var root in folder == null ? LocalRoots() : new[] { folder })
                    {
                        if (Cancel) break;
                        foreach (var file in Files(root))
                        {
                            if (Cancel) break;
                            if (Generate != Integration.Managed)
                                throw new InvalidOperationException("缩略图启用状态已改变，本次任务已停止。");
                            Candidates++;
                            try
                            {
                                if (Generate)
                                {
                                    if (Rebuild)
                                    {
                                        int cached = cache.Extract(file, 256, 1);
                                        if (cached == VgShellCheck.NotCached) continue;
                                        Marshal.ThrowExceptionForHR(cached);
                                    }
                                    int hr = Diagnostics.Request(file, true, Rebuild);
                                    // A previously visible file can become empty after filtering.
                                    if (Rebuild && hr == unchecked((int)0x8004B200) &&
                                        cache.Extract(file, 256, 1) == VgShellCheck.NotCached) hr = 0;
                                    if (hr == 0) Changed++;
                                    else { LastError = hr; Failed++; }
                                }
                                else if (cache.Discard(file)) Changed++;
                            }
                            catch (Exception ex) { LastError = ex.GetBaseException().HResult; Failed++; }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Error = ex is InvalidOperationException ? ex.Message : "操作中断 0x" + ex.GetBaseException().HResult.ToString("X8");
            }
            finally { Done = true; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Entry
        {
            internal uint Attributes;
            internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            internal uint SizeHigh, SizeLow, Reserved0, Reserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] internal string ShortName;
        }

        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr FindFirstFileEx(string pattern, int level, out Entry result, int search, IntPtr filter, uint flags);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern bool FindNextFile(IntPtr find, out Entry result);
        [DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr find);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        static extern uint GetFileAttributes(string name);

        const uint DirectoryBit = 0x10;
        const uint SkipAttributes = 0x400 | 0x1000 | 0x40000 | 0x400000; // reparse, offline, recall
        static string Extended(string path)
        {
            if (path.StartsWith(@"\\?\")) return path;
            return path.StartsWith(@"\\") ? @"\\?\UNC\" + path.Substring(2) : @"\\?\" + path;
        }

        internal IEnumerable<string> Files(string root)
        {
            var pending = new Stack<string>();
            pending.Push(root);
            while (!Cancel && pending.Count != 0)
            {
                string dir = pending.Pop();
                string path = Extended(dir);
                uint attr = GetFileAttributes(path);
                if ((attr & (SkipAttributes | DirectoryBit)) != DirectoryBit) { Skipped++; continue; }
                Entry f;
                var h = FindFirstFileEx(path.TrimEnd('\\') + @"\*", 1, out f, 0, IntPtr.Zero, 2);
                if (h == new IntPtr(-1)) { Skipped++; continue; }
                Folders++;
                try
                {
                    do
                    {
                        if (Cancel) yield break;
                        if (f.Name == "." || f.Name == "..") continue;
                        bool directory = (f.Attributes & DirectoryBit) != 0;
                        if (!directory && !f.Name.EndsWith(".jcd", StringComparison.OrdinalIgnoreCase)) continue;
                        if ((f.Attributes & SkipAttributes) != 0) { Skipped++; continue; }
                        if (directory && (String.Equals(f.Name, "$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ||
                            String.Equals(f.Name, "System Volume Information", StringComparison.OrdinalIgnoreCase))) continue;
                        string full = dir.TrimEnd('\\') + @"\" + f.Name;
                        if (directory) pending.Push(full);
                        else yield return full;
                    } while (FindNextFile(h, out f));
                    if (Marshal.GetLastWin32Error() != 18) Skipped++;
                }
                finally { FindClose(h); }
            }
        }
    }
}
