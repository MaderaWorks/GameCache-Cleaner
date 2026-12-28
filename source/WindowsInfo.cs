// GameCache Cleaner - asks Windows which video cards are fitted and which program is holding a file.
// MIT License. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace GameCacheCleaner
{
    public static class Gpu
    {
        public static List<string> Detect()
        {
            List<string> names = new List<string>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (ManagementBaseObject o in s.Get())
                    {
                        string n = Convert.ToString(o["Name"]).Trim();
                        if (n.Length > 0 && !names.Contains(n)) names.Add(n);
                    }
            }
            catch (Exception) { }
            return names;
        }
    }

    /// <summary>Uses the Windows Restart Manager to name the program that has a file open. It only looks, it never closes anything.</summary>
    public static class FileLocks
    {
        [StructLayout(LayoutKind.Sequential)]
        struct UniqueProcess { public int Id; public System.Runtime.InteropServices.ComTypes.FILETIME Start; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct ProcessInfo
        {
            public UniqueProcess Process;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string AppName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string ServiceName;
            public int Type;                 // 3 = service, 4 = Explorer, 1000 = critical Windows process
            public uint Status, Session;
            [MarshalAs(UnmanagedType.Bool)] public bool Restartable;
        }

        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] static extern int RmStartSession(out uint h, int flags, StringBuilder key);
        [DllImport("rstrtmgr.dll")] static extern int RmEndSession(uint h);
        [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)]
        static extern int RmRegisterResources(uint h, uint nFiles, string[] files, uint nApps, IntPtr apps, uint nServices, string[] services);
        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint h, out uint needed, ref uint count, [In, Out] ProcessInfo[] list, ref uint reasons);

        public static bool WhoHas(string path, out string who, out bool windows)
        {
            who = null; windows = false;
            uint h = 0; bool open = false;
            try
            {
                StringBuilder key = new StringBuilder(64);
                if (RmStartSession(out h, 0, key) != 0) return false;
                open = true;
                if (RmRegisterResources(h, 1, new string[] { path }, 0, IntPtr.Zero, 0, null) != 0) return false;
                uint needed, count = 8, why = 0;
                ProcessInfo[] list = new ProcessInfo[8];
                if (RmGetList(h, out needed, ref count, list, ref why) != 0 || count == 0) return false;
                who = list[0].AppName;
                windows = list[0].Type == 3 || list[0].Type == 4 || list[0].Type == 1000;
                return !string.IsNullOrEmpty(who);
            }
            catch (Exception) { return false; }
            finally { if (open) try { RmEndSession(h); } catch (Exception) { } }
        }
    }
}
