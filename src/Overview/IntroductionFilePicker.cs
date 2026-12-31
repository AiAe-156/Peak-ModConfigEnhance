#nullable enable
using System;
using System.Runtime.InteropServices;

namespace ModConfigEnhance.Overview;

internal static class IntroductionFilePicker
{
    // OPENFILENAMEW uses pointer-sized handles and lCustData on both x86 and x64.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private sealed class OpenFileName
    {
        public uint lStructSize;
        public IntPtr hwndOwner, hInstance;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpstrFilter = "";
        public IntPtr lpstrCustomFilter;
        public uint nMaxCustFilter, nFilterIndex = 1;
        public IntPtr lpstrFile;
        public uint nMaxFile = 32768;
        public IntPtr lpstrFileTitle;
        public uint nMaxFileTitle;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpstrInitialDir;
        [MarshalAs(UnmanagedType.LPWStr)] public string lpstrTitle = "";
        public uint Flags;
        public ushort nFileOffset, nFileExtension;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpstrDefExt;
        public IntPtr lCustData, lpfnHook;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpTemplateName;
        public IntPtr pvReserved;
        public uint dwReserved, FlagsEx;
    }
    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetOpenFileNameW([In, Out] OpenFileName file);
    [DllImport("comdlg32.dll", ExactSpelling = true)] private static extern uint CommDlgExtendedError();
    [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    // true = dialog was supported (including user cancellation); false = caller should offer path input.
    internal static bool TrySelect(string type, out string? path, string? initialDirectory = null)
    {
        path = null;
        if(Environment.OSVersion.Platform != PlatformID.Win32NT)return false;
        IntPtr buffer=IntPtr.Zero;
        try
        {
            buffer=Marshal.AllocHGlobal(32768*2);Marshal.WriteInt16(buffer,0);
            string filter = "Text (*.txt)\0*.txt\0\0";
            string title = Loc.T("Choose a translation file","选择翻译文件","選擇翻譯檔案");
            var file = new OpenFileName { hwndOwner = GetActiveWindow(), lpstrFile=buffer, lpstrFilter = filter, lpstrTitle = title, lpstrInitialDir = initialDirectory, Flags = 0x00080000 | 0x00000008 | 0x00000800 | 0x00001000 | 0x00000004 };
            if(file.hwndOwner == IntPtr.Zero)file.hwndOwner = GetForegroundWindow();
            file.lStructSize = (uint)Marshal.SizeOf(typeof(OpenFileName));
            if(GetOpenFileNameW(file)){path=Marshal.PtrToStringUni(buffer);return true;}
            return CommDlgExtendedError()==0;
        }
        catch(DllNotFoundException){return false;}
        catch(EntryPointNotFoundException){return false;}
        catch(MarshalDirectiveException){return false;}
        catch(PlatformNotSupportedException){return false;}
        finally{if(buffer!=IntPtr.Zero)Marshal.FreeHGlobal(buffer);}
    }
}
