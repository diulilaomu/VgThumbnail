using Microsoft.Win32;
using System;
using System.IO;

namespace VgThumbnail
{
    // The two installation scopes must never share backups or registry handles.
    internal sealed class Registration
    {
        const string Id = Integration.Id;
        const string Suffix = @"\ShellEx\{E357FCCD-A995-4576-B01F-234630154E96}";
        const string Classes = @"Software\Classes\";
        const string Class = Classes + @"CLSID\" + Id;
        const string Server = Class + @"\InprocServer32";
        const string Extension = Classes + ".jcd";
        const string SystemExtension = Classes + @"SystemFileAssociations\.jcd";
        const string Handler = Extension + Suffix;
        const string Fallback = SystemExtension + Suffix;
        readonly RegistryKey Root;
        readonly string Owner;
        readonly string library;

        internal Registration(RegistryKey root, string owner, string installedLibrary)
        {
            Root = root;
            Owner = owner;
            library = installedLibrary;
        }

        string Value(string key, string name = "")
        {
            using (var k = Root.OpenSubKey(key))
                return k == null ? null : k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        }
        static bool Same(string a, string b) { return String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        bool Exists(string path) { using (var k = Root.OpenSubKey(path)) return k != null; }
        void DeleteEmpty(string path)
        {
            using (var k = Root.OpenSubKey(path))
                if (k == null || k.ValueCount != 0 || k.SubKeyCount != 0) return;
            Root.DeleteSubKey(path, false);
        }

        internal bool Managed { get { return Value(Class, "Owner") == Owner; } }
        internal bool DirectBinding { get { return Same(Value(Handler), Id); } }
        internal bool AlternateBinding { get { return Same(Value(Fallback), Id); } }
        internal bool ServerReady
        {
            get { return Same(Value(Server), library) && Same(Value(Server, "ThreadingModel"), "Apartment")
                      && File.Exists(library); }
        }
        internal bool Current { get { return Managed && DirectBinding && AlternateBinding && ServerReady; } }
        // Keep the v0.1.0 backup names for the primary binding. SystemFileAssociations
        // provides an extension-specific fallback when the opening app changes.
        string ReadBinding(string path)
        {
            using (var k = Root.OpenSubKey(path))
            {
                if (k == null || k.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) == null) return null;
                if (k.GetValueKind("") != RegistryValueKind.String)
                    throw new InvalidOperationException("缩略图关联的格式未知，已保留原值。");
                return (string)k.GetValue("");
            }
        }

        void Backup(RegistryKey key, string ext, string prefix, string original)
        {
            if (original != null && !Same(original, Id)) key.SetValue(prefix + "Previous", original);
            if (!Exists(ext)) key.SetValue(prefix + "NewExtension", "1");
            if (!Exists(ext + @"\ShellEx")) key.SetValue(prefix + "NewShell", "1");
            if (!Exists(ext + Suffix)) key.SetValue(prefix + "NewHandler", "1");
        }

        void Restore(string ext, string prefix)
        {
            string path = ext + Suffix;
            if (Same(Value(path), Id)) SetBinding(path, Value(Class, prefix + "Previous"));
            if (Value(Class, prefix + "NewHandler") == "1") DeleteEmpty(path);
            if (Value(Class, prefix + "NewShell") == "1") DeleteEmpty(ext + @"\ShellEx");
            if (Value(Class, prefix + "NewExtension") == "1") DeleteEmpty(ext);
        }

        void SetBinding(string path, string value)
        {
            if (value == null)
            {
                using (var k = Root.OpenSubKey(path, true)) if (k != null) k.DeleteValue("", false);
            }
            else using (var k = Root.CreateSubKey(path)) k.SetValue("", value);
        }

        internal void Install()
        {
            string direct = ReadBinding(Handler), alternate = ReadBinding(Fallback);
            bool first = !Managed;
            bool hasAlternate = Value(Class, "AlternateRecorded") == "1";
            if (first && Exists(Class))
                throw new InvalidOperationException("组件注册信息归属不明，已保留原值。");
            // Repair missing values, but never override a later provider choice.
            if (!first && ((!String.IsNullOrEmpty(direct) && !Same(direct, Id)) ||
                (hasAlternate && !String.IsNullOrEmpty(alternate) && !Same(alternate, Id))))
                throw new InvalidOperationException("其他程序已接管缩略图。已保留原设置，请先核对当前的缩略图处理程序。");
            string previousDll = Value(Server);
            try
            {
                using (var key = Root.CreateSubKey(Class))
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
                using (var k = Root.CreateSubKey(Server))
                {
                    k.SetValue("", library);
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

        internal void Uninstall()
        {
            if (!Managed) return;
            Restore(Extension, "");
            if (Value(Class, "AlternateRecorded") == "1")
            {
                Restore(SystemExtension, "Alt");
                if (Value(Class, "NewSystemRoot") == "1") DeleteEmpty(Classes + "SystemFileAssociations");
            }
            using (var k = Root.OpenSubKey(Server, true))
            {
                if (k != null) { k.DeleteValue("", false); k.DeleteValue("ThreadingModel", false); }
            }
            DeleteEmpty(Server);
            using (var k = Root.OpenSubKey(Class, true))
                foreach (var name in new[]{"", "Previous", "NewExtension", "NewShell", "NewHandler",
                                "AltPrevious", "AltNewExtension", "AltNewShell", "AltNewHandler",
                                "NewSystemRoot", "AlternateRecorded", "Owner"})
                    k.DeleteValue(name, false);
            DeleteEmpty(Class);
        }
    }
}
