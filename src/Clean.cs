using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Redline
{
    static class Disk
    {
        // Lists every file under a folder. Never follows links to other places. Skips what it cannot open.
        public static IEnumerable<FileInfo> Files(string root, CancellationToken ct)
        {
            Stack<DirectoryInfo> todo = new Stack<DirectoryInfo>();
            DirectoryInfo top = new DirectoryInfo(root);
            if (!top.Exists || IsLink(top)) yield break;
            todo.Push(top);
            while (todo.Count > 0)
            {
                ct.ThrowIfCancellationRequested();
                DirectoryInfo d = todo.Pop();
                FileSystemInfo[] kids = Kids(d);
                foreach (FileSystemInfo k in kids)
                {
                    DirectoryInfo sub = k as DirectoryInfo;
                    if (sub != null) { if (!IsLink(sub)) todo.Push(sub); }
                    else yield return (FileInfo)k;
                }
            }
        }

        public static FileSystemInfo[] Kids(DirectoryInfo d)
        {
            try { return d.GetFileSystemInfos(); }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            catch (SecurityException) { }
            return new FileSystemInfo[0];
        }

        public static bool IsLink(FileSystemInfo f)
        {
            try { return (f.Attributes & FileAttributes.ReparsePoint) != 0; }
            catch (IOException) { return true; }
            catch (UnauthorizedAccessException) { return true; }
        }

        public static long Length(FileInfo f)
        {
            try { return f.Length; }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        public static long Size(string root, CancellationToken ct)
        {
            long n = 0;
            foreach (FileInfo f in Files(root, ct)) n += Length(f);
            return n;
        }
    }

    // Deletes one file or empty folder, and only when it really is where we think it is.
    // This app runs as admin. Without this check, a bad program could swap a temp folder for a link in the middle of a clean and get Windows files deleted.
    static class Sure
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint how, uint flags, IntPtr like);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern uint GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder s, uint size, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetFileInformationByHandle(SafeFileHandle h, int kind, ref uint data, uint size);

        static SafeFileHandle Open(string path, uint access)
        {
            // Opens a link itself, never the place it points to.
            SafeFileHandle h = CreateFileW(@"\\?\" + path, access, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
            if (h.IsInvalid) { int e = Marshal.GetLastWin32Error(); h.Dispose(); throw new IOException("Could not open " + path + " (" + e + ")"); }
            return h;
        }

        static string Real(SafeFileHandle h)
        {
            StringBuilder s = new StringBuilder(32768);
            uint n = GetFinalPathNameByHandleW(h, s, 32768, 0);
            if (n == 0 || n >= 32768) throw new IOException("Could not check where a file is.");
            string p = s.ToString();
            return p.StartsWith(@"\\?\") ? p.Substring(4) : p;
        }

        public static bool InPlace(string path)
        {
            using (SafeFileHandle h = Open(path, 0x80)) return Real(h).Equals(path, StringComparison.OrdinalIgnoreCase);
        }

        public static void Delete(string path)
        {
            using (SafeFileHandle h = Open(path, 0x10080))
            {
                if (!Real(h).Equals(path, StringComparison.OrdinalIgnoreCase)) throw new IOException("Not where it should be: " + path);
                uint how = 0x11; // delete, read-only files too
                if (!SetFileInformationByHandle(h, 21, ref how, 4)) throw new IOException("Could not delete " + path + " (" + Marshal.GetLastWin32Error() + ")");
            }
        }
    }

    class CleanTarget
    {
        public string Id, Group, Name, What;
        public bool Tick;                 // ticked by default
        public bool NeedsAdmin;
        public string Special = "";       // recycle, wu
        public int MinAgeHours;           // leave newer files alone
        public string[] CloseFirst = new string[0];
        public string CloseName = "";
        public List<string> Folders = new List<string>();
        public long Bytes;
        public int Files;
    }

    class CleanResult { public long Freed; public int Deleted; public int Skipped; public string Note = ""; }

    static class Cleaner
    {
        // Only folders inside these places can ever be emptied by the Clean page.
        public static bool SafeToEmpty(string folder)
        {
            string p;
            try { p = Path.GetFullPath(folder).TrimEnd('\\'); }
            catch (ArgumentException) { return false; }
            string[] bad = { Paths.Windows, Paths.Profile, Paths.Local, Paths.Roaming, Paths.ProgramData, Path.Combine(Paths.Local, "Packages"), Path.Combine(Paths.Local, "Microsoft"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Environment.SystemDirectory };
            foreach (string b in bad) if (Keep.IsUnder(b, p)) return false;
            if (p.Split('\\').Length < 3) return false;
            string[] personal = { "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music", "OneDrive", "Saved Games" };
            foreach (string s in personal) if (Keep.IsUnder(p, Path.Combine(Paths.Profile, s))) return false;
            return !Keep.Protects(p);
        }

        static string Steam()
        {
            string s = Reg.Sandbox == null ? Reg.Get("HKCU", @"Software\Valve\Steam", "SteamPath") : "none";
            return s.StartsWith("string:") ? s.Substring(7).Replace('/', '\\') : null;
        }

        static List<string> Profiles(string userData, params string[] parts)
        {
            List<string> r = new List<string>();
            if (!Directory.Exists(userData)) return r;
            foreach (string d in Directory.GetDirectories(userData))
            {
                string n = Path.GetFileName(d);
                if (n != "Default" && !n.StartsWith("Profile ")) continue;
                foreach (string p in parts) r.Add(Path.Combine(d, p));
            }
            return r;
        }

        static List<string> F(params string[] p) { return p.ToList(); }

        public static List<CleanTarget> Targets()
        {
            string l = Paths.Local, r = Paths.Roaming, w = Paths.Windows;
            string low = Path.Combine(Paths.Profile, @"AppData\LocalLow");
            string steam = Steam();
            List<CleanTarget> t = new List<CleanTarget>
            {
                new CleanTarget { Id = "usertemp", Group = "WINDOWS", Name = "Your temp files", Tick = true, MinAgeHours = 24, What = "Scraps that apps left behind. Files from the last 24 hours stay.", Folders = F(Path.Combine(l, "Temp")) },
                new CleanTarget { Id = "wintemp", Group = "WINDOWS", Name = "Windows temp files", Tick = true, NeedsAdmin = true, MinAgeHours = 24, What = "Scraps that Windows left behind. Files from the last 24 hours stay.", Folders = F(Path.Combine(w, "Temp")) },
                new CleanTarget { Id = "wu", Group = "WINDOWS", Name = "Old update downloads", Tick = true, NeedsAdmin = true, Special = "wu", What = "Update files Windows already used. It downloads them again if needed.", Folders = F(Path.Combine(w, @"SoftwareDistribution\Download")) },
                new CleanTarget { Id = "do", Group = "WINDOWS", Name = "Shared update files", Tick = true, NeedsAdmin = true, What = "Updates kept to share with other PCs.", Folders = F(Path.Combine(w, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache")) },
                new CleanTarget { Id = "dumps", Group = "WINDOWS", Name = "Crash reports", Tick = true, NeedsAdmin = true, What = "Files saved when something crashed. Keep them if you are fixing a crash.", Folders = F(Path.Combine(w, "Minidump"), Path.Combine(l, "CrashDumps"), Path.Combine(l, @"Microsoft\Windows\WER\ReportArchive"), Path.Combine(l, @"Microsoft\Windows\WER\ReportQueue")) },
                new CleanTarget { Id = "inet", Group = "WINDOWS", Name = "Store and web cache", Tick = true, What = "Saved copies of web pictures and Store pages.", Folders = F(Path.Combine(l, @"Microsoft\Windows\INetCache"), Path.Combine(l, @"Packages\Microsoft.WindowsStore_8wekyb3d8bbwe\LocalCache")) },
                new CleanTarget { Id = "bin", Group = "WINDOWS", Name = "Recycle Bin", Special = "recycle", What = "Empties the bin on every drive. You cannot get these files back." },
                new CleanTarget { Id = "prefetch", Group = "WINDOWS", Name = "Prefetch", NeedsAdmin = true, What = "Windows uses this to open apps faster. Cleaning it makes the next start SLOWER.", Folders = F(Path.Combine(w, "Prefetch")) },

                new CleanTarget { Id = "discord", Group = "APPS", Name = "Discord cache", Tick = true, CloseFirst = new[] { "Discord" }, CloseName = "Discord", What = "Saved pictures and videos. Your chats and login stay.", Folders = F(Path.Combine(r, @"discord\Cache"), Path.Combine(r, @"discord\Code Cache"), Path.Combine(r, @"discord\GPUCache")) },
                new CleanTarget { Id = "chrome", Group = "APPS", Name = "Chrome cache", Tick = true, CloseFirst = new[] { "chrome" }, CloseName = "Chrome", What = "Saved bits of websites. Passwords, tabs and history stay.", Folders = Profiles(Path.Combine(l, @"Google\Chrome\User Data"), "Cache", "Code Cache", "GPUCache") },
                new CleanTarget { Id = "edgec", Group = "APPS", Name = "Edge cache", Tick = true, CloseFirst = new[] { "msedge" }, CloseName = "Edge", What = "Saved bits of websites. Passwords, tabs and history stay.", Folders = Profiles(Path.Combine(l, @"Microsoft\Edge\User Data"), "Cache", "Code Cache", "GPUCache") },
                new CleanTarget { Id = "spotify", Group = "APPS", Name = "Spotify cache", CloseFirst = new[] { "Spotify" }, CloseName = "Spotify", What = "Saved songs you streamed. Downloaded playlists may need to download again.", Folders = F(Path.Combine(l, @"Spotify\Storage"), Path.Combine(l, @"Spotify\Data")) },

                new CleanTarget { Id = "epic", Group = "GAMES", Name = "Epic launcher cache", Tick = true, CloseFirst = new[] { "EpicGamesLauncher" }, CloseName = "Epic", What = "Launcher web files and logs. Your games stay.", Folders = F(Path.Combine(l, @"EpicGamesLauncher\Saved\webcache"), Path.Combine(l, @"EpicGamesLauncher\Saved\webcache_4430"), Path.Combine(l, @"EpicGamesLauncher\Saved\Logs")) },
                new CleanTarget { Id = "roblox", Group = "GAMES", Name = "Roblox logs", Tick = true, What = "Old log files. Roblox itself stays.", Folders = F(Path.Combine(l, @"Roblox\logs")) },
                new CleanTarget { Id = "shaders", Group = "GAMES", Name = "Graphics shader cache", CloseName = "", What = "Games rebuild this. Expect stutter for a while after. Only clean it to fix a graphics bug.",
                    Folders = F(Path.Combine(l, "D3DSCache"), Path.Combine(l, @"NVIDIA\DXCache"), Path.Combine(l, @"NVIDIA\GLCache"), Path.Combine(low, @"NVIDIA\PerDriverVersion\DXCache"), Path.Combine(l, @"AMD\DxCache"), Path.Combine(l, @"AMD\GLCache")) }
            };
            if (steam != null)
            {
                t.Add(new CleanTarget { Id = "steam", Group = "GAMES", Name = "Steam cache", Tick = true, CloseFirst = new[] { "steam" }, CloseName = "Steam", What = "Store pages and logs. Your games and login stay.", Folders = F(Path.Combine(l, @"Steam\htmlcache"), Path.Combine(steam, @"appcache\httpcache"), Path.Combine(steam, "logs")) });
                t.Add(new CleanTarget { Id = "steamdl", Group = "GAMES", Name = "Unfinished Steam downloads", CloseFirst = new[] { "steam" }, CloseName = "Steam", What = "Half-done game downloads. If one is still going, it starts over.", Folders = F(Path.Combine(steam, @"steamapps\downloading"), Path.Combine(steam, @"steamapps\temp")) });
            }
            foreach (CleanTarget x in t) x.Folders = x.Folders.Where(Directory.Exists).ToList();
            return t.Where(x => x.Folders.Count > 0 || x.Special == "recycle").ToList();
        }

        public static bool CanDelete(FileInfo f, CleanTarget t)
        {
            if (Keep.Protects(f.FullName)) return false;
            if (t.MinAgeHours == 0) return true;
            DateTime cut = DateTime.UtcNow.AddHours(-t.MinAgeHours);
            return f.LastWriteTimeUtc < cut && f.CreationTimeUtc < cut;
        }

        public static void Measure(CleanTarget t, CancellationToken ct)
        {
            t.Bytes = 0;
            t.Files = 0;
            if (t.Special == "recycle")
            {
                Native.BinInfo b = new Native.BinInfo();
                b.Size = Marshal.SizeOf(typeof(Native.BinInfo));
                if (Native.SHQueryRecycleBin(null, ref b) == 0) { t.Bytes = b.Bytes; t.Files = (int)Math.Min(b.Items, int.MaxValue); }
                return;
            }
            foreach (string folder in t.Folders)
                foreach (FileInfo f in Disk.Files(folder, ct))
                    if (CanDelete(f, t)) { t.Bytes += Disk.Length(f); t.Files++; }
        }

        public static CleanResult Clean(CleanTarget t, CancellationToken ct)
        {
            CleanResult r = new CleanResult();
            if (t.CloseFirst.Length > 0 && Util.AnyRunning(t.CloseFirst)) { r.Note = "Skipped. Close " + t.CloseName + " first."; return r; }
            if (t.Special == "recycle")
            {
                Measure(t, ct);
                if (t.Files == 0) { r.Note = "Already empty."; return r; }
                int code = Native.SHEmptyRecycleBin(IntPtr.Zero, null, 7);
                long before = t.Bytes;
                Measure(t, ct);
                r.Freed = before - t.Bytes;
                if (code != 0) r.Note = "Windows could not empty all of it.";
                return r;
            }
            bool wasRunning = t.Special == "wu" && Svc.Running("wuauserv");
            string note = "";
            try
            {
                if (wasRunning) Svc.Stop("wuauserv");
                foreach (string folder in t.Folders) Empty(folder, t, r, ct);
            }
            finally
            {
                if (wasRunning) try { Svc.Start("wuauserv"); } catch (InvalidOperationException) { note = " Windows Update did not start again. Restart the PC."; }
            }
            if (r.Skipped > 0) r.Note += (r.Note == "" ? "" : " ") + r.Skipped + " files in use were left alone.";
            r.Note = (r.Note + note).Trim();
            return r;
        }

        // Deletes what is inside a folder. The folder itself stays.
        public static void Empty(string folder, CleanTarget t, CleanResult r, CancellationToken ct)
        {
            if (!SafeToEmpty(folder)) throw new InvalidOperationException("Refused to clean " + folder + ". It is not a safe place.");
            folder = Path.GetFullPath(folder).TrimEnd('\\');
            if (!Sure.InPlace(folder)) { r.Note = "Skipped. The folder is a link to another place."; return; }
            List<DirectoryInfo> dirs = new List<DirectoryInfo>();
            Walk(new DirectoryInfo(folder), dirs);
            foreach (FileInfo f in Disk.Files(folder, ct))
            {
                if (!CanDelete(f, t)) continue;
                long len = Disk.Length(f);
                try
                {
                    Sure.Delete(f.FullName);
                    r.Freed += len;
                    r.Deleted++;
                }
                catch (IOException) { r.Skipped++; }
                catch (UnauthorizedAccessException) { r.Skipped++; }
            }
            // Deepest first. Only empty folders go, and only old ones when there is an age rule.
            foreach (DirectoryInfo d in dirs.OrderByDescending(x => x.FullName.Length))
            {
                if (Keep.Protects(d.FullName) || Keep.HoldsProtected(d.FullName)) continue;
                try
                {
                    if (t.MinAgeHours > 0 && d.CreationTimeUtc > DateTime.UtcNow.AddHours(-t.MinAgeHours)) continue;
                    Sure.Delete(d.FullName);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static void Walk(DirectoryInfo d, List<DirectoryInfo> into)
        {
            if (Disk.IsLink(d)) return;
            foreach (FileSystemInfo k in Disk.Kids(d))
            {
                DirectoryInfo s = k as DirectoryInfo;
                if (s == null || Disk.IsLink(s)) continue;
                into.Add(s);
                Walk(s, into);
            }
        }
    }

    class SpaceRow { public string Name, Path; public long Bytes; public bool Folder; }

    static class Space
    {
        public static List<SpaceRow> Scan(string root, Action<string> progress, CancellationToken ct)
        {
            List<SpaceRow> rows = new List<SpaceRow>();
            long loose = 0;
            foreach (FileSystemInfo k in Disk.Kids(new DirectoryInfo(root)))
            {
                ct.ThrowIfCancellationRequested();
                DirectoryInfo d = k as DirectoryInfo;
                if (d == null)
                {
                    long n = Disk.Length((FileInfo)k);
                    if (n >= 52428800) rows.Add(new SpaceRow { Name = k.Name, Path = k.FullName, Bytes = n });
                    else loose += n;
                    continue;
                }
                if (Disk.IsLink(d) || Settings.Current.Excluded.Any(e => Keep.IsUnder(d.FullName, e))) continue;
                progress("Measuring " + d.Name);
                rows.Add(new SpaceRow { Name = d.Name, Path = d.FullName, Folder = true, Bytes = Disk.Files(d.FullName, ct).Where(f => !Settings.Current.Excluded.Any(e => Keep.IsUnder(f.FullName, e))).Sum(f => Disk.Length(f)) });
            }
            if (loose > 0) rows.Add(new SpaceRow { Name = "(small files here)", Path = root, Bytes = loose });
            return rows.OrderByDescending(x => x.Bytes).ToList();
        }

        // Why a folder or file must not be binned from here, or null when it is fine.
        public static string WhyNot(string path)
        {
            string p = path.TrimEnd('\\');
            if (Keep.Protects(p)) return "It is on your keep list.";
            if (Directory.Exists(p) && Keep.HoldsProtected(p)) return "Something inside it is on your keep list.";
            if (p.Split('\\').Length < 2) return "That is a whole drive.";
            string[] sys = { Paths.Windows, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Paths.ProgramData,
                Path.Combine(Paths.SystemDrive, "Recovery"), Path.Combine(Paths.SystemDrive, "Boot"), Path.Combine(Paths.SystemDrive, "EFI") };
            foreach (string s in sys) if (Keep.IsUnder(p, s)) return "Windows or a program needs it. Use Apps to uninstall programs.";
            string top = p.Substring(p.IndexOf('\\') + 1).Split('\\')[0];
            if (top.StartsWith("$") || top.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)) return "Windows needs it.";
            string file = Path.GetFileName(p).ToLowerInvariant();
            if (file == "pagefile.sys" || file == "swapfile.sys" || file == "hiberfil.sys") return "Windows needs it.";
            string[] mine = { Paths.Profile, Path.GetDirectoryName(Paths.Profile), Paths.Local, Paths.Roaming, Path.GetDirectoryName(Paths.Local), Path.Combine(Paths.Local, "Packages"), Path.Combine(Paths.Local, "Microsoft"), Path.Combine(Paths.Local, "Programs") };
            foreach (string m in mine) if (Keep.IsUnder(m, p)) return "Your whole account lives in there.";
            foreach (string m in new[] { "Desktop", "Documents", "Downloads", "Pictures", "Videos", "Music" })
                if (p.Equals(Path.Combine(Paths.Profile, m), StringComparison.OrdinalIgnoreCase)) return "That is one of your main folders. Open it and pick files.";
            return null;
        }

        public static void Bin(string path)
        {
            string why = WhyNot(path);
            if (why != null) throw new InvalidOperationException(why);
            if (Directory.Exists(path))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(path, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            else
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(path, Microsoft.VisualBasic.FileIO.UIOption.AllDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            Log.Write("Sent to Recycle Bin: " + path);
        }
    }

    class DupGroup { public long Size; public List<string> Paths = new List<string>(); }

    static class Dupes
    {
        // Same size first, then a full check of every byte. No guessing.
        public static List<DupGroup> Find(string root, Action<string> progress, CancellationToken ct)
        {
            Dictionary<long, List<string>> bySize = new Dictionary<long, List<string>>();
            foreach (FileInfo f in Disk.Files(root, ct))
            {
                long n = Disk.Length(f);
                if (n < 262144 || Keep.Protects(f.FullName) || Disk.IsLink(f)) continue;
                List<string> l;
                if (!bySize.TryGetValue(n, out l)) bySize[n] = l = new List<string>();
                l.Add(f.FullName);
            }
            List<DupGroup> r = new List<DupGroup>();
            foreach (KeyValuePair<long, List<string>> g in bySize.Where(x => x.Value.Count > 1).OrderByDescending(x => x.Key))
            {
                Dictionary<string, List<string>> byHash = new Dictionary<string, List<string>>();
                foreach (string p in g.Value)
                {
                    progress("Checking " + Path.GetFileName(p));
                    string h = Hash(p, ct);
                    if (h == null) continue;
                    List<string> l;
                    if (!byHash.TryGetValue(h, out l)) byHash[h] = l = new List<string>();
                    l.Add(p);
                }
                foreach (List<string> same in byHash.Values.Where(x => x.Count > 1)) r.Add(new DupGroup { Size = g.Key, Paths = same });
            }
            return r.OrderByDescending(x => x.Size * (x.Paths.Count - 1)).ToList();
        }

        static string Hash(string path, CancellationToken ct)
        {
            try
            {
                using (FileStream s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] b = new byte[1 << 20];
                    int n;
                    while ((n = s.Read(b, 0, b.Length)) > 0) { ct.ThrowIfCancellationRequested(); sha.TransformBlock(b, 0, n, null, 0); }
                    sha.TransformFinalBlock(b, 0, 0);
                    return BitConverter.ToString(sha.Hash);
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
    }

    class RegIssue
    {
        public string Kind, Title, Why, Hive, Path, Name = "*";
        public bool LookOnly;
    }

    static class RegClean
    {
        const string Un = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        const string Un32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
        const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        const string Run32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string AppP = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
        const string AppP32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\App Paths";

        // Pulls the program path out of a command line. Null when it is not a plain full path.
        public static string Target(string cmd)
        {
            if (string.IsNullOrWhiteSpace(cmd)) return null;
            string c = Environment.ExpandEnvironmentVariables(cmd.Trim());
            string p;
            if (c.StartsWith("\""))
            {
                int e = c.IndexOf('"', 1);
                if (e < 0) return null;
                p = c.Substring(1, e - 1);
            }
            else
            {
                int e = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (e < 0) return null;
                p = c.Substring(0, e + 4);
            }
            if (p.Length < 4 || p[1] != ':' || p[2] != '\\' || p.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0) return null;
            return p;
        }

        // Only says "missing" when the drive itself is plugged in.
        public static bool Gone(string path)
        {
            if (path == null) return false;
            string root = System.IO.Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return false;
            return !File.Exists(path) && !Directory.Exists(path);
        }

        static string S(RegistryKey k, string name) { object v = k.GetValue(name); return v == null ? "" : v.ToString(); }

        public static List<RegIssue> Scan(CancellationToken ct)
        {
            List<RegIssue> r = new List<RegIssue>();
            foreach (string[] h in new[] { new[] { "HKLM", Un }, new[] { "HKLM", Un32 }, new[] { "HKCU", Un } }) Uninstall(h[0], h[1], r, ct);
            foreach (string[] h in new[] { new[] { "HKCU", Run }, new[] { "HKLM", Run }, new[] { "HKLM", Run32 } }) Startup(h[0], h[1], r);
            foreach (string[] h in new[] { new[] { "HKLM", AppP }, new[] { "HKLM", AppP32 }, new[] { "HKCU", AppP } }) AppPaths(h[0], h[1], r, ct);
            FileTypes(r);
            return r;
        }

        static void Uninstall(string hive, string path, List<RegIssue> r, CancellationToken ct)
        {
            using (RegistryKey k = Reg.Open(hive, path, false))
            {
                if (k == null) return;
                foreach (string n in k.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    using (RegistryKey s = k.OpenSubKey(n))
                    {
                        if (s == null || s.SubKeyCount > 0) continue;
                        string name = S(s, "DisplayName"), un = S(s, "UninstallString"), loc = S(s, "InstallLocation").Trim('"', ' ');
                        if (name == "" || S(s, "SystemComponent") == "1" || S(s, "WindowsInstaller") == "1") continue;
                        if (Keep.ProtectsProgram(name)) continue;
                        if (un.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        // Both the uninstaller AND the program folder must be gone.
                        if (!Gone(Target(un))) continue;
                        if (loc != "" && loc.Length > 3 && loc[1] == ':' && !Gone(loc)) continue;
                        r.Add(new RegIssue { Kind = "Dead program entry", Title = name, Why = "The program is gone, but it is still on the installed list.", Hive = hive, Path = path + "\\" + n });
                    }
                }
            }
        }

        static void Startup(string hive, string path, List<RegIssue> r)
        {
            using (RegistryKey k = Reg.Open(hive, path, false))
            {
                if (k == null) return;
                foreach (string n in k.GetValueNames())
                {
                    string t = Target(S(k, n));
                    if (n != "" && Gone(t)) r.Add(new RegIssue { Kind = "Dead startup entry", Title = n, Why = "Windows tries to start this, but the file is gone: " + t, Hive = hive, Path = path, Name = n });
                }
            }
        }

        static void AppPaths(string hive, string path, List<RegIssue> r, CancellationToken ct)
        {
            using (RegistryKey k = Reg.Open(hive, path, false))
            {
                if (k == null) return;
                foreach (string n in k.GetSubKeyNames())
                {
                    ct.ThrowIfCancellationRequested();
                    using (RegistryKey s = k.OpenSubKey(n))
                    {
                        if (s == null) continue;
                        string t = Target(S(s, ""));
                        if (Gone(t)) r.Add(new RegIssue { Kind = "Dead shortcut", Title = n, Why = "Points to a file that is gone: " + t, Hive = hive, Path = path + "\\" + n });
                    }
                }
            }
        }

        static void FileTypes(List<RegIssue> r)
        {
            foreach (string ext in new[] { ".txt", ".pdf", ".png", ".jpg", ".mp4", ".zip", ".html", ".docx", ".xlsx" })
            {
                // What the person picked in Windows wins over the old setting.
                string id = Reg.Get("HKCU", @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\" + ext + @"\UserChoice", "ProgId");
                if (id == "none") id = Reg.Get("HKCR", ext, "");
                if (!id.StartsWith("string:") || id.Length < 8) continue;
                string cmd = Reg.Get("HKCR", id.Substring(7) + @"\shell\open\command", "");
                if (cmd == "none") continue;
                string t = Target(cmd.Substring(cmd.IndexOf(':') + 1));
                if (Gone(t)) r.Add(new RegIssue { Kind = "File type", Title = ext + " files", Why = "Set to open with a program that is gone. Pick a new one in Windows Settings.", LookOnly = true });
            }
        }

        // Backs up first. If the backup fails, nothing is removed.
        public static void Fix(RegIssue i)
        {
            if (i.LookOnly) return;
            string file = RegFile.Backup(i.Hive, i.Path);
            Op op = i.Name == "*"
                ? new Op("regfile", i.Hive + "|" + i.Path + "|*", "removed") { Old = "file:" + file }
                : Op.R(i.Hive, i.Path, i.Name, "none");
            Journal.Apply("Registry: removed " + i.Title, "regclean", new List<Op> { op });
        }
    }
}
