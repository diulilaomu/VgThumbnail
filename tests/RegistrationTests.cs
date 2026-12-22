// Run only against two disposable subkeys created by this test process.
// Neither the real per-user nor the machine-wide file associations are touched.
using System;
using System.IO;
using Microsoft.Win32;
using VgThumbnail;

internal static class RegistrationTests
{
    const string Ext = @"Software\Classes\.jcd";
    const string Suffix = @"\ShellEx\{E357FCCD-A995-4576-B01F-234630154E96}";
    const string Alt = @"Software\Classes\SystemFileAssociations\.jcd" + Suffix;
    const string Key = @"Software\Classes\CLSID\" + Integration.Id;

    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
    static string Get(RegistryKey root, string path)
    {
        using (var k = root.OpenSubKey(path)) return k == null ? null : (string)k.GetValue("");
    }
    static void Set(RegistryKey root, string path, string value)
    {
        using (var k = root.CreateSubKey(path)) k.SetValue("", value);
    }
    static void Verify(RegistryKey user, RegistryKey machine, string dll)
    {
        var old = new Registration(user, "VgThumbnail.JCD.v1", dll);
        var cleanup = new Registration(user, "VgThumbnail.JCD.v1", null);
        var current = new Registration(machine, "VgThumbnail.Machine.v1", dll);
        Set(machine, Ext, "Existing.Document");
        Set(machine, Ext + Suffix, "previous");
        Set(machine, Alt, "backup");
        old.Install();
        Check(old.Current && !current.Managed, "scopes overlap");
        current.Install();
        current.Install();
        Check(current.Current && Get(machine, Key + @"\InprocServer32") == dll, "machine registration");
        cleanup.Uninstall();
        Check(!old.Managed && current.Current, "legacy cleanup affected machine");
        Check(Get(machine, Ext) == "Existing.Document", "default application changed");
        using (var k = machine.OpenSubKey(Alt, true)) k.DeleteValue("");
        Check(!current.Current, "missing registration not detected");
        current.Install();
        Check(current.Current, "repair");
        current.Uninstall();
        Check(Get(machine, Ext + Suffix) == "previous" && Get(machine, Alt) == "backup", "restore");
        current.Install();
        Set(machine, Alt, "later");
        bool denied = false;
        try { current.Install(); }
        catch (InvalidOperationException) { denied = true; }
        Check(denied, "overrode later handler");
        current.Uninstall();
        Check(Get(machine, Alt) == "later" && Get(machine, Ext) == "Existing.Document", "overrode later handler on removal");

        int missing = unchecked((int)0x80040154);
        var d = new Diagnostics();
        d.ShellError(missing, missing, 0);
        Check(d.Status == 19 && d.CanRepair, "incorrect handler diagnosis");
        d.ShellError(missing, 0, missing);
        Check(d.Status == 18 && !d.CanRepair, "incorrect cache diagnosis");
        d.ShellError(missing, 0, 0);
        Check(d.Status == 20 && !d.CanRepair, "incorrect host diagnosis");
    }
    public static void Main(string[] args)
    {
        string name = @"Software\VgThumbnail-Test-" + Guid.NewGuid().ToString("N");
        using (var root = Registry.CurrentUser.CreateSubKey(name))
        {
            try
            {
                using (var user = root.CreateSubKey("test-user"))
                using (var machine = root.CreateSubKey("test-machine"))
                    Verify(user, machine, Path.GetFullPath(args[0]));
            }
            finally
            {
                root.DeleteSubKeyTree("test-user", false);
                root.DeleteSubKeyTree("test-machine", false);
            }
        }
        Registry.CurrentUser.DeleteSubKey(name);
        Console.WriteLine("PASS: scope isolation, legacy cleanup, repair, restore, handler ownership, COM diagnostics.");
    }
}
