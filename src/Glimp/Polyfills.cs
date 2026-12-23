// Kleine aanvullingen zodat moderne C# compileert voor .NET Framework 4.8 (dat in Windows zelf zit).
// Alleen compiler-markeringen en eenvoudige hulpfuncties; geen gedrag van buitenaf.
using System;

namespace System.Runtime.CompilerServices
{
    internal static class IsExternalInit { }

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Field | AttributeTargets.Property, Inherited = false)]
    internal sealed class RequiredMemberAttribute : Attribute { }

    [AttributeUsage(AttributeTargets.All, AllowMultiple = true, Inherited = false)]
    internal sealed class CompilerFeatureRequiredAttribute : Attribute
    {
        public CompilerFeatureRequiredAttribute(string featureName) { FeatureName = featureName; }
        public string FeatureName { get; }
        public bool IsOptional { get; init; }
    }
}

namespace System.Diagnostics.CodeAnalysis
{
    [AttributeUsage(AttributeTargets.Constructor, Inherited = false)]
    internal sealed class SetsRequiredMembersAttribute : Attribute { }
}

namespace Glimp
{
    /// <summary>Mappenkiezer in Windows-stijl (IFileOpenDialog met FOS_PICKFOLDERS), zoals in Verkenner.</summary>
    internal static class FolderPicker
    {
        public static string? Pick(System.Windows.Window owner, string title, string initial)
        {
            var dlg = (IFileOpenDialog)new FileOpenDialogRcw();
            try
            {
                dlg.GetOptions(out uint opts);
                dlg.SetOptions(opts | 0x20 /* PICKFOLDERS */ | 0x40 /* FORCEFILESYSTEM */);
                dlg.SetTitle(title);
                if (System.IO.Directory.Exists(initial) &&
                    SHCreateItemFromParsingName(initial, IntPtr.Zero, typeof(IShellItem).GUID, out var item) == 0)
                    dlg.SetFolder(item);
                var hwnd = new System.Windows.Interop.WindowInteropHelper(owner).Handle;
                if (dlg.Show(hwnd) != 0) return null; // geannuleerd
                dlg.GetResult(out var result);
                result.GetDisplayName(0x80058000 /* SIGDN_FILESYSPATH */, out var path);
                return path;
            }
            catch { return null; }
            finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(dlg); }
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPStruct)] Guid riid, out IShellItem item);

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogRcw { }

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("42f85136-db7e-439c-85f1-e4075d135fc8"),
         System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOpenDialog
        {
            [System.Runtime.InteropServices.PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint c, IntPtr specs);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr sink, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint fos);
            void GetOptions(out uint fos);
            void SetDefaultFolder(IShellItem si);
            void SetFolder(IShellItem si);
            void GetFolder(out IShellItem si);
            void GetCurrentSelection(out IShellItem si);
            void SetFileName([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string name);
            void GetFileName([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string name);
            void SetTitle([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem si);
            // (overige methoden niet nodig; ze staan na GetResult in de vtable)
        }

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),
         System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem si);
            void GetDisplayName(uint sigdn, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string name);
        }
    }

    /// <summary>Eigenschap niet opslaan in settings.json.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    internal sealed class JsonIgnoreAttribute : Attribute { }

    internal static class Compat
    {
        public static readonly int ProcessId = System.Diagnostics.Process.GetCurrentProcess().Id;
        public static string ProcessPath => System.Reflection.Assembly.GetEntryAssembly()!.Location;

        public static void Deconstruct<TKey, TValue>(this System.Collections.Generic.KeyValuePair<TKey, TValue> kv, out TKey key, out TValue value)
        {
            key = kv.Key;
            value = kv.Value;
        }

        public static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;
        public static double Clamp(double v, double min, double max) => v < min ? min : v > max ? max : v;
        public static bool IsAsciiDigit(char c) => c >= '0' && c <= '9';
        public static bool IsAsciiLetter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        public static bool IsAsciiLetterOrDigit(char c) => IsAsciiDigit(c) || IsAsciiLetter(c);

        /// <summary>Hoofdletterongevoelig vervangen (string.Replace met StringComparison bestaat niet in .NET Framework).</summary>
        public static string ReplaceIgnoreCase(this string s, string oldValue, string newValue)
        {
            if (string.IsNullOrEmpty(oldValue)) return s;
            var sb = new System.Text.StringBuilder();
            int i = 0;
            while (true)
            {
                int j = s.IndexOf(oldValue, i, StringComparison.OrdinalIgnoreCase);
                if (j < 0) break;
                sb.Append(s, i, j - i).Append(newValue);
                i = j + oldValue.Length;
            }
            return sb.Append(s, i, s.Length - i).ToString();
        }
    }
}
