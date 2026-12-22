using System;
using System.Runtime.InteropServices;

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

    public static void Refresh(string path) {
        var iid = typeof(IShellItem).GUID;
        IShellItem item;
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item));
        try {
            var clsid = new Guid("50EF4544-AC9F-4A8E-B21B-8A26180DB13F");
            var cache = (IThumbnailCache)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true));
            try {
                const uint forceExtraction = 4;
                Marshal.ThrowExceptionForHR(cache.GetThumbnail(item, 256, forceExtraction,
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero));
            } finally { Marshal.ReleaseComObject(cache); }
        } finally { Marshal.ReleaseComObject(item); }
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
