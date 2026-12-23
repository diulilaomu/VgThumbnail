using System;
using System.Runtime.InteropServices;
using System.Text;

// SIIGBF_THUMBNAILONLY rejects an ordinary file icon. Optional
// SIIGBF_INCACHEONLY tests the cached path independently.
public static class VgShellCheck {
    [StructLayout(LayoutKind.Sequential)] struct Size { public int x,y; }
    [ComImport,Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IImage {
        [PreserveSig] int GetImage(Size size,uint flags,out IntPtr bmp);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHCreateItemFromParsingName(string path,IntPtr ctx,ref Guid id,[MarshalAs(UnmanagedType.Interface)] out IImage item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll", EntryPoint="GetObjectW")] static extern int Info(IntPtr h,int size,out Bmp info);
    [StructLayout(LayoutKind.Sequential)] struct Bmp {public int type,width,height,stride;public short planes,bits;public IntPtr data;}
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern int GetDIBits(IntPtr dc, IntPtr h,int start,int count,[Out] byte[] data,int[] info,uint flags);

    // Force extraction for only the file chosen in the preview window. Windows
    // owns the cache and the bitmap. We never delete the user's cache database.
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem {}
    [ComImport, Guid("F676C15D-596A-4CE2-8234-33996F445DB1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IThumbnailCache {
        [PreserveSig] int GetThumbnail(IShellItem item, uint size, uint flags,
            IntPtr bitmap, IntPtr cacheFlags, IntPtr thumbId);
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr ctx, ref Guid id,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [DllImport("shlwapi.dll", CharSet=CharSet.Unicode)]
    static extern int AssocQueryString(uint flags, uint query, string extension, string extra, StringBuilder value, ref uint count);
    [DllImport("shell32.dll", CharSet=CharSet.Unicode)]
    static extern void SHChangeNotify(uint eventId, uint flags, string path, IntPtr other);

    public static int Handler(string extension, out string id) {
        var value = new StringBuilder(128);
        uint count = (uint)value.Capacity;
        int hr = AssocQueryString(0, 16, extension, "{E357FCCD-A995-4576-B01F-234630154E96}", value, ref count);
        id = value.ToString();
        return hr;
    }

    public static int OpenFactory(string path) {
        Guid iid = typeof(IImage).GUID;
        IImage item;
        int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item);
        if (item != null) Marshal.ReleaseComObject(item);
        return hr;
    }
    public static void Updated(string path) { SHChangeNotify(0x2000, 5, path, IntPtr.Zero); }

    public const uint Force = 4;
    public const uint InWorker = 0x100;
    public const uint SeparateHost = 0x400;
    public const int NotCached = unchecked((int)0x80030002);
    public const int NoAssociation = unchecked((int)0x80070483);

    public sealed class CacheSession : IDisposable {
        IThumbnailCache cache;
        public CacheSession() {
            var clsid = new Guid("50EF4544-AC9F-4A8E-B21B-8A26180DB13F");
            cache = (IThumbnailCache)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true));
        }
        public void Dispose() {
            if (cache != null) { Marshal.ReleaseComObject(cache); cache = null; }
        }
        static IShellItem Item(string path) {
            var iid = typeof(IShellItem).GUID;
            IShellItem item;
            Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item));
            return item;
        }
        int Get(IShellItem item, uint size, uint flags) {
            return cache.GetThumbnail(item, size, flags, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        }
        public int Extract(string path, uint size, uint flags) {
            var item = Item(path);
            try { return Get(item, size, flags); }
            finally { Marshal.ReleaseComObject(item); }
        }

        // Call only after unregistering the provider. An extraction failure
        // is expected. It is the subsequent cache-only read that matters.
        public bool Discard(string path) {
            var item = Item(path);
            try {
                bool found = false;
                foreach (uint size in Sizes) {
                    int before = Get(item, size, 1); // WTS_INCACHEONLY
                    if (before == NotCached) continue;
                    Marshal.ThrowExceptionForHR(before);
                    found = true;
                    Get(item, size, Force);
                    int after = Get(item, size, 1);
                    if (after != NotCached) {
                        Marshal.ThrowExceptionForHR(after);
                        throw new InvalidOperationException("Windows 仍返回缓存图像。");
                    }
                }
                if (found) Updated(path); // SHCNE_UPDATEITEM / SHCNF_PATHW
                return found;
            } finally { Marshal.ReleaseComObject(item); }
        }
        static readonly uint[] Sizes = { 16, 32, 48, 96, 256, 768, 1024 };
    }

    public static void Refresh(string path) {
        using (var session = new CacheSession())
            Marshal.ThrowExceptionForHR(session.Extract(path, 256, Force));
    }

    public static byte[] Image(string path,int size,bool cache,out int w,out int h) {
        Guid iid=typeof(IImage).GUID;
        IImage item;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item));
        IntPtr handle=IntPtr.Zero;
        try {
            int hr=item.GetImage(new Size{x=size,y=size},8u | (cache?16u:0u),out handle);
            Marshal.ThrowExceptionForHR(hr);
            Bmp bmp;
            if(Info(handle,Marshal.SizeOf(typeof(Bmp)),out bmp)==0) throw new Exception("No HBITMAP");
            w=bmp.width; h=bmp.height;
            if(w<1||h<1||w>size||h>size) throw new Exception("Unexpected dimensions");
            byte[] bytes=new byte[4*w*h];
            int[] header={40,w,-h,0x200001,0,bytes.Length,0,0,0,0,0};
            var dc=CreateCompatibleDC(IntPtr.Zero);
            try {
                if(GetDIBits(dc,handle,0,h,bytes,header,0)!=h) throw new Exception("DIB read failed");
            } finally { DeleteDC(dc); }
            return bytes;
        } finally {
            if(handle!=IntPtr.Zero) DeleteObject(handle);
            Marshal.ReleaseComObject(item);
        }
    }
}
