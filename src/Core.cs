using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Redline
{
    // Where the app keeps its own files. Everything stays in one folder next to the app.
    static class Paths
    {
        public static string App = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        static string data;
        public static string Data
        {
            get
            {
                if (data == null) data = Path.Combine(App, "data");
                Directory.CreateDirectory(data);
                return data;
            }
            set { data = value; }
        }
        public static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public static string Roaming { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        public static string Windows { get { return Environment.GetFolderPath(Environment.SpecialFolder.Windows); } }
        public static string Profile { get { return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } }
        public static string ProgramData { get { return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData); } }
        public static string SystemDrive { get { return Path.GetPathRoot(Windows); } }
        public static string Sys(string exe) { return Path.Combine(Environment.SystemDirectory, exe); }
    }

    static class Log
    {
        static readonly object gate = new object();
        public static string File { get { return Path.Combine(Paths.Data, "actions.log"); } }
        public static void Write(string text)
        {
            lock (gate)
            {
                try { System.IO.File.AppendAllText(File, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + text + Environment.NewLine, Encoding.UTF8); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    class RunResult
    {
        public int Code;
        public string Out = "";
        public bool Ok { get { return Code == 0; } }
    }

    static class Util
    {
        public static bool IsAdmin()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static string Size(long b)
        {
            if (b >= 1073741824L) return (b / 1073741824.0).ToString("N2") + " GB";
            if (b >= 1048576L) return (b / 1048576.0).ToString("N1") + " MB";
            if (b >= 1024L) return (b / 1024.0).ToString("N0") + " KB";
            return b + " B";
        }

        // Runs a Windows tool with no window and returns what it printed.
        public static RunResult Run(string exe, string args, int timeoutMs)
        {
            RunResult r = new RunResult();
            using (Process p = new Process())
            {
                StringBuilder sb = new StringBuilder();
                p.StartInfo = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                    r.Code = -1;
                    r.Out = "Timed out";
                    return r;
                }
                p.WaitForExit();
                r.Code = p.ExitCode;
                lock (sb) r.Out = sb.ToString().Trim();
            }
            return r;
        }

        public static RunResult PowerShell(string script, int timeoutMs)
        {
            string enc = Convert.ToBase64String(Encoding.Unicode.GetBytes("$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" + script));
            return Run(Paths.Sys(@"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile -NonInteractive -OutputFormat Text -EncodedCommand " + enc, timeoutMs);
        }

        // Opens a link, folder or program WITHOUT passing on admin rights.
        public static void OpenAsUser(string target)
        {
            Process.Start(new ProcessStartInfo(Path.Combine(Paths.Windows, "explorer.exe"), "\"" + target + "\"") { UseShellExecute = false });
        }

        public static bool AnyRunning(IEnumerable<string> names)
        {
            foreach (string n in names)
            {
                Process[] ps = Process.GetProcessesByName(n);
                foreach (Process p in ps) p.Dispose();
                if (ps.Length > 0) return true;
            }
            return false;
        }
    }

    // Small JSON store.
    static class Store
    {
        public static T Load<T>(string file) where T : class, new()
        {
            string path = Path.Combine(Paths.Data, file);
            if (!File.Exists(path)) return new T();
            try
            {
                T v = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<T>(Again(() => File.ReadAllText(path, Encoding.UTF8)));
                return v ?? new T();
            }
            catch (ArgumentException) { KeepBad(path); return new T(); }
            catch (InvalidOperationException) { KeepBad(path); return new T(); }
        }

        // A damaged file is kept to one side, never silently thrown away.
        static void KeepBad(string path)
        {
            File.Copy(path, path + ".damaged-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true);
            Log.Write("Damaged file kept: " + path);
        }

        public static void Save(string file, object value)
        {
            string path = Path.Combine(Paths.Data, file);
            string tmp = path + ".tmp";
            string text = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(value);
            Again(() =>
            {
                File.WriteAllText(tmp, text, Encoding.UTF8);
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
                return true;
            });
        }

        // An antivirus or a backup can hold a file for a moment, so try for about a second before giving up.
        static T Again<T>(Func<T> f)
        {
            for (int i = 0; ; i++)
            {
                try { return f(); }
                catch (IOException) { if (i >= 9) throw; }
                System.Threading.Thread.Sleep(100);
            }
        }
    }

    class Settings
    {
        public List<string> Excluded = new List<string>();
        public List<string> Games = new List<string>();
        public string KeepSafeFile = "";
        public bool AutoGameMode;
        public List<string> CloseApps = new List<string>();
        public bool GamePausesSearch = true;
        public bool GamePriority = true;
        public bool FinishSound = true;
        public int Volume = 50; // 0 is silent, 50 is how the sounds were made, 100 is twice that
        public string Motion = ""; // on, off, or empty for what Windows is set to
        [System.Web.Script.Serialization.ScriptIgnore] public bool Moves { get { return Motion == "on" || (Motion != "off" && System.Windows.SystemParameters.ClientAreaAnimation); } }
        public string LastSpeed = "";
        public string LastTrim = "";

        static Settings current;
        public static Settings Current
        {
            get { if (current == null) current = Store.Load<Settings>("settings.json"); return current; }
        }
        public static void Reset() { current = null; }
        public static void Save() { Store.Save("settings.json", Current); }
    }

    // Folders and programs that must never be touched.
    static class Keep
    {
        static List<string> paths;
        static List<string> programs;

        public static string FindFile()
        {
            string set = Settings.Current.KeepSafeFile;
            if (!string.IsNullOrEmpty(set) && File.Exists(set)) return set;
            DirectoryInfo d = new DirectoryInfo(Paths.App);
            for (int i = 0; i < 4 && d != null; i++, d = d.Parent)
            {
                string f = Path.Combine(d.FullName, "KEEP-SAFE.txt");
                if (File.Exists(f)) return f;
            }
            return null;
        }

        public static void Reload()
        {
            List<string> ps = new List<string>();
            List<string> names = new List<string>();
            ps.Add(Paths.App);
            string file = FindFile();
            if (file != null) Parse(File.ReadAllLines(file), ps, names);
            foreach (string e in Settings.Current.Excluded) ps.Add(Clean(e));
            paths = ps.Where(p => p.Length > 2).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            programs = names.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static void Parse(string[] lines, List<string> ps, List<string> names)
        {
            bool inPrograms = false;
            foreach (string raw in lines)
            {
                string l = raw.Trim();
                if (l.Length == 0) continue;
                if (!l.StartsWith("#")) { ps.Add(Clean(l)); continue; }
                string t = l.TrimStart('#').Trim();
                if (t.StartsWith("---")) { inPrograms = t.IndexOf("PROGRAMS TO KEEP", StringComparison.OrdinalIgnoreCase) >= 0; continue; }
                if (!inPrograms) continue;
                int c = t.IndexOf(':');
                if (c >= 0) t = t.Substring(c + 1);
                foreach (string n in t.Split(','))
                {
                    string x = n.Trim();
                    if (x.StartsWith("all ", StringComparison.OrdinalIgnoreCase)) x = x.Substring(4);
                    if (x.Length > 2) names.Add(x);
                }
            }
        }

        static string Clean(string p) { return Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')).TrimEnd('\\'); }

        public static List<string> PathList { get { if (paths == null) Reload(); return paths; } }
        public static List<string> ProgramList { get { if (programs == null) Reload(); return programs; } }

        public static bool IsUnder(string path, string root)
        {
            return path.Equals(root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        // True when the path is on the list, or sits inside something on the list.
        public static bool Protects(string path)
        {
            string p = path.TrimEnd('\\');
            foreach (string k in PathList) if (IsUnder(p, k)) return true;
            return false;
        }

        // True when something on the list sits inside this folder.
        public static bool HoldsProtected(string folder)
        {
            string p = folder.TrimEnd('\\');
            foreach (string k in PathList) if (IsUnder(k, p)) return true;
            return false;
        }

        public static bool ProtectsProgram(string name)
        {
            // A program with the same name as a kept folder is kept too, such as D:\MyGame.
            foreach (string k in PathList) if (name.Equals(Path.GetFileName(k), StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string k in ProgramList)
                if (name.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }
    }

    static class Native
    {
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint action, uint param, int[] data, uint flags);
        [StructLayout(LayoutKind.Sequential)]
        public struct AnimInfo { public uint Size; public int MinAnimate; }
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint action, uint param, ref AnimInfo data, uint flags);

        [DllImport("powrprof.dll")]
        public static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr guid);
        [DllImport("powrprof.dll")]
        public static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
        [DllImport("powrprof.dll")]
        public static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
        [DllImport("powrprof.dll")]
        public static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
        [DllImport("powrprof.dll")]
        public static extern uint PowerReadFriendlyName(IntPtr root, ref Guid scheme, IntPtr sub, IntPtr setting, byte[] buffer, ref uint size);
        [DllImport("kernel32.dll")]
        public static extern IntPtr LocalFree(IntPtr p);

        [StructLayout(LayoutKind.Sequential)]
        public class MemStatus
        {
            public uint Length = 64;
            public uint Load;
            public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExt;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MemStatus m);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("psapi.dll", SetLastError = true)]
        public static extern bool EmptyWorkingSet(IntPtr process);

        [StructLayout(LayoutKind.Sequential)]
        public struct BinInfo { public int Size; public long Bytes; public long Items; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHQueryRecycleBin(string root, ref BinInfo info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);
    }

    // Reads and writes one registry value as plain text, such as "dword:1" or "none".
    static class Reg
    {
        // Tests set this, so every write lands in a throwaway key and never in the real settings.
        public static string Sandbox;

        public static RegistryKey Open(string hive, string path, bool write)
        {
            if (Sandbox != null)
            {
                string p = Sandbox + "\\" + hive + "\\" + path;
                return write ? Registry.CurrentUser.CreateSubKey(p) : Registry.CurrentUser.OpenSubKey(p);
            }
            RegistryHive h = hive == "HKLM" ? RegistryHive.LocalMachine : hive == "HKCR" ? RegistryHive.ClassesRoot : RegistryHive.CurrentUser;
            using (RegistryKey b = RegistryKey.OpenBaseKey(h, RegistryView.Registry64))
                return write ? b.CreateSubKey(path) : b.OpenSubKey(path);
        }

        public static string Get(string hive, string path, string name)
        {
            using (RegistryKey k = Open(hive, path, false))
            {
                if (k == null) return "none";
                object v = k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (v == null) return "none";
                switch (k.GetValueKind(name))
                {
                    case RegistryValueKind.DWord: return "dword:" + unchecked((uint)(int)v);
                    case RegistryValueKind.QWord: return "qword:" + unchecked((ulong)(long)v);
                    case RegistryValueKind.String: return "string:" + v;
                    case RegistryValueKind.ExpandString: return "expand:" + v;
                    case RegistryValueKind.MultiString: return "multi:" + Convert.ToBase64String(Encoding.Unicode.GetBytes(string.Join("\0", (string[])v)));
                    case RegistryValueKind.Binary: return "binary:" + Convert.ToBase64String((byte[])v);
                    default: throw new NotSupportedException("Unknown value type: " + path + "\\" + name);
                }
            }
        }

        public static void Set(string hive, string path, string name, string state)
        {
            if (state == "none")
            {
                using (RegistryKey r = Open(hive, path, false)) if (r == null) return;
                using (RegistryKey k = Open(hive, path, true)) k.DeleteValue(name, false);
                return;
            }
            int c = state.IndexOf(':');
            string type = state.Substring(0, c), data = state.Substring(c + 1);
            using (RegistryKey k = Open(hive, path, true))
            {
                if (type == "dword") k.SetValue(name, unchecked((int)uint.Parse(data)), RegistryValueKind.DWord);
                else if (type == "qword") k.SetValue(name, unchecked((long)ulong.Parse(data)), RegistryValueKind.QWord);
                else if (type == "string") k.SetValue(name, data, RegistryValueKind.String);
                else if (type == "expand") k.SetValue(name, data, RegistryValueKind.ExpandString);
                else if (type == "multi") k.SetValue(name, Encoding.Unicode.GetString(Convert.FromBase64String(data)).Split('\0'), RegistryValueKind.MultiString);
                else if (type == "binary") k.SetValue(name, Convert.FromBase64String(data), RegistryValueKind.Binary);
                else throw new NotSupportedException(type);
            }
        }
    }

    static class Power
    {
        public const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

        public static string Active()
        {
            IntPtr p;
            Check(Native.PowerGetActiveScheme(IntPtr.Zero, out p));
            Guid g = (Guid)Marshal.PtrToStructure(p, typeof(Guid));
            Native.LocalFree(p);
            return g.ToString();
        }

        public static string Name(string scheme)
        {
            Guid g = new Guid(scheme);
            uint size = 1024;
            byte[] b = new byte[size];
            if (Native.PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, b, ref size) != 0) return scheme;
            return Encoding.Unicode.GetString(b, 0, (int)size).TrimEnd('\0');
        }

        public static void Activate(string scheme)
        {
            Guid g = new Guid(scheme);
            Check(Native.PowerSetActiveScheme(IntPtr.Zero, ref g));
        }

        public static string Read(string target)
        {
            string[] t = target.Split('|');
            Guid a = new Guid(t[0]), b = new Guid(t[1]), c = new Guid(t[2]);
            uint v;
            Check(Native.PowerReadACValueIndex(IntPtr.Zero, ref a, ref b, ref c, out v));
            return v.ToString();
        }

        public static void Write(string target, string value)
        {
            string[] t = target.Split('|');
            Guid a = new Guid(t[0]), b = new Guid(t[1]), c = new Guid(t[2]);
            Check(Native.PowerWriteACValueIndex(IntPtr.Zero, ref a, ref b, ref c, uint.Parse(value)));
            if (Active() == a.ToString()) Activate(a.ToString());
        }

        static void Check(uint code)
        {
            if (code != 0) throw new InvalidOperationException("Windows power settings said no (code " + code + ").");
        }
    }

    static class Svc
    {
        const string Root = @"SYSTEM\CurrentControlSet\Services\";

        public static bool Exists(string name)
        {
            using (RegistryKey k = Reg.Open("HKLM", Root + name, false)) return k != null;
        }

        // "auto", "delayed", "manual", "disabled" or "none"
        public static string StartType(string name)
        {
            string s = Reg.Get("HKLM", Root + name, "Start");
            if (s == "dword:2") return Reg.Get("HKLM", Root + name, "DelayedAutostart") == "dword:1" ? "delayed" : "auto";
            if (s == "dword:3") return "manual";
            if (s == "dword:4") return "disabled";
            return "none";
        }

        public static bool Running(string name)
        {
            try { using (ServiceController c = new ServiceController(name)) return c.Status == ServiceControllerStatus.Running; }
            catch (InvalidOperationException) { return false; }
        }

        public static void SetStart(string name, string type)
        {
            string arg = type == "auto" ? "auto" : type == "delayed" ? "delayed-auto" : type == "manual" ? "demand" : "disabled";
            RunResult r = Util.Run(Paths.Sys("sc.exe"), "config \"" + name + "\" start= " + arg, 20000);
            if (!r.Ok) throw new InvalidOperationException("Windows would not change " + name + ". " + r.Out);
            if (type == "disabled") Stop(name);
            else if (type == "auto" || type == "delayed") Start(name);
        }

        public static void Stop(string name)
        {
            using (ServiceController c = new ServiceController(name))
            {
                if (c.Status == ServiceControllerStatus.Stopped) return;
                if (!c.CanStop) return;
                c.Stop();
                WaitFor(c, ServiceControllerStatus.Stopped);
            }
        }

        // The Windows timeout error is a kind nothing else here expects, so it is turned into a plain one.
        static void WaitFor(ServiceController c, ServiceControllerStatus s)
        {
            try { c.WaitForStatus(s, TimeSpan.FromSeconds(20)); }
            catch (System.ServiceProcess.TimeoutException) { throw new InvalidOperationException(c.ServiceName + " did not answer in 20 seconds."); }
        }

        public static void Start(string name)
        {
            using (ServiceController c = new ServiceController(name))
            {
                if (c.Status == ServiceControllerStatus.Running) return;
                c.Start();
                WaitFor(c, ServiceControllerStatus.Running);
            }
        }
    }

    // One small change: what it touches, what it was, what it becomes.
    class Op
    {
        public string Kind;
        public string Target;
        public string Old;
        public string New;

        public Op() { }
        public Op(string kind, string target, string value) { Kind = kind; Target = target; New = value; }
        public static Op R(string hive, string path, string name, string value) { return new Op("reg", hive + "|" + path + "|" + name, value); }
    }

    static class Exec
    {
        const string DxPath = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string DxName = "DirectXUserGlobalSettings";

        public static string Get(string kind, string target)
        {
            string[] t;
            switch (kind)
            {
                case "reg": t = Parts(target); return Reg.Get(t[0], t[1], t[2]);
                case "service": return Svc.StartType(target);
                case "powerplan": return Power.Active();
                case "powerval": return Power.Read(target);
                case "hibernate": return Reg.Get("HKLM", @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled") == "dword:1" ? "1" : "0";
                case "mouse":
                    int[] m = new int[3];
                    if (!Native.SystemParametersInfo(3, 0, m, 0)) throw new InvalidOperationException("Could not read the mouse setting.");
                    return m[0] + "," + m[1] + "," + m[2];
                case "animation":
                    Native.AnimInfo a = new Native.AnimInfo();
                    a.Size = 8;
                    if (!Native.SystemParametersInfo(0x48, 8, ref a, 0)) throw new InvalidOperationException("Could not read the animation setting.");
                    return a.MinAnimate != 0 ? "1" : "0";
                case "dxflag":
                    foreach (string part in DxParts()) if (part.StartsWith(target + "=")) return part.Substring(target.Length + 1);
                    return "none";
                case "regfile":
                    t = Parts(target);
                    if (t[2] != "*") return Reg.Get(t[0], t[1], t[2]) == "none" ? "removed" : "present";
                    using (RegistryKey k = Reg.Open(t[0], t[1], false)) return k == null ? "removed" : "present";
            }
            throw new NotSupportedException(kind);
        }

        // hive|path|name. A name can have its own | in it.
        static string[] Parts(string target) { return target.Split(new[] { '|' }, 3); }

        static List<string> DxParts()
        {
            string s = Reg.Get("HKCU", DxPath, DxName);
            if (!s.StartsWith("string:")) return new List<string>();
            return s.Substring(7).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        public static bool Matches(Op op, string state)
        {
            string now = Get(op.Kind, op.Target);
            if (op.Kind == "regfile" && state.StartsWith("file:")) return now == "present";
            return now == state;
        }

        public static void Set(string kind, string target, string state)
        {
            string[] t;
            switch (kind)
            {
                case "reg": t = Parts(target); Reg.Set(t[0], t[1], t[2], state); return;
                case "service": Svc.SetStart(target, state); return;
                case "powerplan": Power.Activate(state); return;
                case "powerval": Power.Write(target, state); return;
                case "hibernate":
                    RunResult h = Util.Run(Paths.Sys("powercfg.exe"), "/hibernate " + (state == "1" ? "on" : "off"), 30000);
                    if (!h.Ok) throw new InvalidOperationException(h.Out);
                    return;
                case "mouse":
                    int[] m = state.Split(',').Select(int.Parse).ToArray();
                    if (!Native.SystemParametersInfo(4, 0, m, 3)) throw new InvalidOperationException("Windows would not change the mouse setting.");
                    return;
                case "animation":
                    Native.AnimInfo a = new Native.AnimInfo();
                    a.Size = 8;
                    a.MinAnimate = state == "1" ? 1 : 0;
                    if (!Native.SystemParametersInfo(0x49, 8, ref a, 3)) throw new InvalidOperationException("Windows would not change the animation setting.");
                    return;
                case "dxflag":
                    List<string> parts = DxParts();
                    parts.RemoveAll(p => p.StartsWith(target + "="));
                    if (state != "none") parts.Add(target + "=" + state);
                    Reg.Set("HKCU", DxPath, DxName, parts.Count == 0 ? "none" : "string:" + string.Join(";", parts) + ";");
                    return;
                case "regfile":
                    t = Parts(target);
                    if (state == "removed") RegFile.Remove(t[0], t[1], t[2]);
                    else RegFile.Restore(state.Substring(5));
                    return;
            }
            throw new NotSupportedException(kind);
        }
    }

    static class RegFile
    {
        // Saves a key to a .reg file and checks that the file is really there.
        public static string Backup(string hive, string path)
        {
            string dir = Path.Combine(Paths.Data, "RegBackup");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".reg");
            string full = Reg.Sandbox != null ? "HKCU\\" + Reg.Sandbox + "\\" + hive + "\\" + path : hive + "\\" + path;
            RunResult r = Util.Run(Paths.Sys("reg.exe"), "export \"" + full + "\" \"" + file + "\" /y", 30000);
            if (!r.Ok || !File.Exists(file) || new FileInfo(file).Length < 40) throw new InvalidOperationException("Backup failed, so nothing was removed. " + r.Out);
            return file;
        }

        public static void Restore(string file)
        {
            if (!File.Exists(file)) throw new FileNotFoundException("The backup file is gone: " + file);
            RunResult r = Util.Run(Paths.Sys("reg.exe"), "import \"" + file + "\"", 30000);
            if (!r.Ok) throw new InvalidOperationException("Could not put it back. " + r.Out);
        }

        public static void Remove(string hive, string path, string name)
        {
            if (name != "*") { Reg.Set(hive, path, name, "none"); return; }
            int cut = path.LastIndexOf('\\');
            if (path.Split('\\').Length < 5) throw new InvalidOperationException("Refused: that key is too close to the top.");
            using (RegistryKey k = Reg.Open(hive, path.Substring(0, cut), true)) k.DeleteSubKeyTree(path.Substring(cut + 1), false);
        }
    }

    class Change
    {
        public string Id = Guid.NewGuid().ToString("N");
        public DateTime Time = DateTime.UtcNow;
        public string Title;
        public string TweakId;
        public string Status = "active"; // active, undone, failed, note
        public string Note = "";
        public List<Op> Ops = new List<Op>();
    }

    class JournalData { public List<Change> Changes = new List<Change>(); }

    // Writes down the old value BEFORE every change, so everything can be put back.
    static class Journal
    {
        static readonly object gate = new object();
        static JournalData data;

        static JournalData D { get { if (data == null) data = Store.Load<JournalData>("undo.json"); return data; } }
        public static void Reset() { lock (gate) data = null; }
        static void Save() { Store.Save("undo.json", D); }

        public static List<Change> All() { lock (gate) return D.Changes.OrderByDescending(c => c.Time).ToList(); }
        public static Change ActiveFor(string tweakId)
        {
            lock (gate) return D.Changes.Where(c => c.TweakId == tweakId && c.Status == "active").OrderByDescending(c => c.Time).FirstOrDefault();
        }

        public static void Note(string title, string note)
        {
            lock (gate)
            {
                D.Changes.Add(new Change { Title = title, Status = "note", Note = note });
                Save();
            }
            Log.Write(title + " | " + note);
        }

        // Returns null when nothing needed changing.
        public static Change Apply(string title, string tweakId, List<Op> ops)
        {
            lock (gate)
            {
                Change c = new Change { Title = title, TweakId = tweakId };
                foreach (Op op in ops)
                {
                    if (op.Old == null) op.Old = Exec.Get(op.Kind, op.Target);
                    if (!Exec.Matches(op, op.New)) c.Ops.Add(op);
                }
                if (c.Ops.Count == 0) return null;
                D.Changes.Add(c);
                Save();
                int done = 0;
                try
                {
                    foreach (Op op in c.Ops)
                    {
                        done++;
                        Exec.Set(op.Kind, op.Target, op.New);
                        if (!Exec.Matches(op, op.New)) throw new InvalidOperationException("Windows did not keep the change.");
                    }
                }
                catch (Exception e)
                {
                    string back = "Put back to how it was.";
                    for (int i = done - 1; i >= 0; i--)
                    {
                        try { Exec.Set(c.Ops[i].Kind, c.Ops[i].Target, c.Ops[i].Old); }
                        catch (Exception e2) { back = "Could not put everything back: " + e2.Message; }
                    }
                    c.Status = "failed";
                    c.Note = e.Message + " " + back;
                    Save();
                    Log.Write("FAILED " + title + " | " + c.Note);
                    throw new InvalidOperationException(c.Note, e);
                }
                Log.Write("Changed: " + title);
                return c;
            }
        }

        public static void Undo(string id)
        {
            lock (gate)
            {
                Change c = D.Changes.First(x => x.Id == id);
                if (c.Status != "active") return;
                Change newer = D.Changes.FirstOrDefault(x => x.Status == "active" && x.Id != id && x.Time > c.Time
                    && x.Ops.Any(o => c.Ops.Any(p => p.Kind == o.Kind && p.Target == o.Target)));
                if (newer != null) throw new InvalidOperationException("Undo \"" + newer.Title + "\" first. It changed the same thing later.");
                for (int i = c.Ops.Count - 1; i >= 0; i--)
                {
                    Op op = c.Ops[i];
                    if (!Exec.Matches(op, op.Old)) Exec.Set(op.Kind, op.Target, op.Old);
                    if (!Exec.Matches(op, op.Old)) throw new InvalidOperationException("Windows did not take the old value back for " + c.Title + ".");
                }
                c.Status = "undone";
                Save();
                Log.Write("Undone: " + c.Title);
            }
        }

        // Newest first. Returns the ones that would not go back.
        public static List<string> UndoAll()
        {
            List<string> bad = new List<string>();
            foreach (Change c in All().Where(x => x.Status == "active"))
            {
                try { Undo(c.Id); }
                catch (Exception e) { bad.Add(c.Title + ": " + e.Message); }
            }
            return bad;
        }
    }
}
