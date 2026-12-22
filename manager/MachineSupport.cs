using System;
using System.Runtime.InteropServices;

namespace VgThumbnail
{
    internal static class MachineSupport
    {
        // Query the two classes separately in an STA process. Do not interpret
        // a Windows cache error as permission to install a handler.
        [DllImport("ole32.dll")]
        static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")]
        static extern void CoUninitialize();
        [DllImport("ole32.dll")]
        static extern int CoCreateInstance(ref Guid cls, IntPtr outer, uint context, ref Guid iid, out IntPtr result);

        internal static int Probe(bool cache)
        {
            int hr = CoInitializeEx(IntPtr.Zero, 2);
            if (hr < 0) return hr;
            try
            {
                var cls = new Guid(cache ? "50EF4544-AC9F-4A8E-B21B-8A26180DB13F" : Integration.Id);
                var iid = new Guid(cache ? "F676C15D-596A-4CE2-8234-33996F445DB1" : "E357FCCD-A995-4576-B01F-234630154E96");
                IntPtr ptr;
                hr = CoCreateInstance(ref cls, IntPtr.Zero, 1, ref iid, out ptr);
                if (ptr != IntPtr.Zero) Marshal.Release(ptr);
                return hr;
            }
            finally { CoUninitialize(); }
        }

    }
}
