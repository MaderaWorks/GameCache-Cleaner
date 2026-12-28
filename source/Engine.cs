// GameCache Cleaner - scanning and cleaning engine (no user interface code here).
// MIT License. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace GameCacheCleaner
{
    /// <summary>Why a file was left alone.</summary>
    public enum SkipReason { UsedByWindows, UsedByApp, Protected, FailedSafetyCheck }

    /// <summary>The folders everything hangs off. Passed in so the engine can be tested on fake folders.</summary>
    public class Places
    {
        public string Local, LocalLow, ProgramData;
        public List<string> SteamShaderFolders = new List<string>();

        public static Places FromWindows()
        {
            Places p = new Places();
            p.Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            p.LocalLow = Path.Combine(Path.GetDirectoryName(p.Local), "LocalLow");
            p.ProgramData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            try { p.SteamShaderFolders = Steam.ShaderFolders(); } catch { }
            return p;
        }
    }

    /// <summary>One folder we are allowed to clean, and the rules for it.</summary>
    public class Location
    {
        public string Root;                 // only files under here may ever be deleted
        public string Base;                 // the trusted folder Root lives in
        public bool Recurse = true;
        public string[] Extensions;         // null = any file
        public int MinAgeDays;              // 0 = any age
        public List<string> Exclude = new List<string>();
    }

    public class FileEntry { public string Path; public long Size; public Location Where; }
    public class SkippedFile { public string Path; public SkipReason Reason; public string Detail; }

    public class Category
    {
        public string Name, Purpose;
        public bool OnByDefault;
        public List<Location> Locations = new List<Location>();
        public List<FileEntry> Files = new List<FileEntry>();
        public long Bytes;
        public bool Unreadable;             // a folder existed but Windows would not let us list it
    }

    public class CleanResult
    {
        public int Deleted;
        public long BytesFreed, CacheBefore, CacheAfter, DiskFreeBefore = -1, DiskFreeAfter = -1;
        public bool Stopped;
        public List<SkippedFile> Skipped = new List<SkippedFile>();
        public int Count(SkipReason r) { int n = 0; foreach (SkippedFile s in Skipped) if (s.Reason == r) n++; return n; }
    }

    public static class Engine
    {
        public const int TempMinAgeDays = 7;

        // ---------------------------------------------------------------- what we clean

        public static List<Category> BuildCategories(Places p)
        {
            List<Category> all = new List<Category>();

            Category dx = New("DirectX shader cache", "Shaders saved by Windows for every video card", true);
            Add(dx, p.Local, "D3DSCache");
            Add(dx, p.Local, "Microsoft", "D3DSCache");
            all.Add(dx);

            Category nv = New("NVIDIA shader cache", "Shaders saved by the NVIDIA driver", true);
            foreach (string b in new string[] { p.Local, p.LocalLow })
            {
                Add(nv, b, "NVIDIA", "DXCache");
                Add(nv, b, "NVIDIA", "GLCache");
                Add(nv, b, "NVIDIA", "PerDriverVersion", "DXCache");
                Add(nv, b, "NVIDIA", "PerDriverVersion", "GLCache");
            }
            Add(nv, p.Local, "NVIDIA Corporation", "NV_Cache");
            Add(nv, p.ProgramData, "NVIDIA Corporation", "NV_Cache");
            all.Add(nv);

            Category amd = New("AMD shader cache", "Shaders saved by the AMD Radeon driver", true);
            foreach (string b in new string[] { p.Local, p.LocalLow })
                foreach (string f in new string[] { "DxCache", "DxcCache", "Dx9Cache", "VkCache", "GLCache", "OglCache" })
                    Add(amd, b, "AMD", f);
            all.Add(amd);

            Category intel = New("Intel shader cache", "Shaders saved by the Intel graphics driver", true);
            Add(intel, p.LocalLow, "Intel", "ShaderCache");
            Add(intel, p.Local, "Intel", "ShaderCache");
            all.Add(intel);

            Category gt = New("Graphics temp files", "DirectX and driver leftovers in the temp folder", true);
            Add(gt, p.Local, "Temp", "NVIDIA Corporation", "NV_Cache");
            Add(gt, p.Local, "Temp", "DXCache");
            Add(gt, p.Local, "Temp", "D3DSCache");
            all.Add(gt);

            Category tmp = New("Windows temp files", "Your temp files older than " + TempMinAgeDays + " days", true);
            Location t = Add(tmp, p.Local, "Temp");
            t.MinAgeDays = TempMinAgeDays;
            foreach (Location g in gt.Locations) t.Exclude.Add(g.Root);
            all.Add(tmp);

            Category games = New("Game shader caches", "Steam and Unreal Engine games. They rebuild on next launch", false);
            foreach (string s in p.SteamShaderFolders)
            {
                Location l = new Location();
                l.Root = Full(s);
                l.Base = Path.GetDirectoryName(l.Root);
                games.Locations.Add(l);
            }
            foreach (string saved in UnrealSavedFolders(p.Local))
            {
                Location l = new Location();
                l.Root = saved; l.Base = Full(p.Local); l.Recurse = false;
                l.Extensions = new string[] { ".upipelinecache", ".ushaderprecache" };   // never saves or settings
                games.Locations.Add(l);
            }
            all.Add(games);
            return all;
        }

        static Category New(string name, string purpose, bool on)
        { Category c = new Category(); c.Name = name; c.Purpose = purpose; c.OnByDefault = on; return c; }

        static Location Add(Category c, string trusted, params string[] parts)
        {
            Location l = new Location();
            l.Base = Full(trusted);
            string r = l.Base;
            foreach (string s in parts) r = Path.Combine(r, s);
            l.Root = r;
            c.Locations.Add(l);
            return l;
        }

        static List<string> UnrealSavedFolders(string local)
        {
            List<string> found = new List<string>();
            try
            {
                foreach (string d in Directory.GetDirectories(local))
                {
                    string s = Path.Combine(d, "Saved");
                    try { if (Directory.Exists(s)) found.Add(Full(s)); } catch { }
                }
            }
            catch { }
            return found;
        }

        // ---------------------------------------------------------------- scanning (never changes anything)

        public static void Scan(Category c)
        {
            c.Files.Clear(); c.Bytes = 0; c.Unreadable = false;
            foreach (Location l in c.Locations)
            {
                bool exists;
                try { exists = Directory.Exists(l.Root); } catch { exists = false; }
                if (!exists || !FolderChainIsReal(l.Root, l.Base)) continue;
                Walk(c, l, l.Root);
            }
        }

        static void Walk(Category c, Location l, string dir)
        {
            FileSystemInfo[] items;
            try { items = new DirectoryInfo(dir).GetFileSystemInfos(); }
            catch (Exception) { c.Unreadable = true; return; }

            foreach (FileSystemInfo i in items)
            {
                try
                {
                    if ((i.Attributes & FileAttributes.ReparsePoint) != 0) continue;   // never follow links
                    DirectoryInfo d = i as DirectoryInfo;
                    if (d != null)
                    {
                        if (l.Recurse && !IsExcluded(l, d.FullName)) Walk(c, l, d.FullName);
                        continue;
                    }
                    FileInfo f = (FileInfo)i;
                    if (!Wanted(l, f)) continue;
                    FileEntry e = new FileEntry();
                    e.Path = f.FullName; e.Size = f.Length; e.Where = l;
                    c.Files.Add(e); c.Bytes += e.Size;
                }
                catch (Exception) { c.Unreadable = true; }
            }
        }

        static bool IsExcluded(Location l, string dir)
        {
            foreach (string x in l.Exclude) if (string.Equals(x, dir, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool Wanted(Location l, FileInfo f)
        {
            if (l.Extensions != null)
            {
                bool ok = false;
                foreach (string x in l.Extensions) if (string.Equals(f.Extension, x, StringComparison.OrdinalIgnoreCase)) ok = true;
                if (!ok) return false;
            }
            if (l.MinAgeDays > 0)
            {
                // Use the newer date: unpacked installers keep old "modified" dates but have a fresh "created" date.
                DateTime newest = f.LastWriteTimeUtc > f.CreationTimeUtc ? f.LastWriteTimeUtc : f.CreationTimeUtc;
                if (newest > DateTime.UtcNow.AddDays(-l.MinAgeDays)) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- cleaning

        public static CleanResult Clean(List<Category> chosen, Action<int, int> progress, Func<bool> stop)
        {
            CleanResult r = new CleanResult();
            List<FileEntry> work = new List<FileEntry>();
            foreach (Category c in chosen) { work.AddRange(c.Files); r.CacheBefore += c.Bytes; }
            string drive = work.Count > 0 ? Path.GetPathRoot(work[0].Path) : null;
            r.DiskFreeBefore = FreeSpace(drive);

            Dictionary<string, bool> safeFolders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, Location> touched = new Dictionary<string, Location>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < work.Count; i++)
            {
                if (stop != null && stop()) { r.Stopped = true; break; }
                DeleteOne(work[i], r, safeFolders, touched);
                if (progress != null && (i % 25 == 0 || i == work.Count - 1)) progress(i + 1, work.Count);
            }
            RemoveEmptiedFolders(touched);

            foreach (Category c in chosen) { Scan(c); r.CacheAfter += c.Bytes; }
            r.DiskFreeAfter = FreeSpace(drive);
            return r;
        }

        static void DeleteOne(FileEntry e, CleanResult r, Dictionary<string, bool> safe, Dictionary<string, Location> touched)
        {
            try
            {
                // Everything is checked again right before deleting. The scan may be minutes old.
                string full = Full(e.Path), dir = Path.GetDirectoryName(full);
                bool ok;
                if (!safe.TryGetValue(dir, out ok))
                {
                    ok = IsInside(dir, e.Where.Root) && FolderChainIsReal(dir, e.Where.Base);
                    safe[dir] = ok;
                }
                FileInfo f = new FileInfo(full);
                if (!f.Exists) return;                                    // already gone, nothing to report
                FileAttributes a = f.Attributes;
                if (!ok || (a & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.ReadOnly)) != 0 || !Wanted(e.Where, f))
                { Skip(r, full, SkipReason.FailedSafetyCheck, "Did not pass the last check before deleting"); return; }

                long size = f.Length;
                File.Delete(full);
                r.Deleted++; r.BytesFreed += size;
                touched[dir] = e.Where;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (UnauthorizedAccessException) { Skip(r, e.Path, SkipReason.Protected, "Windows did not allow access"); }
            catch (IOException x)
            {
                int code = System.Runtime.InteropServices.Marshal.GetHRForException(x) & 0xFFFF;
                if (code == 32 || code == 33 || code == 1224)              // sharing / lock violation, mapped file
                {
                    string who; bool windows;
                    // Asking Windows who holds a file is slow, so only do it for the first 100.
                    bool known = r.Skipped.Count < 100 & FileLocks.WhoHas(e.Path, out who, out windows);
                    if (!known) { who = null; windows = false; }
                    Skip(r, e.Path, windows ? SkipReason.UsedByWindows : SkipReason.UsedByApp, who == null ? "In use" : "In use by " + who);
                }
                else Skip(r, e.Path, SkipReason.Protected, x.Message);
            }
            catch (Exception x) { Skip(r, e.Path, SkipReason.FailedSafetyCheck, x.Message); }
        }

        static void Skip(CleanResult r, string path, SkipReason why, string detail)
        { SkippedFile s = new SkippedFile(); s.Path = path; s.Reason = why; s.Detail = detail; r.Skipped.Add(s); }

        /// <summary>Removes folders we just emptied. Never the cache folder itself, never a folder with anything in it.</summary>
        static void RemoveEmptiedFolders(Dictionary<string, Location> touched)
        {
            foreach (KeyValuePair<string, Location> t in touched)
            {
                string d = t.Key;
                try
                {
                    while (IsInside(d, t.Value.Root) && !Same(d, t.Value.Root))
                    {
                        if (Directory.GetFileSystemEntries(d).Length > 0) break;
                        Directory.Delete(d, false);
                        d = Path.GetDirectoryName(d);
                    }
                }
                catch (Exception) { }
            }
        }

        // ---------------------------------------------------------------- safety checks

        static string Full(string p) { return Path.GetFullPath(p).TrimEnd(Path.DirectorySeparatorChar); }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        public static bool IsInside(string path, string root)
        {
            string p = Full(path), r = Full(root);
            if (r.Length < 4) return false;                                // never accept a whole drive
            return Same(p, r) || p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>True when no folder from the trusted base down to dir is a link pointing somewhere else.</summary>
        static bool FolderChainIsReal(string dir, string trusted)
        {
            try
            {
                string d = Full(dir), b = Full(trusted);
                if (!IsInside(d, b)) return false;
                while (!Same(d, b))
                {
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) return false;
                    d = Path.GetDirectoryName(d);
                }
                return true;
            }
            catch (Exception) { return false; }
        }

        static long FreeSpace(string drive)
        { try { return drive == null ? -1 : new DriveInfo(drive).AvailableFreeSpace; } catch { return -1; } }

        public static string Size(long b)
        {
            if (b < 1024) return b + " B";
            double v = b; string[] u = { "B", "KB", "MB", "GB", "TB" }; int i = 0;
            while (v >= 1024 && i < 4) { v /= 1024; i++; }
            return v.ToString(i >= 3 ? "0.00" : i == 2 ? "0.0" : "0") + " " + u[i];
        }
    }

    /// <summary>Finds the shader cache folder in each Steam library.</summary>
    public static class Steam
    {
        public static List<string> ShaderFolders()
        {
            object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
            return v == null ? new List<string>() : FromSteamPath(v.ToString());
        }

        public static List<string> FromSteamPath(string steam)
        {
            List<string> libs = new List<string>(), found = new List<string>();
            libs.Add(steam);
            string vdf = Path.Combine(Path.Combine(steam, "steamapps"), "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libs.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
            foreach (string l in libs)
            {
                try
                {
                    string s = Path.GetFullPath(Path.Combine(Path.Combine(l, "steamapps"), "shadercache"));
                    if (Directory.Exists(s) && !found.Exists(delegate(string x) { return string.Equals(x, s, StringComparison.OrdinalIgnoreCase); })) found.Add(s);
                }
                catch (Exception) { }
            }
            return found;
        }
    }
}
