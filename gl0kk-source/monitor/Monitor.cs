// Foxhound Monitor: runs beside the game and shows what a frame costs. Frame rate and frame times
// come from the layer's own once-a-second log lines; the busiest threads, the GPU's engines, video
// memory, RAM and disk from Windows. An optional overlay sits on top of the game. Every session is
// recorded (one CSV row a second) and ends in a report without paths, user or PC name, to send to
// whoever helps you. When the game ends with an error the report says how: exit code, the layer's
// crash lines, its crash log and Windows' own entries.
//
// It reads the launcher's logs (%LOCALAPPDATA%\foxhound\logs), the layer's crash log
// (%LOCALAPPDATA%\victory\data*\<title>\crashes.log), process and performance counters and the
// Windows event log. It never reads the game's folder and never goes online.
//
// Build: scripts\build-monitor.ps1 (the C# 5 compiler of Windows' .NET Framework 4.8).
//
// Options: --logs <dir>    where run logs are (default %LOCALAPPDATA%\foxhound\logs)
//          --out <dir>     where records and reports go (default %LOCALAPPDATA%\foxhound\monitor)
//          --process <n>   the game's process name (default victory and victory-diag)
//          --selftest <log> <report>   evaluate one log into a report, without a window
//          --screenshot <png> --after <s>   render the windows after s seconds, then exit

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Foxhound Monitor")]
[assembly: AssemblyProduct("foxhound")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace FoxhoundMonitor
{
    static class Program
    {
        public static string LogsDir, OutDir, DataRoot, LauncherIni;
        public static string[] ProcessNames = { "victory", "victory-diag" };
        public static bool DefaultLogs = true;   // false with --logs: then only that folder is looked in

        [STAThread]
        static int Main(string[] args)
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            LogsDir = Path.Combine(local, "foxhound", "logs");
            OutDir = Path.Combine(local, "foxhound", "monitor");
            DataRoot = Path.Combine(local, "victory");
            LauncherIni = Path.Combine(local, "foxhound", "launcher.ini");
            string selftestLog = null, selftestOut = null, shot = null;
            string after = "20";
            for (int i = 0; i < args.Length; i++)
            {
                bool more = i + 1 < args.Length;
                switch (args[i])
                {
                    case "--logs": if (more) { LogsDir = args[++i]; DefaultLogs = false; } break;
                    case "--out": if (more) OutDir = args[++i]; break;
                    case "--data": if (more) DataRoot = args[++i]; break;
                    case "--process": if (more) ProcessNames = new[] { args[++i] }; break;
                    case "--launcher-ini": if (more) LauncherIni = args[++i]; break;
                    case "--screenshot": if (more) shot = args[++i]; break;
                    case "--after": if (more) after = args[++i]; break;
                    case "--selftest":
                        if (i + 2 < args.Length) { selftestLog = args[++i]; selftestOut = args[++i]; }
                        break;
                }
            }
            try { Directory.CreateDirectory(OutDir); }
            catch (Exception) { }
            Hardware.Read();
            if (selftestLog != null)
            {
                File.WriteAllText(selftestOut, Report.SelfTest(selftestLog), new UTF8Encoding(false));
                return 0;
            }
            bool first;
            using (var single = new Mutex(true, "FoxhoundMonitor-" + Environment.UserName, out first))
            {
                if (!first && shot == null)
                {
                    MessageBox.Show("Der Foxhound Monitor läuft schon (siehe Taskleiste).", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                try { Native.SetProcessDPIAware(); }
                catch (Exception) { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(shot, after));
            }
            return 0;
        }
    }

    static class Native
    {
        public const uint QueryLimited = 0x1000, VmRead = 0x0010, Synchronize = 0x00100000, ThreadQueryLimited = 0x0800;

        [StructLayout(LayoutKind.Sequential)]
        public struct MemoryStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtended;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct IoCounters
        {
            public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MemoryCounters
        {
            public uint Cb, PageFaultCount;
            public UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
                QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
        }

        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] public static extern bool GetExitCodeProcess(IntPtr process, out uint code);
        [DllImport("kernel32.dll")] public static extern uint WaitForSingleObject(IntPtr handle, uint ms);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll")] public static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll")] public static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
        [DllImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo")] public static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, uint size);
        [DllImport("kernel32.dll")] public static extern IntPtr OpenThread(uint access, bool inherit, int tid);
        [DllImport("kernel32.dll")] public static extern int GetThreadDescription(IntPtr thread, out IntPtr description);
        [DllImport("kernel32.dll")] public static extern IntPtr LocalFree(IntPtr memory);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        public delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int InternalGetWindowText(IntPtr hwnd, StringBuilder text, int max);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);

        /// A window's text, read without sending the window a message (a busy game cannot hold us up).
        public static string WindowText(IntPtr hwnd)
        {
            try
            {
                var text = new StringBuilder(512);
                int n = InternalGetWindowText(hwnd, text, text.Capacity);
                return n > 0 ? text.ToString() : "";
            }
            catch (Exception) { return ""; }
        }

        /// A thread's name (SetThreadDescription); "" if it has none or cannot be asked.
        public static string ThreadName(int tid)
        {
            IntPtr thread = OpenThread(ThreadQueryLimited, false, tid);
            if (thread == IntPtr.Zero) return "";
            try
            {
                IntPtr text;
                if (GetThreadDescription(thread, out text) < 0 || text == IntPtr.Zero) return "";
                string name = Marshal.PtrToStringUni(text) ?? "";
                LocalFree(text);
                return name.Trim();
            }
            catch (EntryPointNotFoundException) { return ""; }
            finally { CloseHandle(thread); }
        }
    }

    /// Windows' GPU counters (what Task Manager shows), through PDH with English names.
    sealed class GpuCounters
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] internal static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] internal static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] internal static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] internal static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);

        const uint Double = 0x200, Large = 0x400, NoCap = 0x8000, MoreData = 0x800007D2;
        IntPtr query, engines, procDedicated, procShared, cardDedicated, pagesIn;
        public readonly bool Ok;
        /// The card's own memory per process (bytes) at the last reading.
        public readonly Dictionary<int, double> DedicatedByPid = new Dictionary<int, double>();

        public GpuCounters()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
                PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines);
                PdhAddEnglishCounter(query, @"\GPU Process Memory(*)\Dedicated Usage", IntPtr.Zero, out procDedicated);
                PdhAddEnglishCounter(query, @"\GPU Process Memory(*)\Shared Usage", IntPtr.Zero, out procShared);
                PdhAddEnglishCounter(query, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out cardDedicated);
                PdhAddEnglishCounter(query, @"\Memory\Pages Input/sec", IntPtr.Zero, out pagesIn);
                PdhCollectQueryData(query);
                Ok = engines != IntPtr.Zero;
            }
            catch (Exception) { Ok = false; }
        }

        internal static List<KeyValuePair<string, double>> Read(IntPtr counter, bool large)
        {
            var result = new List<KeyValuePair<string, double>>();
            if (counter == IntPtr.Zero) return result;
            uint size = 0, count;
            uint format = (large ? Large : Double) | NoCap;
            uint status = PdhGetFormattedCounterArray(counter, format, ref size, out count, IntPtr.Zero);
            if (status != MoreData || size == 0) return result;
            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(counter, format, ref size, out count, buffer) != 0) return result;
                int stride = IntPtr.Size == 8 ? 24 : 16;
                int valueAt = IntPtr.Size == 8 ? 16 : 8;
                for (int i = 0; i < count; i++)
                {
                    IntPtr item = buffer + i * stride;
                    string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "";
                    uint state = (uint)Marshal.ReadInt32(item + IntPtr.Size);
                    if (state != 0 && state != 1) continue;
                    long raw = Marshal.ReadInt64(item + valueAt);
                    result.Add(new KeyValuePair<string, double>(name, large ? raw : BitConverter.Int64BitsToDouble(raw)));
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return result;
        }

        /// "pid_1234_luid_..." (a GPU counter's instance): 1234; 0 if it is not one.
        static int PidOf(string instance)
        {
            if (!instance.StartsWith("pid_", StringComparison.Ordinal)) return 0;
            int end = instance.IndexOf('_', 4), pid;
            return end > 4 && int.TryParse(instance.Substring(4, end - 4), NumberStyles.None, CultureInfo.InvariantCulture, out pid) ? pid : 0;
        }

        public void Sample(int pid, Sample s)
        {
            if (!Ok || PdhCollectQueryData(query) != 0) return;
            string prefix = "pid_" + pid + "_";
            var byType = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in Read(engines, false))
            {
                if (!item.Key.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int at = item.Key.IndexOf("engtype_", StringComparison.Ordinal);
                string type = at >= 0 ? item.Key.Substring(at + 8) : "?";
                if (type.StartsWith("Compute", StringComparison.OrdinalIgnoreCase)) type = "Compute";
                double v;
                byType.TryGetValue(type, out v);
                byType[type] = v + item.Value;
            }
            double got;
            s.Gpu3D = byType.TryGetValue("3D", out got) ? Math.Min(100, got) : 0;
            s.GpuCompute = byType.TryGetValue("Compute", out got) ? Math.Min(100, got) : 0;
            s.GpuCopy = byType.TryGetValue("Copy", out got) ? Math.Min(100, got) : 0;
            s.Gpu = byType.Count > 0 ? Math.Min(100, byType.Values.Max()) : 0;
            double dedicated = 0, shared = 0, card = 0;
            DedicatedByPid.Clear();
            foreach (var item in Read(procDedicated, true))
            {
                if (item.Key.StartsWith(prefix, StringComparison.Ordinal)) dedicated += item.Value;
                int owner = PidOf(item.Key);
                double before;
                if (owner <= 0) continue;
                DedicatedByPid.TryGetValue(owner, out before);
                DedicatedByPid[owner] = before + item.Value;
            }
            // Hard page faults: pages read back from the disk (the page file, or files mapped into memory), 4 KB each.
            foreach (var item in Read(pagesIn, false)) s.PageInMBs = item.Value * 4096 / 1048576.0;
            foreach (var item in Read(procShared, true)) if (item.Key.StartsWith(prefix, StringComparison.Ordinal)) shared += item.Value;
            foreach (var item in Read(cardDedicated, true)) card = Math.Max(card, item.Value);
            s.VramProcMb = dedicated / 1048576.0;
            s.SharedMb = shared / 1048576.0;
            s.VramCardMb = card / 1048576.0;
        }
    }

    /// One other program (all its processes) at one reading.
    sealed class OtherNow
    {
        public string Name;
        public double CommitMb, RamMb, CardMb, Cores;
    }

    /// The other programs beside the game, from Windows' process counters, added up per program name ("chrome" with
    /// all its processes): memory for programs (commit), RAM it holds alone, the card's memory and CPU.
    sealed class OtherPrograms
    {
        IntPtr query, cpu, commit, ram, ids;
        readonly bool ok;
        readonly string ownName = Process.GetCurrentProcess().ProcessName;
        /// The last reading, the most memory first.
        public List<OtherNow> Now = new List<OtherNow>();

        public OtherPrograms()
        {
            try
            {
                if (GpuCounters.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
                GpuCounters.PdhAddEnglishCounter(query, @"\Process(*)\% Processor Time", IntPtr.Zero, out cpu);
                GpuCounters.PdhAddEnglishCounter(query, @"\Process(*)\Private Bytes", IntPtr.Zero, out commit);
                GpuCounters.PdhAddEnglishCounter(query, @"\Process(*)\Working Set - Private", IntPtr.Zero, out ram);
                GpuCounters.PdhAddEnglishCounter(query, @"\Process(*)\ID Process", IntPtr.Zero, out ids);
                GpuCounters.PdhCollectQueryData(query);
                ok = commit != IntPtr.Zero && ids != IntPtr.Zero;
            }
            catch (Exception) { ok = false; }
        }

        /// Starts the CPU counters' interval (when a session begins).
        public void Prime()
        {
            try { if (ok) GpuCounters.PdhCollectQueryData(query); }
            catch (Exception) { }
        }

        /// Reads every process but the game (and the system's idle time); `cardByPid` from the GPU counters.
        public void Sample(int gamePid, Dictionary<int, double> cardByPid)
        {
            var now = new Dictionary<string, OtherNow>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!ok || GpuCounters.PdhCollectQueryData(query) != 0) { Now = new List<OtherNow>(); return; }
                var pidOf = new Dictionary<string, int>();
                foreach (var item in GpuCounters.Read(ids, true)) pidOf[item.Key] = (int)item.Value;
                Func<string, OtherNow> entry = instance =>
                {
                    int pid;
                    if (!pidOf.TryGetValue(instance, out pid) || pid == gamePid || instance == "_Total" || instance == "Idle") return null;
                    int hash = instance.IndexOf('#');
                    string name = hash > 0 ? instance.Substring(0, hash) : instance;
                    OtherNow o;
                    if (!now.TryGetValue(name, out o)) { o = new OtherNow { Name = name }; now[name] = o; }
                    return o;
                };
                foreach (var item in GpuCounters.Read(commit, true)) { OtherNow o = entry(item.Key); if (o != null) o.CommitMb += item.Value / 1048576.0; }
                foreach (var item in GpuCounters.Read(ram, true)) { OtherNow o = entry(item.Key); if (o != null) o.RamMb += item.Value / 1048576.0; }
                foreach (var item in GpuCounters.Read(cpu, false)) { OtherNow o = entry(item.Key); if (o != null) o.Cores += item.Value / 100.0; }
                foreach (var p in pidOf)
                {
                    double bytes;
                    if (!cardByPid.TryGetValue(p.Value, out bytes)) continue;
                    OtherNow o = entry(p.Key);
                    if (o != null) o.CardMb += bytes / 1048576.0;
                }
            }
            catch (Exception) { }
            OtherNow mine;
            if (now.TryGetValue(ownName, out mine)) mine.Name = "Foxhound Monitor (dieser)";
            Now = now.Values.OrderByDescending(o => o.CommitMb).ToList();
        }
    }

    /// What the PC is (read once): for the window and the report.
    static class Hardware
    {
        public static string Cpu = "", Gpu = "", GpuDriver = "", Windows = "";
        public static double RamGb, VramGb;
        public static readonly int Threads = Environment.ProcessorCount;

        public static void Read()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    if (k != null) Cpu = Convert.ToString(k.GetValue("ProcessorNameString") ?? "").Trim();
            }
            catch (Exception) { }
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls != null)
                    {
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                            try
                            {
                                using (RegistryKey k = cls.OpenSubKey(sub))
                                {
                                    if (k == null) continue;
                                    object mem = k.GetValue("HardwareInformation.qwMemorySize");
                                    double bytes = 0;
                                    if (mem is long) bytes = (long)mem;
                                    else if (mem is byte[] && ((byte[])mem).Length >= 8) bytes = BitConverter.ToInt64((byte[])mem, 0);
                                    double gb = bytes / 1073741824.0;
                                    if (gb > VramGb)
                                    {
                                        VramGb = gb;
                                        Gpu = Convert.ToString(k.GetValue("DriverDesc") ?? "");
                                        GpuDriver = Convert.ToString(k.GetValue("DriverVersion") ?? "");
                                    }
                                }
                            }
                            catch (Exception) { }
                        }
                    }
                }
            }
            catch (Exception) { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        string build = Convert.ToString(k.GetValue("CurrentBuild") ?? "0");
                        int number;
                        int.TryParse(build, out number);
                        Windows = "Windows " + (number >= 22000 ? "11" : "10") + " " + Convert.ToString(k.GetValue("DisplayVersion") ?? "") + " (Build " + build + ")";
                    }
                }
            }
            catch (Exception) { }
            var m = new Native.MemoryStatus();
            m.Length = (uint)Marshal.SizeOf(typeof(Native.MemoryStatus));
            if (Native.GlobalMemoryStatusEx(ref m)) RamGb = m.TotalPhys / 1073741824.0;
        }

        public static string Line()
        {
            return string.Format(Util.De, "{0} | {1} threads | {2:F0} GB RAM | {3} {4:F0} GB (driver {5}) | {6}",
                Cpu, Threads, RamGb, Gpu, VramGb, GpuDriver, Windows);
        }
    }

    static class Util
    {
        public static readonly CultureInfo De = CultureInfo.GetCultureInfo("en-US");
        public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Regex Ansi = new Regex(@"\x1B\[[0-9;?]*[ -/]*[@-~]");
        static readonly Regex DrivePath = new Regex(@"(?<![A-Za-z])[A-Za-z]:[\\/](?:[^\\/:*?""<>|\r\n]+[\\/])*[^\\/:*?""<>|\r\n\s,;]*");
        static readonly Regex UncPath = new Regex(@"\\\\[^\\/:*?""<>|\r\n\s]+(?:[\\/][^\\/:*?""<>|\r\n\s,;]+)*");

        public static string StripAnsi(string s) { return s.IndexOf('\x1B') < 0 ? s : Ansi.Replace(s, ""); }

        /// The text without paths, user name and PC name: what may be shared.
        public static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            text = UncPath.Replace(text, "<path>");
            text = DrivePath.Replace(text, "<path>");
            text = Word(text, Environment.UserName, "<user>");
            text = Word(text, Environment.MachineName, "<PC>");
            return text;
        }

        static string Word(string text, string word, string with)
        {
            if (string.IsNullOrEmpty(word) || word.Length < 3) return text;
            return Regex.Replace(text, @"\b" + Regex.Escape(word) + @"\b", with, RegexOptions.IgnoreCase);
        }

        public static double Num(string s)
        {
            double v;
            return double.TryParse(s, NumberStyles.Float, Inv, out v) ? v : double.NaN;
        }

        public static string F(double v, int digits)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "–" : v.ToString("N" + digits, De);
        }

        /// Megabytes as "850 MB" or "11,3 GB".
        public static string Size(double mb)
        {
            if (double.IsNaN(mb)) return "–";
            return mb >= 1024 ? F(mb / 1024, 1) + " GB" : F(mb, 0) + " MB";
        }

        public static string Clock(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 0) seconds = 0;
            var t = TimeSpan.FromSeconds(Math.Floor(seconds));
            return t.TotalHours >= 1 ? ((int)t.TotalHours).ToString(Inv) + ":" + t.ToString("mm\\:ss", Inv) : t.ToString("mm\\:ss", Inv);
        }

        public static IEnumerable<double> Valid(IEnumerable<double> values) { return values.Where(v => !double.IsNaN(v) && !double.IsInfinity(v)); }

        public static double Mean(IEnumerable<double> values)
        {
            double sum = 0;
            int n = 0;
            foreach (double v in Valid(values)) { sum += v; n++; }
            return n > 0 ? sum / n : double.NaN;
        }

        public static double Max(IEnumerable<double> values)
        {
            double max = double.NaN;
            foreach (double v in Valid(values)) if (double.IsNaN(max) || v > max) max = v;
            return max;
        }

        public static double Percentile(IEnumerable<double> values, double q)
        {
            List<double> sorted = Valid(values).ToList();
            if (sorted.Count == 0) return double.NaN;
            sorted.Sort();
            int i = (int)Math.Ceiling(q * sorted.Count) - 1;
            return sorted[Math.Max(0, Math.Min(sorted.Count - 1, i))];
        }

        public static string[] ReadLinesShared(string path)
        {
            var lines = new List<string>();
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs, Encoding.UTF8, true))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null) lines.Add(line);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return lines.ToArray();
        }
    }

    static class Theme
    {
        public static readonly Color Red = Color.FromArgb(237, 28, 36);
        public static readonly Color Back = Color.FromArgb(20, 20, 22);
        public static readonly Color Surface = Color.FromArgb(34, 34, 38);
        public static readonly Color Border = Color.FromArgb(64, 64, 70);
        public static readonly Color Fore = Color.FromArgb(230, 230, 232);
        public static readonly Color Muted = Color.FromArgb(150, 150, 156);
        public static readonly Color Warn = Color.FromArgb(240, 185, 70);
        public static readonly Color Error = Color.FromArgb(255, 105, 105);
        public static readonly Color Good = Color.FromArgb(95, 205, 125);
        public static readonly Color Blue = Color.FromArgb(110, 165, 240);
        public static readonly Color Orange = Color.FromArgb(245, 150, 60);
        public static readonly Color Violet = Color.FromArgb(175, 130, 240);
        public static readonly Font Ui = new Font("Segoe UI", 9.75f);
        public static readonly Font UiBold = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Big = new Font("Segoe UI Semibold", 12f);
        public static readonly Font Huge = new Font("Segoe UI Semibold", 22f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 18f);
        public static readonly Font Mono = new Font("Consolas", 9.75f);
        public static readonly Font OverlayFont = new Font("Consolas", 11f, FontStyle.Bold);

        public static Button MakeButton(string text, bool primary)
        {
            var b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = new Padding(10, 3, 10, 3);
            b.Margin = new Padding(0, 0, 8, 0);
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.BackColor = primary ? Red : Surface;
            b.ForeColor = primary ? Color.White : Fore;
            b.Font = primary ? UiBold : Ui;
            b.FlatAppearance.BorderColor = primary ? Red : Border;
            b.Cursor = Cursors.Hand;
            return b;
        }

        public static Label MakeLabel(string text, Color color)
        {
            var l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.ForeColor = color;
            l.Margin = new Padding(0, 7, 8, 0);
            return l;
        }

        public static ComboBox MakeCombo(int width)
        {
            var c = new ComboBox();
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Surface;
            c.ForeColor = Fore;
            c.Width = width;
            c.Margin = new Padding(0, 3, 12, 0);
            return c;
        }

        public static TextBox MakeBox()
        {
            var t = new TextBox();
            t.Multiline = true;
            t.ReadOnly = true;
            t.ScrollBars = ScrollBars.Both;
            t.WordWrap = false;
            t.BackColor = Back;
            t.ForeColor = Fore;
            t.BorderStyle = BorderStyle.None;
            t.Font = Mono;
            t.Dock = DockStyle.Fill;
            return t;
        }

        public static FlowLayoutPanel MakeRow()
        {
            var f = new FlowLayoutPanel();
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            f.Dock = DockStyle.Fill;
            f.WrapContents = true;
            f.Margin = new Padding(0, 0, 0, 8);
            return f;
        }

        public static Color ForFps(double fps)
        {
            if (double.IsNaN(fps)) return Muted;
            return fps >= 29 ? Good : fps >= 24 ? Warn : Error;
        }
    }

    /// One second of a session.
    sealed class Sample
    {
        public DateTime At;
        public double T;   // seconds since the session started
        // From the layer's lines (NaN: no line that second).
        public double Fps = double.NaN, MsFrame = double.NaN, Median = double.NaN, P95 = double.NaN, P99 = double.NaN, Longest = double.NaN;
        public double Over50 = double.NaN, Over100 = double.NaN, PrepMs = double.NaN, CopyMs = double.NaN, CopyMb = double.NaN;
        public double TexMs = double.NaN, TexMb = double.NaN, GpuMs = double.NaN, BackMs = double.NaN, Draws = double.NaN;
        public double Dropped = double.NaN, Making = double.NaN, CardBusy = double.NaN, BehindMs = double.NaN, StoodMs = double.NaN;
        // From Windows.
        public double CpuSystem = double.NaN, ProcCores = double.NaN, TopPct = double.NaN;
        public string TopName = "";
        public double Gpu = double.NaN, Gpu3D = double.NaN, GpuCompute = double.NaN, GpuCopy = double.NaN;
        public double VramProcMb = double.NaN, SharedMb = double.NaN, VramCardMb = double.NaN;
        public double RamProcMb = double.NaN, CommitProcMb = double.NaN, SysCommitMb = double.NaN, SysCommitLimitMb = double.NaN;
        public double ReadMBs = double.NaN, WriteMBs = double.NaN;
        public double AvailMb = double.NaN, PageInMBs = double.NaN;   // RAM free; read back from the disk by hard page faults
        public double BudgetMb = double.NaN;   // the card's memory Windows gives the game (the layer's last look)
        public string Room = "";   // the texture queue then: "ok", "voll" (no room for new textures) or "" (no look yet)
        public List<KeyValuePair<string, double>> Threads = new List<KeyValuePair<string, double>>();
        public string Mark;
        public string FpsFrom = "";   // "Log", "Titel" (the game window's title) or ""
        public double Shown = 1;   // frames on the screen per frame of the game (frame generation adds some); 1 without

        /// The game shows a 3D scene (not a loading screen or menu).
        public bool Play { get { return !double.IsNaN(Draws) && Draws >= 200; } }

        /// What held the frame back: "CPU", "GPU" or "".
        public string Limit
        {
            get
            {
                if (!double.IsNaN(StoodMs) && StoodMs >= 3) return "GPU";
                if (!double.IsNaN(CardBusy) && CardBusy >= 92) return "GPU";
                if (!double.IsNaN(BehindMs) && BehindMs >= 3) return "CPU";
                if (!double.IsNaN(TopPct) && TopPct >= 90) return "CPU";
                return "";
            }
        }
    }

    sealed class LogLine
    {
        public readonly string Text;
        public readonly int Level;   // 1 info, 2 warning, 3 error
        public LogLine(string text, int level) { Text = text; Level = level; }
        public override string ToString() { return Text; }
    }

    /// Reads what a log file gained since the last call (the game keeps writing it).
    sealed class LogTail
    {
        readonly string path;
        readonly long maxStart;
        readonly Decoder decoder = Encoding.UTF8.GetDecoder();
        readonly StringBuilder partial = new StringBuilder();
        long offset;
        bool started;

        public LogTail(string path, long maxStart)
        {
            this.path = path;
            this.maxStart = maxStart;
        }

        public List<string> ReadNew()
        {
            var result = new List<string>();
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long length = fs.Length;
                    if (length < offset)
                    {
                        offset = 0;
                        started = false;
                        partial.Length = 0;
                        decoder.Reset();
                    }
                    bool skipFirst = false;
                    if (!started)
                    {
                        started = true;
                        if (length > maxStart)
                        {
                            offset = length - maxStart;
                            skipFirst = true;
                        }
                    }
                    if (length <= offset) return result;
                    fs.Seek(offset, SeekOrigin.Begin);
                    var bytes = new byte[Math.Min(length - offset, 64L << 20)];
                    int read = 0;
                    while (read < bytes.Length)
                    {
                        int n = fs.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    offset += read;
                    var chars = new char[decoder.GetCharCount(bytes, 0, read)];
                    int count = decoder.GetChars(bytes, 0, read, chars, 0);
                    partial.Append(chars, 0, count);
                    string text = partial.ToString();
                    int lastBreak = text.LastIndexOf('\n');
                    if (lastBreak < 0) return result;
                    partial.Length = 0;
                    partial.Append(text, lastBreak + 1, text.Length - lastBreak - 1);
                    string[] split = text.Substring(0, lastBreak).Split('\n');
                    for (int i = skipFirst ? 1 : 0; i < split.Length; i++) result.Add(split[i].TrimEnd('\r'));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return result;
        }
    }

    /// What the log tells of pieces missing from the picture and of textures that come late (the report's
    /// "Grafik-Check"): the shaders the run leaves out and when the game first wanted each, the pipelines of the
    /// layer's crash list (the graphics driver's compiler crashed on them) the game asked for, draws without a
    /// pipeline, the card's memory Windows gives the game, whether the texture queue has room, the layer's brake
    /// on texture loading for want of RAM, and how long streamed reads wait for a worker.
    sealed class GfxStats
    {
        static readonly Regex Stamp = new Regex(@"^(?<time>\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d+)?Z) ");
        static readonly Regex LeaveOutList = new Regex(@"VICTORY_LEAVE_OUT=(?<list>[0-9a-fA-F,]+)");
        static readonly Regex FirstBind = new Regex(@"first bind pipeline=\S+ frame=\d+ stage=""?(?<stage>\w+)""? size=\d+ hash=(?<hash>[0-9a-f]{16})");
        static readonly Regex Listed = new Regex(@"pipelines the host's compiler crashed on in earlier runs are left out.*? pipelines=(?<n>\d+)(?: noted=(?<noted>\d+) warm_up=(?<warm>\d+))?");
        static readonly Regex Needed = new Regex(@"(?<what>a pipeline the host's compiler crashed on in an earlier run|a pipeline that ended or hung a process of the warm-up \(warm-bad\.txt\)): left out key=""?(?<key>[0-9a-f]{32})""? shaders=(?<shaders>.+)$");
        static readonly Regex Frame = new Regex(@"(?<draws>[\d.]+) draws/frame, dropped (?<dropped>[\d.]+) without a host pipeline \(\d+ being made\) and (?<indirect>[\d.]+) indirect \((?<purpose>[\d.]+) of all these left out on purpose");
        static readonly Regex Room = new Regex(@"the texture queue's room: .*? of a budget of (?<budget>\d+) MB\): (?<room>no room|room)");
        static readonly Regex Queue = new Regex(@"textures picked by index, the queue: \d+ slots, (?<due>\d+) of them due \(the oldest not uploaded yet written (?<oldest>\d+) frames ago\)");
        static readonly Regex Served = new Regex(@"served for the first time in the last 5 seconds: (?<n>\d+) at their first look, (?<late>[\d.]+) frames after they were due \((?<most>\d+) at most");
        static readonly Regex Budget = new Regex(@"the system changed the budget of the card's memory from \d+ MB to (?<to>\d+) MB");
        static readonly Regex Pressure = new Regex(@"host memory pressure: limiting texture prefetch.*? physical_free_mib=(?<free>\d+)");
        static readonly Regex Stream = new Regex(@"dstorage: last [\d.]+ s requests=(?<n>\d+) waited_ms=(?<wait>[\d.]+) waited_most_ms=(?<most>\d+) mb_per_s=(?<mbs>[\d.]+)");
        static readonly Regex Variants = new Regex(@"shaders translated with other clean-up passes, which the host's compiler makes.*? shaders=(?<n>\d+)");
        static readonly Regex FsrShown = new Regex(@"FSR 3 frame generation: (?<on>\d+) presents with it on \(\d+ with the colour without the interface\), (?<off>\d+) off");
        static readonly Regex DlssShown = new Regex(@"DLSS Frame Generation: (?<on>\d+) presents with it on, (?<off>\d+) off, (?<made>\d+) frames shown by it");

        static readonly Regex Field = new Regex(@"(?<k>[a-z_]+)=(?<v>[\d.]+)");

        /// A 5-second span in which textures were late, missing or wrong (the layer's "texture trouble" warning).
        public sealed class Trouble { public DateTime At; public double Late, LateMost, Neutral, Other, First, FirstMost, Changed, Waiting, Oldest, NoRoom; }
        /// A 5-second span in which parts of the picture blinked or popped in (the layer's flicker watch).
        /// How the blinked blocks looked (builds from 2026-12-02 on; 0 in older logs): lighter, darker or grey than the
        /// frames around them, and found only while the camera moved.
        public sealed class Flicker { public DateTime At; public double Frames, BlinkFrames, Blinks, Top, Middle, Bottom, Popped, Lighter, Darker, Greyer, Moving; }
        public readonly List<Trouble> Troubles = new List<Trouble>();
        public readonly List<Flicker> Flickers = new List<Flicker>();

        /// The `name=number` fields of a line; a missing one is 0.
        static Func<string, double> Fields(string line)
        {
            var d = new Dictionary<string, double>();
            foreach (Match m in Field.Matches(line)) d[m.Groups["k"].Value] = Util.Num(m.Groups["v"].Value);
            return k => { double v; return d.TryGetValue(k, out v) && !double.IsNaN(v) ? v : 0; };
        }

        /// A pipeline of the crash list the game asked for.
        public sealed class Asked { public DateTime At; public string Key, Shaders; public bool WarmUp; }
        /// A look at the texture queue's room (every 5 seconds).
        public sealed class Look { public DateTime At; public bool NoRoom; public double BudgetMb; }

        public readonly List<string> LeftOut = new List<string>();   // VICTORY_LEAVE_OUT's shader hashes
        public readonly Dictionary<string, DateTime> FirstWanted = new Dictionary<string, DateTime>();   // of those: the first bind
        public readonly List<Asked> CrashListAsked = new List<Asked>();
        public int ListedAll = -1, ListedNoted = -1, ListedWarmUp = -1;
        public readonly List<double> Dropped = new List<double>(), OnPurpose = new List<double>();   // per frame, in 3D scenes
        public double DroppedNow = double.NaN;
        public readonly List<Look> Looks = new List<Look>();
        public bool NoRoomNow;
        public double BudgetNow = double.NaN;
        public readonly List<double> Due = new List<double>(), Oldest = new List<double>(), Late = new List<double>();
        public double LateMost = double.NaN;
        public DateTime PressureAt = DateTime.MinValue;
        public double PressureFreeMb = double.NaN;
        public bool PressureNow, PressureCleared;
        public int Unimplemented;
        public int VariantShaders = -1;   // shaders translated another way because the driver crashes on the usual one
        public readonly List<double> StreamWait = new List<double>(), StreamMbs = new List<double>();
        public double StreamWaitMost = double.NaN;
        public DateTime FirstAt = DateTime.MinValue;   // the log's first time stamp (UTC)
        DateTime last = DateTime.MinValue;
        double shown = 1;   // frames on the screen per frame of the game, by the last count of the frame generation
        DateTime shownAt = DateTime.MinValue;

        /// Frames on the screen per frame of the game: 1 plus the frames the frame generation made per present, by its
        /// last count (every 10 seconds; FSR 3 makes one for each present it is on for, DLSS says how many it showed);
        /// 1 without such a count in the last 30 seconds of the log.
        public double Shown()
        {
            return shownAt != DateTime.MinValue && (last - shownAt).TotalSeconds <= 30 ? shown : 1;
        }

        public void Line(string line)
        {
            Match t = Stamp.Match(line);
            if (t.Success)
            {
                DateTime at;
                if (DateTime.TryParse(t.Groups["time"].Value, Util.Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out at))
                {
                    last = at;
                    if (FirstAt == DateTime.MinValue) FirstAt = at;
                }
            }
            if (line.StartsWith("# launcher", StringComparison.Ordinal))
            {
                Match l = LeaveOutList.Match(line);
                if (l.Success)
                    foreach (string h in l.Groups["list"].Value.ToLowerInvariant().Split(','))
                        if (h.Length == 16 && !LeftOut.Contains(h)) LeftOut.Add(h);
                return;
            }
            if (line.IndexOf("texture trouble in the last 5 s", StringComparison.Ordinal) >= 0)
            {
                var f = Fields(line);
                var tr = new Trouble();
                tr.At = last;
                tr.Late = f("late"); tr.LateMost = f("late_frames_most"); tr.Neutral = f("neutral_shown"); tr.Other = f("other_shown");
                tr.First = f("first_shown"); tr.FirstMost = f("first_frames_most"); tr.Changed = f("changed_unannounced");
                tr.Waiting = f("waiting"); tr.Oldest = f("waiting_oldest_frames"); tr.NoRoom = f("no_room");
                Troubles.Add(tr);
                return;
            }
            if (line.IndexOf("picture flicker in the last 5 s", StringComparison.Ordinal) >= 0)
            {
                var f = Fields(line);
                var k = new Flicker();
                k.At = last;
                k.Frames = f("frames_looked_at"); k.BlinkFrames = f("blink_frames"); k.Blinks = f("blinks");
                k.Top = f("top"); k.Middle = f("middle"); k.Bottom = f("bottom"); k.Popped = f("popped");
                k.Lighter = f("lighter"); k.Darker = f("darker"); k.Greyer = f("greyer"); k.Moving = f("while_moving");
                Flickers.Add(k);
                return;
            }
            if (line.IndexOf("presents with it on", StringComparison.Ordinal) >= 0)
            {
                Match g = FsrShown.Match(line), d = g.Success ? g : DlssShown.Match(line);
                if (d.Success)
                {
                    double on = Util.Num(d.Groups["on"].Value), off = Util.Num(d.Groups["off"].Value);
                    double made = g.Success ? on : Util.Num(d.Groups["made"].Value);
                    if (on + off > 0 && !double.IsNaN(made))
                    {
                        shown = Math.Max(1, Math.Min(4, 1 + made / (on + off)));
                        shownAt = last;
                    }
                }
                return;
            }
            if (line.IndexOf("first bind", StringComparison.Ordinal) >= 0)
            {
                if (LeftOut.Count == 0) return;
                Match f = FirstBind.Match(line);
                if (f.Success)
                {
                    string h = f.Groups["hash"].Value;
                    if (LeftOut.Contains(h) && !FirstWanted.ContainsKey(h)) FirstWanted[h] = last;
                }
                return;
            }
            if (line.IndexOf("draws/frame, dropped", StringComparison.Ordinal) >= 0)
            {
                Match m = Frame.Match(line);
                if (m.Success)
                {
                    double draws = Util.Num(m.Groups["draws"].Value), dropped = Util.Num(m.Groups["dropped"].Value);
                    double indirect = Util.Num(m.Groups["indirect"].Value), purpose = Util.Num(m.Groups["purpose"].Value);
                    DroppedNow = Math.Max(0, dropped + indirect - purpose);
                    if (draws >= 200) { Dropped.Add(DroppedNow); OnPurpose.Add(purpose); }
                }
                return;
            }
            if (line.IndexOf("the texture queue's room", StringComparison.Ordinal) >= 0)
            {
                Match m = Room.Match(line);
                if (m.Success)
                {
                    NoRoomNow = m.Groups["room"].Value == "no room";
                    BudgetNow = Util.Num(m.Groups["budget"].Value);
                    var look = new Look();
                    look.At = last;
                    look.NoRoom = NoRoomNow;
                    look.BudgetMb = BudgetNow;
                    Looks.Add(look);
                }
                return;
            }
            if (line.IndexOf("textures picked by index", StringComparison.Ordinal) >= 0)
            {
                Match q = Queue.Match(line);
                if (q.Success)
                {
                    Due.Add(Util.Num(q.Groups["due"].Value));
                    Oldest.Add(Util.Num(q.Groups["oldest"].Value));
                    return;
                }
                Match v = Served.Match(line);
                if (v.Success && Util.Num(v.Groups["n"].Value) > 0)
                {
                    Late.Add(Util.Num(v.Groups["late"].Value));
                    double most = Util.Num(v.Groups["most"].Value);
                    if (double.IsNaN(LateMost) || most > LateMost) LateMost = most;
                }
                return;
            }
            if (line.IndexOf("the system changed the budget", StringComparison.Ordinal) >= 0)
            {
                Match m = Budget.Match(line);
                if (m.Success) BudgetNow = Util.Num(m.Groups["to"].Value);
                return;
            }
            if (line.IndexOf("host memory pressure", StringComparison.Ordinal) >= 0)
            {
                Match m = Pressure.Match(line);
                if (m.Success)
                {
                    PressureNow = true;
                    if (PressureAt == DateTime.MinValue) { PressureAt = last; PressureFreeMb = Util.Num(m.Groups["free"].Value); }
                }
                else if (line.IndexOf("host memory pressure cleared", StringComparison.Ordinal) >= 0) { PressureNow = false; PressureCleared = true; }
                return;
            }
            if (line.IndexOf("a pipeline creation method that is not implemented", StringComparison.Ordinal) >= 0) { Unimplemented++; return; }
            if (line.IndexOf("shaders translated with other clean-up passes", StringComparison.Ordinal) >= 0)
            {
                Match v = Variants.Match(line);
                if (v.Success) VariantShaders = (int)Util.Num(v.Groups["n"].Value);
                return;
            }
            if (line.IndexOf("left out", StringComparison.Ordinal) >= 0)
            {
                Match n = Needed.Match(line);
                if (n.Success)
                {
                    var a = new Asked();
                    a.At = last;
                    a.Key = n.Groups["key"].Value;
                    a.Shaders = n.Groups["shaders"].Value.Trim().Trim('"');
                    a.WarmUp = n.Groups["what"].Value.IndexOf("warm-up", StringComparison.Ordinal) >= 0;
                    CrashListAsked.Add(a);
                    return;
                }
                Match l = Listed.Match(line);
                if (l.Success)
                {
                    ListedAll = (int)Util.Num(l.Groups["n"].Value);
                    if (l.Groups["noted"].Success)
                    {
                        ListedNoted = (int)Util.Num(l.Groups["noted"].Value);
                        ListedWarmUp = (int)Util.Num(l.Groups["warm"].Value);
                    }
                    else ListedNoted = ListedAll;
                }
                return;
            }
            if (line.IndexOf("dstorage: last", StringComparison.Ordinal) >= 0)
            {
                Match m = Stream.Match(line);
                if (m.Success && Util.Num(m.Groups["n"].Value) > 0)
                {
                    StreamWait.Add(Util.Num(m.Groups["wait"].Value));
                    StreamMbs.Add(Util.Num(m.Groups["mbs"].Value));
                    double most = Util.Num(m.Groups["most"].Value);
                    if (double.IsNaN(StreamWaitMost) || most > StreamWaitMost) StreamWaitMost = most;
                }
            }
        }

        /// What a shader the run leaves out is, as far as known (the launcher's own choices and the AMD crash).
        public static string What(string hash)
        {
            switch (hash)
            {
                case "02384a60fda6f2d0": return "Clean-up of the decal memory (Foxhound always leaves it out, saves time)";
                case "731a39171b568298": return "Heat shimmer and light scattering in the air (Foxhound always leaves it out)";
                case "5dc3b25986622949":
                case "6f225b641c5b0708": return "Light in the water (setting “Water: No patches”)";
                case "f16876929fa64f9f": return "the AMD driver crashes on it";
                default: return "left out by you (More switches)";
            }
        }
    }

    /// One second as the layer reports it: its "frame times", card-clock and frame-rate lines.
    sealed class LayerRecord
    {
        public double Fps = double.NaN, MsFrame = double.NaN, PrepMs = double.NaN, CopyMs = double.NaN, CopyMb = double.NaN;
        public double TexMs = double.NaN, TexMb = double.NaN, GpuMs = double.NaN, BackMs = double.NaN, Draws = double.NaN;
        public double Dropped = double.NaN, Making = double.NaN;
        public double Frames = double.NaN, Median = double.NaN, P95 = double.NaN, P99 = double.NaN, Longest = double.NaN, Over50 = double.NaN, Over100 = double.NaN;
        public double CardBusy = double.NaN, BehindMs = double.NaN, StoodMs = double.NaN;
    }

    /// Follows the run's log: the layer's numbers, warnings, errors and crash lines.
    sealed class LogWatch
    {
        static readonly Regex Head = new Regex(@"^(?<time>\S+)\s+(?<level>TRACE|DEBUG|INFO|WARN|ERROR)\s+(?<body>.*)$");
        static readonly Regex Numbers = new Regex(@"0x[0-9a-fA-F]+|\b[0-9a-f]{16}\b|\d+(?:[.,]\d+)?");
        static readonly Regex Main = new Regex(@"(?<fps>[\d.]+) fps, (?<ms>[\d.]+) ms/frame \((?<prep>[\d.]+) preparing: copies (?<cms>[\d.]+) ms (?<cmb>[\d.]+) MB, textures (?<tms>[\d.]+) ms (?<tmb>[\d.]+) MB; (?<gpu>[\d.]+) on the GPU; (?<bms>[\d.]+) copying back (?<bmb>[\d.]+) MB\), (?<draws>[\d.]+) draws/frame, dropped (?<dropped>[\d.]+) without a host pipeline \((?<making>\d+) being made\)");
        static readonly Regex Times = new Regex(@"frame times: (?<n>\d+) frames, median (?<med>[\d.]+) ms, p95 (?<p95>[\d.]+), p99 (?<p99>[\d.]+), longest (?<long>[\d.]+); (?<o50>\d+) over 50 ms, (?<o100>\d+) over 100 ms");
        static readonly Regex Card = new Regex(@"the card's clock per frame: nothing of ours queued (?<idle>[\d.]+) ms \(the card about (?<busy>\d+)% busy by this count\), (?<behind>[\d.]+) ms of that while the submitting thread was working.*?the submitting thread stood waiting for the card (?<stood>[\d.]+) ms");
        static readonly Regex Lost = new Regex(@"device (was )?removed|DEVICE_REMOVED|DEVICE_HUNG|DEVICE_RESET|device lost|GetDeviceRemovedReason|0x887a000[567]", RegexOptions.IgnoreCase);

        public readonly string Path;
        readonly LogTail tail;
        LayerRecord pending, slow, lastQueued;
        DateTime lastTimesAt = DateTime.MinValue;
        public readonly Queue<LayerRecord> Records = new Queue<LayerRecord>();
        public string Header = "";
        public readonly List<string> Recent = new List<string>();
        public readonly List<LogLine> Messages = new List<LogLine>();
        public readonly Dictionary<string, int> Counts = new Dictionary<string, int>();
        public readonly List<string> Crash = new List<string>();
        public readonly GfxStats Gfx = new GfxStats();
        public int Lines, Errors, Warnings, RecordsSeen, MessageTotal;
        public int Keep = 30;   // seconds of the layer's lines kept until taken
        public bool Crashed, Panicked, DeviceLost, ErrorExit;
        int crashLeft, lastLevel = 1;

        public LogWatch(string path)
        {
            Path = path;
            tail = new LogTail(path, 48L << 20);
        }

        /// Reads what is new; the number of lines.
        public int Poll()
        {
            List<string> fresh = tail.ReadNew();
            foreach (string raw in fresh) Handle(Util.StripAnsi(raw));
            return fresh.Count;
        }

        void Handle(string line)
        {
            Lines++;
            Recent.Add(line);
            if (Recent.Count > 400) Recent.RemoveRange(0, Recent.Count - 300);
            if (Lines <= 3 && line.StartsWith("# launcher", StringComparison.Ordinal)) Header = line;
            Gfx.Line(line);

            Match m = Head.Match(line);
            int level = lastLevel;
            bool own = m.Success;
            if (own) level = m.Groups["level"].Value == "ERROR" ? 3 : m.Groups["level"].Value == "WARN" ? 2 : 1;
            lastLevel = level;

            // Crash lines: the layer's crash reporter, a Rust panic, an error at exit.
            bool crashLine = false;
            if (line.StartsWith("VIctory: ", StringComparison.Ordinal)) { Crashed = true; crashLeft = 60; crashLine = true; }
            else if (line.IndexOf("panicked at", StringComparison.Ordinal) >= 0) { Panicked = true; crashLeft = 25; crashLine = true; level = 3; }
            else if (line.StartsWith("Error: ", StringComparison.Ordinal)) { ErrorExit = true; crashLeft = 10; crashLine = true; level = 3; }
            if (level >= 2 && Lost.IsMatch(line)) { DeviceLost = true; crashLine = true; }
            if (crashLine || crashLeft > 0)
            {
                if (Crash.Count < 200) Crash.Add(line);
                if (!crashLine) crashLeft--;
            }

            if (own && level >= 2)
            {
                if (level == 3) Errors++;
                else Warnings++;
                string body = Numbers.Replace(m.Groups["body"].Value, "#");
                if (body.Length > 150) body = body.Substring(0, 150) + " …";
                string key = (level == 3 ? "Error: " : "Warning: ") + body;
                int n;
                Counts.TryGetValue(key, out n);
                Counts[key] = n + 1;
            }
            if (level >= 2 && (own || crashLine))
            {
                Messages.Add(new LogLine(line, level));
                MessageTotal++;
                if (Messages.Count > 600) Messages.RemoveRange(0, 100);
            }

            // The layer's lines: "frame times" and the card's clock every second (in that order), the frame-rate
            // line with the CPU and GPU times every 5 seconds; its values stand for the seconds until the next one.
            Match t = Times.Match(line);
            if (t.Success)
            {
                if (pending != null) Queue(pending);
                pending = new LayerRecord();
                pending.Frames = Util.Num(t.Groups["n"].Value);
                pending.Median = Util.Num(t.Groups["med"].Value);
                pending.P95 = Util.Num(t.Groups["p95"].Value);
                pending.P99 = Util.Num(t.Groups["p99"].Value);
                pending.Longest = Util.Num(t.Groups["long"].Value);
                pending.Over50 = Util.Num(t.Groups["o50"].Value);
                pending.Over100 = Util.Num(t.Groups["o100"].Value);
                // Frames over the time since the last such line (its time stamp); else estimated from the frame times.
                DateTime at;
                double span = double.NaN;
                if (own && DateTime.TryParse(m.Groups["time"].Value, Util.Inv, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out at))
                {
                    if (lastTimesAt != DateTime.MinValue) span = (at - lastTimesAt).TotalSeconds;
                    lastTimesAt = at;
                }
                if (double.IsNaN(span) || span < 0.5 || span > 120)
                {
                    double n = pending.Frames;
                    span = Math.Max(1.0, (pending.Longest + Math.Max(0, n - 1) * pending.Median) / 1000);
                }
                pending.Fps = pending.Frames / span;
                pending.MsFrame = pending.Fps > 0 ? 1000 / pending.Fps : double.NaN;
                if (slow != null) CopySlow(slow, pending);
                return;
            }
            Match c = Card.Match(line);
            if (c.Success)
            {
                if (pending == null) return;
                pending.CardBusy = Util.Num(c.Groups["busy"].Value);
                pending.BehindMs = Util.Num(c.Groups["behind"].Value);
                pending.StoodMs = Util.Num(c.Groups["stood"].Value);
                Queue(pending);
                pending = null;
                return;
            }
            Match f = Main.Match(line);
            if (f.Success)
            {
                var r = new LayerRecord();
                r.PrepMs = Util.Num(f.Groups["prep"].Value);
                r.CopyMs = Util.Num(f.Groups["cms"].Value);
                r.CopyMb = Util.Num(f.Groups["cmb"].Value);
                r.TexMs = Util.Num(f.Groups["tms"].Value);
                r.TexMb = Util.Num(f.Groups["tmb"].Value);
                r.GpuMs = Util.Num(f.Groups["gpu"].Value);
                r.BackMs = Util.Num(f.Groups["bms"].Value);
                r.Draws = Util.Num(f.Groups["draws"].Value);
                r.Dropped = Util.Num(f.Groups["dropped"].Value);
                r.Making = Util.Num(f.Groups["making"].Value);
                slow = r;
                // The second it closes was queued already: it gets these values too.
                if (lastQueued != null) CopySlow(r, lastQueued);
                if (pending != null) CopySlow(r, pending);
            }
        }

        /// The layer's statistics lines that come every second or every few seconds.
        public static bool Periodic(string line)
        {
            return line.Contains(" per frame") || line.Contains("frame times:") || line.Contains("card's clock") || Main.IsMatch(line)
                || line.Contains("so far") || line.Contains("since the start");
        }

        static void CopySlow(LayerRecord from, LayerRecord to)
        {
            to.PrepMs = from.PrepMs; to.CopyMs = from.CopyMs; to.CopyMb = from.CopyMb; to.TexMs = from.TexMs; to.TexMb = from.TexMb;
            to.GpuMs = from.GpuMs; to.BackMs = from.BackMs; to.Draws = from.Draws; to.Dropped = from.Dropped; to.Making = from.Making;
        }

        void Queue(LayerRecord r)
        {
            Records.Enqueue(r);
            lastQueued = r;
            RecordsSeen++;
            while (Records.Count > Keep) Records.Dequeue();
        }

        /// The newest run log written since `since` in the launcher's or the layer's log folder; null if none.
        public static string Find(DateTime since)
        {
            var dirs = new List<string> { Program.LogsDir };
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (Program.DefaultLogs) dirs.Add(System.IO.Path.Combine(local, "victory", "logs"));
            string best = null;
            DateTime bestTime = since.AddSeconds(-90);
            foreach (string dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Directory.Exists(dir)) continue;
                    foreach (string file in Directory.GetFiles(dir, "*.log"))
                    {
                        string name = System.IO.Path.GetFileName(file).ToLowerInvariant();
                        if (name.StartsWith("prepare") || name.StartsWith("get-d3d12")) continue;
                        DateTime written = File.GetLastWriteTime(file);
                        if (written > bestTime) { bestTime = written; best = file; }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return best;
        }
    }

    /// The game's process: CPU per thread, memory, disk and its exit code.
    sealed class ProcWatch : IDisposable
    {
        public readonly int Pid;
        public readonly string Name;
        readonly IntPtr handle;
        long lastCpu, lastSysIdle, lastSysTotal;
        ulong lastRead, lastWrite;
        DateTime lastAt = DateTime.MinValue;
        readonly Dictionary<int, TimeSpan> threadTimes = new Dictionary<int, TimeSpan>();
        readonly Dictionary<int, string> threadNames = new Dictionary<int, string>();
        public bool Exited;
        public uint ExitCode;
        public bool HasExitCode;

        ProcWatch(int pid, string name)
        {
            Pid = pid;
            Name = name;
            handle = Native.OpenProcess(Native.QueryLimited | Native.VmRead | Native.Synchronize, false, pid);
        }

        static readonly Dictionary<int, string> commandLines = new Dictionary<int, string>();

        /// The command line of a process (WMI); null if it cannot be read.
        public static string CommandLine(int pid)
        {
            string known;
            if (commandLines.TryGetValue(pid, out known)) return known;
            string found = null;
            try
            {
                using (var searcher = new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId = " + pid))
                using (ManagementObjectCollection all = searcher.Get())
                {
                    foreach (ManagementBaseObject o in all)
                    {
                        object v = o["CommandLine"];
                        if (v != null) found = v.ToString();
                        o.Dispose();
                    }
                }
            }
            catch (Exception) { }
            if (found == null) return null;   // (not kept: asked again at the next look)
            if (commandLines.Count > 500) commandLines.Clear();
            commandLines[pid] = found;
            return found;
        }

        /// How long a process has run, in seconds; -1 if Windows does not tell.
        static double AgeSeconds(Process p)
        {
            try { return (DateTime.Now - p.StartTime).TotalSeconds; }
            catch (Exception) { return -1; }
        }

        /// The running game ("victory.exe run ... --execute"); `preparing` tells whether shaders or pipelines are being made.
        public static ProcWatch FindGame(out bool preparing)
        {
            preparing = false;
            foreach (string name in Program.ProcessNames)
            {
                Process[] found = Process.GetProcessesByName(name);
                try
                {
                    foreach (Process p in found)
                    {
                        string cmd = CommandLine(p.Id);
                        // A command line Windows does not give: a process that ends at once (the warm-up makes
                        // pipelines in processes of about a second each; each was taken for a game session,
                        // 2026-12-01) or one of another user. Taken for the game once it has run 15 s; one whose
                        // start Windows does not tell either (it has ended meanwhile) is not: its number can go to
                        // another process at once, which the watch could not open (GL0KK stopped with "Access is
                        // denied" in "Building pipelines" after the update to 1.3, 2026-12-05).
                        if (cmd == null)
                        {
                            double age = AgeSeconds(p);
                            if (age < 15) continue;
                            return new ProcWatch(p.Id, name);
                        }
                        if (cmd.IndexOf(" run ", StringComparison.OrdinalIgnoreCase) >= 0 && cmd.IndexOf("--execute", StringComparison.OrdinalIgnoreCase) >= 0)
                            return new ProcWatch(p.Id, name);
                        if (cmd.IndexOf(" shaders", StringComparison.OrdinalIgnoreCase) >= 0 || cmd.IndexOf(" warm", StringComparison.OrdinalIgnoreCase) >= 0)
                            preparing = true;
                    }
                }
                finally { foreach (Process p in found) p.Dispose(); }
            }
            return null;
        }

        public void Sample(Sample s)
        {
            DateTime now = DateTime.UtcNow;
            double seconds = lastAt == DateTime.MinValue ? 0 : (now - lastAt).TotalSeconds;
            if (handle != IntPtr.Zero && Native.WaitForSingleObject(handle, 0) == 0)
            {
                Exited = true;
                uint code;
                if (Native.GetExitCodeProcess(handle, out code)) { ExitCode = code; HasExitCode = true; }
                return;
            }
            if (handle == IntPtr.Zero)
            {
                // (A process Windows does not let us open, e.g. another one that got the number, throws
                // "Access is denied" here: taken as ended, not as an error of GL0KK's.)
                try { using (Process p = Process.GetProcessById(Pid)) if (p.HasExited) { Exited = true; return; } }
                catch (Exception) { Exited = true; return; }
            }

            long idle, kernel, user;
            if (Native.GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                if (lastSysTotal > 0 && total > lastSysTotal)
                    s.CpuSystem = 100.0 * (1 - (double)(idle - lastSysIdle) / (total - lastSysTotal));
                lastSysIdle = idle;
                lastSysTotal = total;
            }
            if (handle != IntPtr.Zero)
            {
                long created, ended, k, u;
                if (Native.GetProcessTimes(handle, out created, out ended, out k, out u))
                {
                    if (seconds > 0) s.ProcCores = (k + u - lastCpu) / 1e7 / seconds;
                    lastCpu = k + u;
                }
                Native.MemoryCounters mem;
                if (Native.GetProcessMemoryInfo(handle, out mem, (uint)Marshal.SizeOf(typeof(Native.MemoryCounters))))
                {
                    s.RamProcMb = mem.WorkingSetSize.ToUInt64() / 1048576.0;
                    s.CommitProcMb = mem.PrivateUsage.ToUInt64() / 1048576.0;
                }
                Native.IoCounters io;
                if (Native.GetProcessIoCounters(handle, out io))
                {
                    if (seconds > 0)
                    {
                        s.ReadMBs = (io.ReadBytes - lastRead) / 1048576.0 / seconds;
                        s.WriteMBs = (io.WriteBytes - lastWrite) / 1048576.0 / seconds;
                    }
                    lastRead = io.ReadBytes;
                    lastWrite = io.WriteBytes;
                }
            }
            var system = new Native.MemoryStatus();
            system.Length = (uint)Marshal.SizeOf(typeof(Native.MemoryStatus));
            if (Native.GlobalMemoryStatusEx(ref system))
            {
                s.SysCommitLimitMb = system.TotalPageFile / 1048576.0;
                s.SysCommitMb = (system.TotalPageFile - system.AvailPageFile) / 1048576.0;
                s.AvailMb = system.AvailPhys / 1048576.0;
            }

            // Threads: CPU time since the last second, 100 % being one whole core.
            var pct = new List<KeyValuePair<string, double>>();
            var seen = new HashSet<int>();
            try
            {
                using (Process p = Process.GetProcessById(Pid))
                {
                    foreach (ProcessThread t in p.Threads)
                    {
                        try
                        {
                            int id = t.Id;
                            TimeSpan time = t.TotalProcessorTime;
                            seen.Add(id);
                            TimeSpan before;
                            if (seconds > 0 && threadTimes.TryGetValue(id, out before))
                            {
                                double used = (time - before).TotalSeconds / seconds * 100;
                                if (used > 0.5)
                                {
                                    string name;
                                    if (!threadNames.TryGetValue(id, out name) || name.Length == 0)
                                    {
                                        name = Native.ThreadName(id);
                                        threadNames[id] = name;
                                    }
                                    pct.Add(new KeyValuePair<string, double>(name.Length > 0 ? name : "Thread " + id, Math.Min(100, used)));
                                }
                            }
                            threadTimes[id] = time;
                        }
                        catch (Exception) { }
                        finally { t.Dispose(); }
                    }
                }
            }
            catch (Exception) { }
            foreach (int gone in threadTimes.Keys.Where(id => !seen.Contains(id)).ToList()) { threadTimes.Remove(gone); threadNames.Remove(gone); }
            pct.Sort((a, b) => b.Value.CompareTo(a.Value));
            s.Threads = pct.Take(10).ToList();
            if (pct.Count > 0) { s.TopPct = pct[0].Value; s.TopName = pct[0].Key; }
            else if (seconds > 0) s.TopPct = 0;
            lastAt = now;
        }

        /// The main window of the game, for placing the overlay on its screen.
        public IntPtr Window()
        {
            try { using (Process p = Process.GetProcessById(Pid)) return p.MainWindowHandle; }
            catch (Exception) { return IntPtr.Zero; }
        }

        // The layer adds its numbers to the game window's title each second it shows frames, whatever the log level
        // (host.rs): "<title> | VIctory 30 fps 33.4 ms/frame 1534 draws/frame". The text is set by a thread of the layer
        // that waits for the window's thread, so a title that stops changing means no news, not no frames.
        static readonly Regex TitleNumbers = new Regex(@"\| VIctory (?<fps>[\d.]+) fps (?<ms>[\d.]+) ms/frame (?<draws>[\d.]+) draws/frame");
        IntPtr titleWindow, titleHook;
        Native.WinEventProc onTitle;   // held while the hook is set
        DateTime titleChangedAt;
        int titleChanges;

        /// Follows the changes of the game's title (call on the window thread: the events come through its message loop).
        public void FollowTitle()
        {
            if (titleHook != IntPtr.Zero) return;
            onTitle = TitleChanged;
            // EVENT_OBJECT_NAMECHANGE of this process only, out of context.
            try { titleHook = Native.SetWinEventHook(0x800C, 0x800C, IntPtr.Zero, onTitle, (uint)Pid, 0, 0); }
            catch (Exception) { titleHook = IntPtr.Zero; }
        }

        void TitleChanged(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || child != 0 || hwnd == IntPtr.Zero) return;   // the window itself, not a part of it
            if (hwnd != titleWindow)
            {
                if (!TitleNumbers.IsMatch(Native.WindowText(hwnd))) return;
                titleWindow = hwnd;
            }
            titleChangedAt = DateTime.Now;
            titleChanges++;
        }

        /// The layer's frame rate, frame time and draws per frame from the game's title; false if it has none.
        /// `still`: seconds since the title last changed (0 when Windows does not report the changes).
        public bool Title(out double fps, out double ms, out double draws, out double still)
        {
            fps = ms = draws = double.NaN;
            still = 0;
            Match m = titleWindow != IntPtr.Zero && Native.IsWindow(titleWindow) ? TitleNumbers.Match(Native.WindowText(titleWindow)) : Match.Empty;
            if (!m.Success)
            {
                titleWindow = FindTitle();
                if (titleWindow == IntPtr.Zero) return false;
                m = TitleNumbers.Match(Native.WindowText(titleWindow));
                if (!m.Success) return false;
            }
            fps = Util.Num(m.Groups["fps"].Value);
            ms = Util.Num(m.Groups["ms"].Value);
            draws = Util.Num(m.Groups["draws"].Value);
            if (titleChanges > 0) still = (DateTime.Now - titleChangedAt).TotalSeconds;
            return !double.IsNaN(fps);
        }

        /// The window of this process whose title carries the layer's numbers.
        IntPtr FindTitle()
        {
            IntPtr found = IntPtr.Zero;
            int pid = Pid;
            try
            {
                Native.EnumWindows(delegate(IntPtr hwnd, IntPtr param)
                {
                    int owner;
                    Native.GetWindowThreadProcessId(hwnd, out owner);
                    if (owner != pid || !TitleNumbers.IsMatch(Native.WindowText(hwnd))) return true;
                    found = hwnd;
                    return false;
                }, IntPtr.Zero);
            }
            catch (Exception) { }
            return found;
        }

        public void Dispose()
        {
            if (titleHook != IntPtr.Zero) { Native.UnhookWinEvent(titleHook); titleHook = IntPtr.Zero; }
            if (handle != IntPtr.Zero) Native.CloseHandle(handle);
        }

        /// An exit code in words.
        public static string ExitText(uint code)
        {
            switch (code)
            {
                case 0: return "0 – ended normally";
                case 1: return "1 – ended with an error (see the line “Error:”)";
                case 101: return "101 – Rust panic in the layer";
                case 0xC0000005: return "0xC0000005 – access violation (crash)";
                case 0xC0000409: return "0xC0000409 – immediate abort (__fastfail / stack buffer)";
                case 0xC00000FD: return "0xC00000FD – stack overflow";
                case 0xC0000374: return "0xC0000374 – heap corrupted";
                case 0xC000001D: return "0xC000001D – illegal CPU instruction";
                case 0xC0000094: return "0xC0000094 – integer division by zero";
                case 0xC0000017: return "0xC0000017 – out of memory";
                case 0xC0000135: return "0xC0000135 – a DLL is missing";
                case 0xC0000142: return "0xC0000142 – a DLL failed to start";
                case 0xC000013A: return "0xC000013A – ended by Ctrl+C or by closing the console";
                case 0x80000003: return "0x80000003 – breakpoint (deliberate abort)";
                case 0xE06D7363: return "0xE06D7363 – unhandled C++ exception";
                case 0x887A0005: return "0x887A0005 – graphics device removed (DEVICE_REMOVED)";
                case 0x887A0006: return "0x887A0006 – graphics device hung (DEVICE_HUNG)";
                case 0x887A0007: return "0x887A0007 – graphics device reset (DEVICE_RESET)";
                default: return "0x" + code.ToString("X8", Util.Inv) + " (" + unchecked((int)code).ToString(Util.Inv) + ")";
            }
        }

        public static bool Bad(uint code) { return code != 0 && code != 0xC000013A; }
    }

    /// Windows' own records of crashes and driver resets in a span of time.
    static class EventScan
    {
        public static List<string> Between(DateTime from, DateTime to)
        {
            var found = new List<string>();
            string a = from.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", Util.Inv);
            string b = to.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", Util.Inv);
            string time = "TimeCreated[@SystemTime>='" + a + "' and @SystemTime<='" + b + "']";
            Query(found, "Application", "*[System[(EventID=1000 or EventID=1001 or EventID=1002) and " + time + "]]", true);
            Query(found, "System", "*[System[(EventID=4101 or EventID=4097 or EventID=14) and " + time + "]]", false);
            return found;
        }

        static void Query(List<string> found, string log, string xpath, bool onlyOurs)
        {
            try
            {
                var query = new EventLogQuery(log, PathType.LogName, xpath);
                using (var reader = new EventLogReader(query))
                {
                    for (EventRecord r = reader.ReadEvent(); r != null; r = reader.ReadEvent())
                    {
                        using (r)
                        {
                            string text = "";
                            try { text = r.FormatDescription() ?? ""; }
                            catch (Exception) { }
                            if (text.Length == 0)
                                try { text = string.Join(" | ", r.Properties.Select(p => Convert.ToString(p.Value, Util.Inv)).ToArray()); }
                                catch (Exception) { }
                            if (onlyOurs && text.IndexOf("victory", StringComparison.OrdinalIgnoreCase) < 0 && text.IndexOf("LiveKernelEvent", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (!onlyOurs && r.Id == 14 && text.IndexOf("amd", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            text = Regex.Replace(text, @"\s+", " ").Trim();
                            if (text.Length > 700) text = text.Substring(0, 700) + " …";
                            string when = r.TimeCreated.HasValue ? r.TimeCreated.Value.ToString("HH:mm:ss", Util.Inv) : "?";
                            found.Add(when + "  " + log + " / " + r.ProviderName + " (ID " + r.Id + "): " + text);
                        }
                    }
                }
            }
            catch (Exception ex) { found.Add("(" + log + ": events not readable – " + ex.Message + ")"); }
        }
    }

    /// The layer's crash log (%LOCALAPPDATA%\victory\data*\<title>\crashes.log): its entries of one process.
    static class CrashLog
    {
        public static List<string> Of(int pid)
        {
            var lines = new List<string>();
            try
            {
                if (!Directory.Exists(Program.DataRoot)) return lines;
                foreach (string data in Directory.GetDirectories(Program.DataRoot, "data*"))
                {
                    foreach (string title in Directory.GetDirectories(data))
                    {
                        string file = Path.Combine(title, "crashes.log");
                        if (!File.Exists(file)) continue;
                        bool inside = false;
                        foreach (string line in Util.ReadLinesShared(file))
                        {
                            if (line.StartsWith("unix time ", StringComparison.Ordinal))
                                inside = line.EndsWith("process " + pid, StringComparison.Ordinal);
                            if (inside && lines.Count < 150) lines.Add(line);
                        }
                    }
                }
            }
            catch (Exception) { }
            return lines;
        }
    }

    /// Foxhound's own settings (launcher.ini: sorted key=value lines, UTF-8 without BOM, as Foxhound writes them).
    /// Only "log" and "profile" are ever changed here, one line each; every other line stays as it was.
    static class LauncherSettings
    {
        /// A setting as Foxhound saved it ("" if unset).
        public static string Get(string key)
        {
            try
            {
                if (!File.Exists(Program.LauncherIni)) return "";
                string line = File.ReadAllLines(Program.LauncherIni, Encoding.UTF8).FirstOrDefault(l => l.StartsWith(key + "=", StringComparison.Ordinal));
                return line == null ? "" : line.Substring(key.Length + 1);
            }
            catch (Exception) { return ""; }
        }

        /// Foxhound's "Log" is "Warnings only": the layer then leaves its frame lines out.
        public static bool LogWarn() { return Get("log") == "warn"; }

        /// Whether Foxhound's window is open (its single-instance mutex). It keeps its settings in memory and would
        /// save them over a change made here.
        public static bool Open()
        {
            try
            {
                Mutex m;
                if (!Mutex.TryOpenExisting("FoxhoundLauncher-7c1e", out m)) return false;
                m.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException) { return true; }
            catch (Exception) { return false; }
        }

        /// Sets one setting (a value without line breaks or backslashes). False if the file could not be written.
        public static bool Set(string key, string value)
        {
            try
            {
                List<string> lines = File.Exists(Program.LauncherIni) ? File.ReadAllLines(Program.LauncherIni, Encoding.UTF8).ToList() : new List<string>();
                string line = key + "=" + value;
                int at = lines.FindIndex(l => l.StartsWith(key + "=", StringComparison.Ordinal));
                if (at >= 0) lines[at] = line;
                else
                {
                    int before = lines.FindIndex(l => string.CompareOrdinal(l, line) > 0);
                    lines.Insert(before < 0 ? lines.Count : before, line);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(Program.LauncherIni));
                File.WriteAllLines(Program.LauncherIni, lines.ToArray(), new UTF8Encoding(false));
                return true;
            }
            catch (Exception) { return false; }
        }

        /// "log=warn" becomes "log=full".
        public static bool SetLogFull() { return LogWarn() && Set("log", "full"); }
    }

    /// How long and how well one save was played, from the history.
    sealed class SaveStats
    {
        public int Sessions, Crashes;
        public double Seconds, FpsSeconds, FpsSum;
        public DateTime Last = DateTime.MinValue;
        public double Fps { get { return FpsSeconds > 0 ? FpsSum / FpsSeconds : double.NaN; } }
    }

    /// Foxhound's four profiles as saves ("Spielstände"): each has a data folder of its own under %LOCALAPPDATA%\victory
    /// (profile 1 the folder every earlier version used) with the title's storage. verlauf.csv beside the reports holds
    /// one line per session, and a line "Archiv" where a profile started again without a save.
    static class Saves
    {
        public const int Count = 4;
        const string Head = "Art;Profil;Start;Ende;Dauer_s;Spielzeit_s;FPS_Sekunden;FPS_Mittel;FPS_1Prozent;Ergebnis;Datei";
        static readonly Regex Tag = new Regex(@"(?:^|\s)VICTORY_GAMERTAG=Player (?<n>[1-4])(?=\s|$)");
        // Reports in English (since 2026-12-02) and the German ones before them.
        static readonly Regex ReportSession = new Regex(@"^(?:Sitzung|Session):\s+(?<start>\d{2}\.\d{2}\.\d{4} \d{2}:\d{2}:\d{2}|\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}) – \d{2}:\d{2}:\d{2} \((?<len>[\d:]+)\)");
        static readonly Regex ReportPlay = new Regex(@"^== (?:Bildrate \(ab dem ersten 3D-Bild nach [\d:]+, (?<n>\d+) Sekunden Spielzeit\)|Frame rate \(from the first 3D frame after [\d:]+, (?<n>\d+) seconds of play\))");
        static readonly Regex ReportFps = new Regex(@"^(?:FPS je Sekunde: Median \S+ · Durchschnitt (?<avg>[\d.,]+) · schlechtestes 1 % (?<low>[\d.,]+)|FPS per second: median \S+ · average (?<en>[\d.,]+) · worst 1 % (?<enlow>[\d.,]+))");
        static readonly Regex ReportSave = new Regex(@"^(?:Spielstand|Save):\s+(?<n>[1-4])\b");

        public static string HistoryPath { get { return Path.Combine(Program.OutDir, "verlauf.csv"); } }
        public static string ArchiveRoot { get { return Path.Combine(Program.DataRoot, "archiv"); } }

        public static string Folder(int n) { return Path.Combine(Program.DataRoot, n == 1 ? "data" : "data-profile" + n.ToString(Util.Inv)); }

        /// Whether profile `n` holds a save: a file in a title's storage folder (when that cannot be told: yes).
        public static bool Used(int n)
        {
            try
            {
                string data = Folder(n);
                if (!Directory.Exists(data)) return false;
                foreach (string title in Directory.GetDirectories(data))
                {
                    string storage = Path.Combine(title, "storage");
                    if (Directory.Exists(storage) && Directory.EnumerateFiles(storage, "*", SearchOption.AllDirectories).Any()) return true;
                }
                return false;
            }
            catch (Exception) { return true; }
        }

        /// The profile Foxhound starts next ("profile" in its settings; 1 if unset).
        public static int Chosen()
        {
            int n;
            return int.TryParse(LauncherSettings.Get("profile"), NumberStyles.None, Util.Inv, out n) && n >= 1 && n <= Count ? n : 1;
        }

        /// The profile a session ran with: by the launcher's first log line (no gamertag there: profile 1), else the one
        /// chosen when the game started (0: not known).
        public static int Of(Session s)
        {
            if (s.Log != null && s.Log.Header.Contains("switches:"))
            {
                Match m = Tag.Match(s.Log.Header);
                return m.Success ? m.Groups["n"].Value[0] - '0' : 1;
            }
            return s.Profile;
        }

        /// The numbers of profiles 1 to 4 (index 0 unused). The first time, the history is made from the reports so far.
        public static SaveStats[] Stats()
        {
            var stats = new SaveStats[Count + 1];
            for (int i = 0; i <= Count; i++) stats[i] = new SaveStats();
            if (!File.Exists(HistoryPath)) Import();
            try
            {
                foreach (string line in Util.ReadLinesShared(HistoryPath))
                {
                    string[] c = line.Split(';');
                    int n;
                    if (c.Length < 11 || !int.TryParse(c[1], NumberStyles.None, Util.Inv, out n) || n < 1 || n > Count) continue;
                    if (c[0] == "Archiv") { stats[n] = new SaveStats(); continue; }
                    if (c[0] != "Sitzung") continue;
                    SaveStats st = stats[n];
                    st.Sessions++;
                    double seconds = Util.Num(c[4]), fpsSeconds = Util.Num(c[6]), fps = Util.Num(c[7]);
                    if (!double.IsNaN(seconds)) st.Seconds += seconds;
                    if (!double.IsNaN(fps) && fpsSeconds > 0) { st.FpsSeconds += fpsSeconds; st.FpsSum += fps * fpsSeconds; }
                    if (c[9] == "absturz") st.Crashes++;
                    DateTime end;
                    if (DateTime.TryParseExact(c[3], "yyyy-MM-dd HH:mm:ss", Util.Inv, DateTimeStyles.None, out end) && end > st.Last) st.Last = end;
                }
            }
            catch (Exception) { }
            return stats;
        }

        /// Adds a finished session to the history.
        public static void Record(Session s)
        {
            int n = Of(s);
            if (n < 1 || n > Count) return;
            List<Sample> play = s.Samples.Where(x => x.Play).ToList();
            // The frames on the screen (with frame generation more than the game's own; Shown is 1 without).
            List<double> fps = (play.Count > 0 ? play : s.Samples).Select(x => x.Fps * x.Shown).Where(v => !double.IsNaN(v)).ToList();
            DateTime end = s.Ended ? s.End : DateTime.Now;
            Append(Line("Sitzung", n, s.Start, end, (end - s.Start).TotalSeconds, play.Count, fps.Count,
                fps.Count > 0 ? fps.Average() : double.NaN, Util.Percentile(fps, 0.01), s.Bad ? "absturz" : "ok", Path.GetFileName(s.ReportPath)));
        }

        /// Moves profile `n`'s data folder under %LOCALAPPDATA%\victory\archiv (nothing is deleted); its numbers start
        /// again. Null if it could not be moved (`error`), else the folder it went to ("" when there was none).
        public static string Archive(int n, out string error)
        {
            error = null;
            string from = Folder(n), to = "";
            try
            {
                if (Directory.Exists(from))
                {
                    Directory.CreateDirectory(ArchiveRoot);
                    to = Path.Combine(ArchiveRoot, Path.GetFileName(from) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", Util.Inv));
                    Directory.Move(from, to);
                }
            }
            catch (Exception ex) { error = ex.Message; return null; }
            Restart(n, to.Length > 0 ? Path.GetFileName(to) : "");
            return to;
        }

        /// Starts profile `n`'s numbers again (its folder holds no save, or was put away).
        public static void Restart(int n, string archived)
        {
            DateTime now = DateTime.Now;
            Append(Line("Archiv", n, now, now, 0, 0, 0, double.NaN, double.NaN, "", archived));
        }

        /// "45 min", "3 h 05 min".
        public static string Span(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 60) return "< 1 min";
            int minutes = (int)(seconds / 60);
            return minutes < 60 ? minutes.ToString(Util.Inv) + " min" : (minutes / 60).ToString(Util.Inv) + " h " + (minutes % 60).ToString("00", Util.Inv) + " min";
        }

        /// "heute 12:22", "gestern 20:15", "28.11. 20:15".
        public static string When(DateTime t)
        {
            string clock = t.ToString("HH:mm", Util.Inv);
            if (t.Date == DateTime.Today) return "today " + clock;
            if (t.Date == DateTime.Today.AddDays(-1)) return "yesterday " + clock;
            return t.ToString("dd.MM.", Util.Inv) + " " + clock;
        }

        /// One save in words.
        public static string Describe(SaveStats s)
        {
            if (s.Sessions == 0) return "not measured yet";
            return Span(s.Seconds) + " played, " + s.Sessions + "× started" + (double.IsNaN(s.Fps) ? "" : ", avg " + Util.F(s.Fps, 1) + " FPS") + ", last " + When(s.Last);
        }

        static string Line(string kind, int n, DateTime start, DateTime end, double seconds, int playSeconds, int fpsSeconds, double fps, double low, string result, string file)
        {
            Func<double, string> num = v => double.IsNaN(v) ? "" : v.ToString("0.0", Util.Inv);
            return string.Join(";", new[] {
                kind, n.ToString(Util.Inv), start.ToString("yyyy-MM-dd HH:mm:ss", Util.Inv), end.ToString("yyyy-MM-dd HH:mm:ss", Util.Inv),
                Math.Round(Math.Max(0, seconds)).ToString(Util.Inv), playSeconds.ToString(Util.Inv), fpsSeconds.ToString(Util.Inv), num(fps), num(low),
                result, (file ?? "").Replace(";", ",") });
        }

        static void Append(string line)
        {
            try
            {
                Directory.CreateDirectory(Program.OutDir);
                bool fresh = !File.Exists(HistoryPath);
                File.AppendAllText(HistoryPath, (fresh ? Head + "\r\n" : "") + line + "\r\n", new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        /// The history from the reports so far (only when there is none yet).
        static void Import()
        {
            try
            {
                var found = new List<KeyValuePair<DateTime, string>>();
                if (Directory.Exists(Program.OutDir))
                    foreach (string file in Directory.GetFiles(Program.OutDir, "bericht-*.txt"))
                    {
                        DateTime start;
                        string line = FromReport(file, out start);
                        if (line != null) found.Add(new KeyValuePair<DateTime, string>(start, line));
                    }
                Directory.CreateDirectory(Program.OutDir);
                var lines = new List<string> { Head };
                lines.AddRange(found.OrderBy(kv => kv.Key).Select(kv => kv.Value));
                File.WriteAllLines(HistoryPath, lines.ToArray(), new UTF8Encoding(false));
            }
            catch (Exception) { }
        }

        /// A history line from a report (null if it does not tell which save it was).
        static string FromReport(string file, out DateTime start)
        {
            start = DateTime.MinValue;
            double length = double.NaN, fps = double.NaN, low = double.NaN;
            int profile = 0, play = 0;
            bool crash = false;
            foreach (string l in Util.ReadLinesShared(file))
            {
                Match m;
                if ((m = ReportSession.Match(l)).Success)
                {
                    DateTime.TryParseExact(m.Groups["start"].Value, new[] { "dd.MM.yyyy HH:mm:ss", "yyyy-MM-dd HH:mm:ss" }, Util.Inv, DateTimeStyles.None, out start);
                    length = Clock(m.Groups["len"].Value);
                }
                else if (l.StartsWith("Ergebnis:", StringComparison.Ordinal) || l.StartsWith("Result:", StringComparison.Ordinal)) crash = l.Contains("ABSTURZ") || l.Contains("CRASH");
                else if ((m = ReportSave.Match(l)).Success) profile = m.Groups["n"].Value[0] - '0';
                else if ((l.StartsWith("Schalter:", StringComparison.Ordinal) || l.StartsWith("Switches:", StringComparison.Ordinal)) && profile == 0) { m = Tag.Match(l); profile = m.Success ? m.Groups["n"].Value[0] - '0' : 1; }
                else if ((m = ReportPlay.Match(l)).Success) play = int.Parse(m.Groups["n"].Value, Util.Inv);
                else if ((m = ReportFps.Match(l)).Success)
                {
                    if (m.Groups["avg"].Success) { fps = German(m.Groups["avg"].Value); low = German(m.Groups["low"].Value); }
                    else { fps = Util.Num(m.Groups["en"].Value.Replace(",", "")); low = Util.Num(m.Groups["enlow"].Value.Replace(",", "")); }
                }
            }
            if (start == DateTime.MinValue || profile == 0 || double.IsNaN(length)) return null;
            int fpsSeconds = double.IsNaN(fps) ? 0 : play > 0 ? play : (int)length;
            return Line("Sitzung", profile, start, start.AddSeconds(length), length, play, fpsSeconds, fps, low, crash ? "absturz" : "ok", Path.GetFileName(file));
        }

        static double Clock(string text)
        {
            double total = 0;
            foreach (string part in text.Split(':'))
            {
                int v;
                if (!int.TryParse(part, NumberStyles.None, Util.Inv, out v)) return double.NaN;
                total = total * 60 + v;
            }
            return total;
        }

        static double German(string text) { return Util.Num(text.Replace(".", "").Replace(",", ".")); }
    }

    /// One run of the game, from its start to its end: samples, record file and what was found.
    sealed class Session : IDisposable
    {
        public readonly DateTime Start = DateTime.Now;
        public DateTime End;
        public readonly int Pid;
        public readonly string ProcessName;
        public readonly List<Sample> Samples = new List<Sample>();
        public LogWatch Log;
        public bool Ended, Finished, MonitorClosed, HasExitCode;
        public uint ExitCode;
        public List<string> Events = new List<string>();
        public List<string> CrashFile = new List<string>();
        public readonly string CsvPath, ReportPath;
        public readonly Dictionary<string, double[]> ThreadStats = new Dictionary<string, double[]>();
        /// Per other program: the most commit, RAM and card memory seen, and its CPU added up over the readings.
        public readonly Dictionary<string, double[]> Others = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
        public int OtherReadings;
        public double OthersCommitMax, OthersCardMax, OthersCores;

        public void AddOthers(List<OtherNow> now)
        {
            if (now.Count == 0) return;
            OtherReadings++;
            foreach (OtherNow o in now)
            {
                double[] a;
                if (!Others.TryGetValue(o.Name, out a)) { a = new double[4]; Others[o.Name] = a; }
                a[0] = Math.Max(a[0], o.CommitMb);
                a[1] = Math.Max(a[1], o.RamMb);
                a[2] = Math.Max(a[2], o.CardMb);
                a[3] += o.Cores;
            }
            OthersCommitMax = Math.Max(OthersCommitMax, now.Sum(o => o.CommitMb));
            OthersCardMax = Math.Max(OthersCardMax, now.Sum(o => o.CardMb));
            OthersCores += now.Sum(o => o.Cores);
        }
        public int PlaySeconds, TitleSeconds;   // TitleSeconds: seconds whose frame rate came from the game's title
        /// The clock the log's times are told against: the session's start, or the log's first line (--selftest).
        public DateTime TimeBase = DateTime.MinValue;

        /// Seconds since the session started for a time of the log (UTC).
        public double Rel(DateTime utc)
        {
            if (utc == DateTime.MinValue) return 0;
            return (utc.ToLocalTime() - (TimeBase != DateTime.MinValue ? TimeBase : Start)).TotalSeconds;
        }
        public int Profile;   // the save (Foxhound profile) chosen when the game started; the log's first line tells for sure
        double lastRecordT = double.NaN;
        StreamWriter csv;

        public Session(int pid, string name, bool record)
        {
            Pid = pid;
            ProcessName = name;
            string stamp = Start.ToString("yyyyMMdd-HHmmss", Util.Inv);
            CsvPath = Path.Combine(Program.OutDir, "sitzung-" + stamp + ".csv");
            ReportPath = Path.Combine(Program.OutDir, "bericht-" + stamp + ".txt");
            if (!record) return;
            try
            {
                csv = new StreamWriter(CsvPath, false, new UTF8Encoding(true));
                csv.WriteLine(string.Join(";", Columns));
            }
            catch (Exception) { csv = null; }
        }

        static readonly string[] Columns =
        {
            "Uhrzeit", "Sekunde", "FPS", "ms_pro_Frame", "Median_ms", "p95_ms", "p99_ms", "laengster_ms", "ueber_50ms", "ueber_100ms",
            "Vorbereiten_ms", "Kopien_ms", "Kopien_MB", "Texturen_ms", "Texturen_MB", "GPU_ms", "Zurueckkopieren_ms", "Draws",
            "ohne_Pipeline", "Pipelines_in_Arbeit", "Karte_beschaeftigt_Prozent", "Karte_wartet_auf_uns_ms", "Submit_wartet_auf_Karte_ms",
            "CPU_gesamt_Prozent", "victory_Kerne", "heissester_Thread", "heissester_Thread_Prozent", "GPU_Prozent", "GPU_3D_Prozent",
            "GPU_Compute_Prozent", "GPU_Copy_Prozent", "VRAM_Prozess_MB", "GPU_geteilt_MB", "VRAM_Karte_MB", "RAM_Prozess_MB",
            "zugesichert_Prozess_MB", "Commit_System_MB", "Commit_Grenze_MB", "Lesen_MB_s", "Schreiben_MB_s", "Engpass", "Markierung", "FPS_Quelle", "RAM_frei_MB", "Auslagerung_MB_s",
            "VRAM_von_Windows_MB", "Texturen_Platz",
        };

        static string C(double v, int digits) { return double.IsNaN(v) || double.IsInfinity(v) ? "" : v.ToString("F" + digits, Util.De); }

        static string Row(Sample s)
        {
            string[] cells =
            {
                s.At.ToString("HH:mm:ss", Util.Inv), C(s.T, 0), C(s.Fps, 1), C(s.MsFrame, 1), C(s.Median, 1), C(s.P95, 1), C(s.P99, 1), C(s.Longest, 1),
                C(s.Over50, 0), C(s.Over100, 0), C(s.PrepMs, 1), C(s.CopyMs, 1), C(s.CopyMb, 1), C(s.TexMs, 1), C(s.TexMb, 1), C(s.GpuMs, 1),
                C(s.BackMs, 1), C(s.Draws, 0), C(s.Dropped, 0), C(s.Making, 0), C(s.CardBusy, 0), C(s.BehindMs, 1), C(s.StoodMs, 1),
                C(s.CpuSystem, 0), C(s.ProcCores, 2), s.TopName.Replace(";", ","), C(s.TopPct, 0), C(s.Gpu, 0), C(s.Gpu3D, 0),
                C(s.GpuCompute, 0), C(s.GpuCopy, 0), C(s.VramProcMb, 0), C(s.SharedMb, 0), C(s.VramCardMb, 0), C(s.RamProcMb, 0),
                C(s.CommitProcMb, 0), C(s.SysCommitMb, 0), C(s.SysCommitLimitMb, 0), C(s.ReadMBs, 1), C(s.WriteMBs, 1), s.Limit,
                (s.Mark ?? "").Replace(";", ","), s.FpsFrom, C(s.AvailMb, 0), C(s.PageInMBs, 1),
                C(s.BudgetMb, 0), s.Room,
            };
            return string.Join(";", cells);
        }

        /// Puts the layer's newest second into `s`. A gap of two seconds or more during play is a standing picture.
        public void TakeLayer(Sample s)
        {
            if (Log == null) return;
            s.BudgetMb = Log.Gfx.BudgetNow;
            s.Room = Log.Gfx.Looks.Count == 0 ? "" : Log.Gfx.NoRoomNow ? "voll" : "ok";
            if (Log.Records.Count == 0)
            {
                if (!double.IsNaN(lastRecordT) && s.T - lastRecordT >= 2 && s.T - lastRecordT < 30) s.Fps = 0;
                return;
            }
            LayerRecord last = null;
            double over50 = 0, over100 = 0, longest = double.NaN;
            while (Log.Records.Count > 0)
            {
                LayerRecord r = Log.Records.Dequeue();
                if (!double.IsNaN(r.Over50)) over50 += r.Over50;
                if (!double.IsNaN(r.Over100)) over100 += r.Over100;
                if (!double.IsNaN(r.Longest) && (double.IsNaN(longest) || r.Longest > longest)) longest = r.Longest;
                last = r;
            }
            s.Fps = last.Fps; s.MsFrame = last.MsFrame; s.Median = last.Median; s.P95 = last.P95; s.P99 = last.P99; s.Longest = longest;
            s.Over50 = over50; s.Over100 = over100; s.PrepMs = last.PrepMs; s.CopyMs = last.CopyMs; s.CopyMb = last.CopyMb;
            s.TexMs = last.TexMs; s.TexMb = last.TexMb; s.GpuMs = last.GpuMs; s.BackMs = last.BackMs; s.Draws = last.Draws;
            s.Dropped = last.Dropped; s.Making = last.Making; s.CardBusy = last.CardBusy; s.BehindMs = last.BehindMs; s.StoodMs = last.StoodMs;
            lastRecordT = s.T;
        }

        public void Add(Sample s)
        {
            Samples.Add(s);
            if (s.Play)
            {
                PlaySeconds++;
                foreach (var t in s.Threads)
                {
                    double[] a;
                    if (!ThreadStats.TryGetValue(t.Key, out a)) { a = new double[2]; ThreadStats[t.Key] = a; }
                    a[0] += t.Value;
                    a[1] = Math.Max(a[1], t.Value);
                }
            }
            if (csv == null) return;
            try
            {
                csv.WriteLine(Row(s));
                if (Samples.Count % 10 == 0) csv.Flush();
            }
            catch (Exception) { }
        }

        /// Marks this moment (the user saw something) with a note.
        public void Mark(string note)
        {
            if (Samples.Count == 0) return;
            Sample last = Samples[Samples.Count - 1];
            last.Mark = string.IsNullOrEmpty(last.Mark) ? note : last.Mark + ", " + note;
        }

        public bool Bad
        {
            get
            {
                if (HasExitCode && ProcWatch.Bad(ExitCode)) return true;
                if (Log != null && (Log.Crashed || Log.Panicked || Log.DeviceLost || Log.ErrorExit)) return true;
                return CrashFile.Count > 0;
            }
        }

        public void Dispose()
        {
            if (csv == null) return;
            try { csv.Dispose(); }
            catch (Exception) { }
            csv = null;
        }
    }

    /// The report of a session: what to send when asking for help. Paths, user and PC name are removed.
    static class Report
    {
        static readonly Regex SwitchStart = new Regex(@"(?:(?<=\s)|^)(?<key>(?:VICTORY|MIMALLOC)_[A-Z0-9_]+)=");

        public static string Outcome(Session s)
        {
            if (!s.Ended) return s.MonitorClosed ? "Monitor ended, the game was still running" : "Game still running";
            var parts = new List<string>();
            parts.Add(s.HasExitCode ? "Exit code " + ProcWatch.ExitText(s.ExitCode) : "Exit code unknown");
            if (s.Log != null)
            {
                if (s.Log.Crashed) parts.Add("the layer's crash report in the log");
                if (s.Log.Panicked) parts.Add("Rust panic in the log");
                if (s.Log.DeviceLost) parts.Add("graphics device lost (driver reset)");
                if (s.Log.ErrorExit) parts.Add("line “Error:” in the log");
            }
            if (s.CrashFile.Count > 0) parts.Add("Eintrag in crashes.log");
            if (s.Events.Any(e => e.Contains("(ID 1000)") || e.Contains("(ID 4101)") || e.Contains("LiveKernelEvent"))) parts.Add("Windows recorded a crash or driver reset");
            if (!s.Bad && parts.Count == 1 && s.HasExitCode && s.ExitCode == 0) return "ended normally (exit code 0)";
            return (s.Bad ? "CRASH / ERROR – " : "ended normally – ") + string.Join(" · ", parts.ToArray());
        }

        /// The launcher's switches from its first log line, without the ones that hold paths.
        static string Switches(string header, out string launcher)
        {
            launcher = header;
            int at = header.IndexOf("switches:", StringComparison.Ordinal);
            if (at < 0) return "";
            launcher = header.Substring(0, at).Trim().TrimEnd(';').TrimStart('#').Trim();
            string list = header.Substring(at + 9);
            MatchCollection keys = SwitchStart.Matches(list);
            var kept = new List<string>();
            int hidden = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                int from = keys[i].Index, to = i + 1 < keys.Count ? keys[i + 1].Index : list.Length;
                string pair = list.Substring(from, to - from).Trim();
                string value = pair.Substring(pair.IndexOf('=') + 1);
                if (value.Contains(":\\") || value.Contains(":/") || value.StartsWith("\\\\")) { hidden++; continue; }
                kept.Add(pair);
            }
            return string.Join(" ", kept.ToArray()) + (hidden > 0 ? "  (" + hidden + " paths hidden)" : "");
        }

        /// "Grafik-Check": what is missing from the picture and why textures come late.
        static void GfxSection(StringBuilder b, Session s, Sample firstPlay)
        {
            GfxStats g = s.Log.Gfx;
            if (g.Looks.Count == 0 && g.LeftOut.Count == 0 && g.ListedAll < 0 && g.Dropped.Count == 0 && g.VariantShaders < 0) return;
            b.AppendLine("== Graphics check (what is missing from the picture, why textures come late)");
            if (g.LeftOut.Count > 0)
            {
                b.AppendLine("Left-out shaders – these effects are missing from the picture:");
                foreach (string h in g.LeftOut)
                {
                    DateTime at;
                    string when = g.FirstWanted.TryGetValue(h, out at) ? "needed by the game from " + Util.Clock(s.Rel(at)) : "not needed this session";
                    b.AppendLine(string.Format(Util.De, "  {0}  {1,-74} {2}", h, GfxStats.What(h), when));
                }
            }
            if (g.ListedAll >= 0)
            {
                string from = g.ListedWarmUp >= 0
                    ? string.Format(Util.De, "{0} from crashes in the game, {1} from preparing", g.ListedNoted, g.ListedWarmUp)
                    : "from crashes in the game";
                b.AppendLine(string.Format(Util.De, "Driver crash list: Foxhound leaves out {0} because the graphics driver crashes on them ({1}) – needed by the game this session: {2}",
                    g.ListedAll == 1 ? "1 Pipeline" : g.ListedAll + " Pipelines", from, g.CrashListAsked.Count));
                foreach (GfxStats.Asked a in g.CrashListAsked.Take(15))
                    b.AppendLine(string.Format(Util.De, "  from {0}  {1}{2}", Util.Clock(s.Rel(a.At)), a.Shaders, a.WarmUp ? "" : " (crash in the game)"));
                if (g.CrashListAsked.Count > 15) b.AppendLine("  … and " + (g.CrashListAsked.Count - 15) + " more");
            }
            if (g.VariantShaders > 0)
                b.AppendLine(string.Format(Util.De, "Repaired: Foxhound translates {0} differently (without one clean-up step) because the graphics driver crashes on the usual form – these effects run (list: shader-variants.txt in the cache folder)",
                    g.VariantShaders == 1 ? "1 Shader" : g.VariantShaders + " shaders"));
            if (g.Dropped.Count > 0)
                b.AppendLine(string.Format(Util.De, "Draws and dispatches without a pipeline (missing objects or effects): avg {0} per frame, max {1} · plus ray tracing, off on purpose: avg {2}",
                    Util.F(Util.Mean(g.Dropped), 0), Util.F(Util.Max(g.Dropped), 0), Util.F(Util.Mean(g.OnPurpose), 0)));
            if (g.Unimplemented > 0)
                b.AppendLine(string.Format(Util.De, "Pipelines the game builds another way (Foxhound lacks that kind, mostly harmless): {0}", g.Unimplemented));
            List<GfxStats.Look> looks = firstPlay != null ? g.Looks.Where(x => s.Rel(x.At) >= firstPlay.T).ToList() : g.Looks;
            if (looks.Count == 0) looks = g.Looks;
            if (looks.Count > 0)
            {
                int full = looks.Count(x => x.NoRoom);
                b.AppendLine(string.Format(Util.De, "Video memory: Windows gave the game avg {0}, at times only {1} (card: {2} GB) · no room for new textures {3} % of the time",
                    Util.Size(Util.Mean(looks.Select(x => x.BudgetMb))), Util.Size(Util.Percentile(looks.Select(x => x.BudgetMb), 0)), Util.F(Hardware.VramGb, 0),
                    Util.F(100.0 * full / looks.Count, 0)));
            }
            if (g.Late.Count > 0 || g.Due.Count > 0)
                b.AppendLine(string.Format(Util.De, "Textures: arrived on average {0} frames after they were needed (at most {1}) · up to {2} pending at once · the oldest waited {3} frames",
                    Util.F(Util.Mean(g.Late), 1), Util.F(g.LateMost, 0), Util.F(Util.Max(g.Due), 0), Util.F(Util.Max(g.Oldest), 0)));
            if (g.PressureAt != DateTime.MinValue)
                b.AppendLine(string.Format(Util.De, "Little RAM free: Foxhound slows texture preloading from {0} on (only {1} free){2}. Below 3 GB of free RAM, textures load only when you get close.",
                    Util.Clock(s.Rel(g.PressureAt)), Util.Size(g.PressureFreeMb), g.PressureNow ? ", until the end" : ", lifted again later"));
            if (g.StreamWait.Count > 0)
                b.AppendLine(string.Format(Util.De, "Streaming (game data from the disk): reads waited avg {0} ms for a free helper, at most {1} ms · avg {2} MB/s",
                    Util.F(Util.Mean(g.StreamWait), 1), Util.F(g.StreamWaitMost, 0), Util.F(Util.Mean(g.StreamMbs), 0)));
            b.AppendLine();
        }

        /// "Texture trouble and flicker": the layer's warnings with their times – textures that came late, were missing
        /// or wrong, and parts of the picture that blinked or popped in (the flicker watch, when it was on).
        static void TroubleSection(StringBuilder b, Session s)
        {
            GfxStats g = s.Log.Gfx;
            List<GfxStats.Trouble> tr = g.Troubles;
            List<GfxStats.Flicker> fl = g.Flickers;
            bool watched = s.Log.Header.Contains("VICTORY_POP_WATCH=on") || s.Log.Header.Contains("VICTORY_POP_WATCH=1");
            if (tr.Count == 0 && fl.Count == 0 && !watched) return;
            b.AppendLine("== Texture trouble and flicker (when it happened)");
            if (tr.Count == 0) b.AppendLine("Textures: no trouble found (none late or missing for a sixth of a second or more, none a second late, none changed without notice, always room on the card).");
            else
            {
                b.AppendLine(string.Format(Util.De,
                    "Textures: trouble in {0} spans of 5 s ({1}) · shown late {2:N0} times (the longest {3} frames) · a hole or grey surface {4:N0} times · an old or other texture meanwhile {5:N0} times · changed in memory without notice {6:N0} times · no room on the card in {7} spans · most waiting at once {8:N0}",
                    tr.Count, Util.Clock(tr.Count * 5.0), tr.Sum(x => x.Late), Util.F(tr.Max(x => x.LateMost), 0), tr.Sum(x => x.Neutral),
                    tr.Sum(x => x.Other), tr.Sum(x => x.Changed), tr.Count(x => x.NoRoom > 0), tr.Max(x => x.Waiting)));
                b.AppendLine("  The worst moments (time · late · longest wait in frames · hole/grey · other texture · first shown, most frames late · changed without notice · waiting · oldest wait · no room):");
                // What a player sees most first: no room, wrong (changed) textures, long waits; the many one-frame holes last.
                foreach (GfxStats.Trouble t in tr.OrderByDescending(x => (x.NoRoom > 0 ? 1e7 : 0) + x.Changed * 1e5 + Math.Max(x.LateMost, x.FirstMost) * 1e3 + x.Neutral / 100).Take(12).OrderBy(x => x.At))
                    b.AppendLine(string.Format(Util.De, "  {0,8}  {1,6:N0}  {2,6:N0}  {3,6:N0}  {4,6:N0}  {5,6:N0}  {6,6:N0}  {7,7:N0}  {8,6:N0}  {9}",
                        Util.Clock(s.Rel(t.At)), t.Late, t.LateMost, t.Neutral, t.Other, t.FirstMost, t.Changed, t.Waiting, t.Oldest, t.NoRoom > 0 ? "yes" : "–"));
            }
            if (fl.Count > 0)
            {
                b.AppendLine(string.Format(Util.De,
                    "Flicker (flicker watch): in {0} spans of 5 s · {1:N0} picture blocks blinked for one frame ({2:N0} top, {3:N0} middle, {4:N0} bottom third) · {5:N0} blocks popped in while the picture stood still",
                    fl.Count, fl.Sum(x => x.Blinks), fl.Sum(x => x.Top), fl.Sum(x => x.Middle), fl.Sum(x => x.Bottom), fl.Sum(x => x.Popped)));
                if (fl.Sum(x => x.Lighter + x.Darker + x.Greyer) > 0)
                    b.AppendLine(string.Format(Util.De,
                        "  How the blinked blocks looked: {0:N0} lighter (something dark gone for a frame, a flash) · {1:N0} darker (a shadow, something dark there for a frame) · {2:N0} grey (a texture's grey stand-in) · {3:N0} found only while the camera moved",
                        fl.Sum(x => x.Lighter), fl.Sum(x => x.Darker), fl.Sum(x => x.Greyer), fl.Sum(x => x.Moving)));
                b.AppendLine("  The worst moments (time · frames looked at · frames with blinking · blocks blinked · top/middle/bottom · popped in):");
                foreach (GfxStats.Flicker k in fl.OrderByDescending(x => x.Blinks * 3 + x.Popped).Take(12).OrderBy(x => x.At))
                    b.AppendLine(string.Format(Util.De, "  {0,8}  {1,4:N0}  {2,4:N0}  {3,6:N0}  {4:N0}/{5:N0}/{6:N0}  {7,6:N0}",
                        Util.Clock(s.Rel(k.At)), k.Frames, k.BlinkFrames, k.Blinks, k.Top, k.Middle, k.Bottom, k.Popped));
            }
            else if (watched) b.AppendLine("Flicker (flicker watch): nothing blinked or popped in.");
            else b.AppendLine("Flicker: the flicker watch was off (GL0KK → System → Flicker watch).");
            b.AppendLine();
        }

        public static string Build(Session s)
        {
            var b = new StringBuilder();
            DateTime end = s.Ended ? s.End : DateTime.Now;
            List<Sample> all = s.Samples;
            List<Sample> play = all.Where(x => x.Play).ToList();
            List<Sample> rated = play.Count > 0 ? play : all.Where(x => !double.IsNaN(x.Fps)).ToList();

            b.AppendLine("Foxhound report");
            b.AppendLine("Session:   " + s.Start.ToString("yyyy-MM-dd HH:mm:ss", Util.Inv) + " – " + end.ToString("HH:mm:ss", Util.De) + " (" + Util.Clock((end - s.Start).TotalSeconds) + ")");
            b.AppendLine("Result:    " + Outcome(s));
            b.AppendLine("PC:        " + Hardware.Line());
            if (s.Log == null) b.AppendLine("Log:       none found. Is “Log” set to “full” in the launcher?");
            else if (s.Log.Header.Length > 0)
            {
                string launcher;
                string switches = Switches(s.Log.Header, out launcher);
                b.AppendLine("Launcher:  " + launcher);
                if (switches.Length > 0) b.AppendLine("Switches:  " + switches);
            }
            int save = Saves.Of(s);
            if (save >= 1) b.AppendLine("Save:       " + save);
            bool layer = s.Log != null && s.Log.RecordsSeen > 0;
            if (!layer)
            {
                string cause = s.Log != null && s.Log.Header.Contains("VICTORY_LOG=warn")
                    ? "the Foxhound log is set to “Warnings only” (settings → Log → Full)" : "no frame lines of the layer in the log";
                b.AppendLine("Note:      " + (s.TitleSeconds > 0
                    ? "FPS and draws from the window title; frame times, stutter and bottleneck details are missing – " + cause + "."
                    : "No FPS – " + cause + ", and no window title with FPS."));
            }
            b.AppendLine();

            Sample firstPlay = play.FirstOrDefault();
            b.AppendLine("== Frame rate" + (firstPlay != null ? " (from the first 3D frame after " + Util.Clock(firstPlay.T) + ", " + play.Count + " seconds of play)" : " (no 3D frame found: all seconds with data)") + (!layer && s.TitleSeconds > 0 ? " · FPS from the window title" : ""));
            if (rated.Count == 0) b.AppendLine("No frame data.");
            else
            {
                List<double> fps = rated.Select(x => x.Fps).ToList();
                int under25 = fps.Count(v => !double.IsNaN(v) && v < 25), under20 = fps.Count(v => !double.IsNaN(v) && v < 20);
                b.AppendLine(string.Format(Util.De, "FPS per second: median {0} · average {1} · worst 1 % {2} · minimum {3}",
                    Util.F(Util.Percentile(fps, 0.5), 1), Util.F(Util.Mean(fps), 1), Util.F(Util.Percentile(fps, 0.01), 1), Util.F(Util.Percentile(fps, 0), 1)));
                b.AppendLine(string.Format(Util.De, "Seconds under 25 FPS: {0:N0} ({1}) · under 20 FPS: {2:N0}", under25, Util.F(100.0 * under25 / Math.Max(1, fps.Count), 1) + " %", under20));
                List<double> screen = rated.Where(x => x.Shown > 1.05 && !double.IsNaN(x.Fps)).Select(x => x.Fps * x.Shown).ToList();
                if (screen.Count > 0)
                    b.AppendLine(string.Format(Util.De, "On screen per second: median {0} · average {1} ({2:N0} seconds)",
                        Util.F(Util.Percentile(screen, 0.5), 1), Util.F(Util.Mean(screen), 1), screen.Count));
                if (!layer) b.AppendLine("Frame times and stutter: not recorded (no frame lines of the layer in the log).");
                else
                {
                    b.AppendLine(string.Format(Util.De, "Frame time: typical median {0} ms · typical p99 {1} ms · worst p99 {2} ms · longest frame {3} ms",
                        Util.F(Util.Percentile(rated.Select(x => x.Median), 0.5), 1), Util.F(Util.Percentile(rated.Select(x => x.P99), 0.5), 1),
                        Util.F(Util.Max(rated.Select(x => x.P99)), 1), Util.F(Util.Max(rated.Select(x => x.Longest)), 0)));
                    b.AppendLine(string.Format(Util.De, "Frames over 50 ms: {0:N0} · over 100 ms: {1:N0}",
                        rated.Sum(x => double.IsNaN(x.Over50) ? 0 : x.Over50), rated.Sum(x => double.IsNaN(x.Over100) ? 0 : x.Over100)));
                }
            }
            b.AppendLine();

            b.AppendLine("== Where the time goes (average per frame over the play time)");
            if (rated.Count > 0 && layer)
            {
                b.AppendLine(string.Format(Util.De, "Preparing (CPU, submit thread): {0} ms – of it copies {1} ms ({2} MB), textures {3} ms ({4} MB)",
                    Util.F(Util.Mean(rated.Select(x => x.PrepMs)), 1), Util.F(Util.Mean(rated.Select(x => x.CopyMs)), 1), Util.F(Util.Mean(rated.Select(x => x.CopyMb)), 1),
                    Util.F(Util.Mean(rated.Select(x => x.TexMs)), 1), Util.F(Util.Mean(rated.Select(x => x.TexMb)), 1)));
                b.AppendLine(string.Format(Util.De, "GPU: {0} ms · card {1} % busy per layer · copying back {2} ms",
                    Util.F(Util.Mean(rated.Select(x => x.GpuMs)), 1), Util.F(Util.Mean(rated.Select(x => x.CardBusy)), 0), Util.F(Util.Mean(rated.Select(x => x.BackMs)), 1)));
                b.AppendLine(string.Format(Util.De, "Card waits for the submit thread: {0} ms · submit thread waits for the card: {1} ms",
                    Util.F(Util.Mean(rated.Select(x => x.BehindMs)), 1), Util.F(Util.Mean(rated.Select(x => x.StoodMs)), 1)));
                int cpu = rated.Count(x => x.Limit == "CPU"), gpu = rated.Count(x => x.Limit == "GPU");
                b.AppendLine(string.Format(Util.De, "Bottleneck: CPU in {0} % of the seconds, GPU in {1} %, none clear in {2} %",
                    Util.F(100.0 * cpu / rated.Count, 0), Util.F(100.0 * gpu / rated.Count, 0), Util.F(100.0 * (rated.Count - cpu - gpu) / rated.Count, 0)));
                b.AppendLine(string.Format(Util.De, "Draws per frame: median {0}, max {1} · dropped without a pipeline: avg {2} · pipelines being made: max {3}",
                    Util.F(Util.Percentile(rated.Select(x => x.Draws), 0.5), 0), Util.F(Util.Max(rated.Select(x => x.Draws)), 0),
                    Util.F(Util.Mean(rated.Select(x => x.Dropped)), 1), Util.F(Util.Max(all.Select(x => x.Making)), 0)));
            }
            else if (rated.Count > 0)
            {
                b.AppendLine("No frame lines of the layer in the log: preparing, GPU time and waits are missing.");
                b.AppendLine(string.Format(Util.De, "Hottest thread over 90 % (CPU bottleneck) in {0} % of the seconds",
                    Util.F(100.0 * rated.Count(x => x.Limit == "CPU") / rated.Count, 0)));
                b.AppendLine(string.Format(Util.De, "Draws per frame (window title): median {0}, max {1}",
                    Util.F(Util.Percentile(rated.Select(x => x.Draws), 0.5), 0), Util.F(Util.Max(rated.Select(x => x.Draws)), 0)));
            }
            else b.AppendLine("No data from the layer.");
            b.AppendLine();

            List<Sample> use = play.Count > 0 ? play : all;
            b.AppendLine("== Load");
            b.AppendLine(string.Format(Util.De, "CPU total: avg {0} %, max {1} % · victory.exe: avg {2} cores of {3}",
                Util.F(Util.Mean(use.Select(x => x.CpuSystem)), 0), Util.F(Util.Max(use.Select(x => x.CpuSystem)), 0), Util.F(Util.Mean(use.Select(x => x.ProcCores)), 1), Hardware.Threads));
            if (s.ThreadStats.Count > 0 && s.PlaySeconds > 0)
            {
                var top = s.ThreadStats.OrderByDescending(kv => kv.Value[0]).Take(8)
                    .Select(kv => string.Format(Util.De, "{0} avg {1} % (max {2} %)", kv.Key, Util.F(kv.Value[0] / s.PlaySeconds, 0), Util.F(kv.Value[1], 0))).ToArray();
                b.AppendLine("Threads (100 % = one full core): " + string.Join(" · ", top));
            }
            b.AppendLine(string.Format(Util.De, "GPU (victory.exe): avg {0} %, max {1} % · 3D avg {2} % · compute avg {3} % · copy avg {4} %",
                Util.F(Util.Mean(use.Select(x => x.Gpu)), 0), Util.F(Util.Max(use.Select(x => x.Gpu)), 0), Util.F(Util.Mean(use.Select(x => x.Gpu3D)), 0),
                Util.F(Util.Mean(use.Select(x => x.GpuCompute)), 0), Util.F(Util.Mean(use.Select(x => x.GpuCopy)), 0)));
            b.AppendLine(string.Format(Util.De, "VRAM (victory.exe): avg {0}, max {1} of {2} GB · shared GPU memory max {3} · whole card max {4}",
                Util.Size(Util.Mean(use.Select(x => x.VramProcMb))), Util.Size(Util.Max(use.Select(x => x.VramProcMb))), Util.F(Hardware.VramGb, 0),
                Util.Size(Util.Max(use.Select(x => x.SharedMb))), Util.Size(Util.Max(use.Select(x => x.VramCardMb)))));
            b.AppendLine(string.Format(Util.De, "RAM victory.exe: max {0} · committed max {1} · Windows commit max {2} of {3}",
                Util.Size(Util.Max(all.Select(x => x.RamProcMb))), Util.Size(Util.Max(all.Select(x => x.CommitProcMb))),
                Util.Size(Util.Max(all.Select(x => x.SysCommitMb))), Util.Size(Util.Max(all.Select(x => x.SysCommitLimitMb)))));
            b.AppendLine(string.Format(Util.De, "RAM free: min {0}, avg {1} · paging (read back from the disk): avg {2} MB/s, max {3} MB/s",
                Util.Size(Util.Percentile(all.Select(x => x.AvailMb), 0)), Util.Size(Util.Mean(use.Select(x => x.AvailMb))),
                Util.F(Util.Mean(use.Select(x => x.PageInMBs)), 1), Util.F(Util.Max(all.Select(x => x.PageInMBs)), 0)));
            b.AppendLine(string.Format(Util.De, "Disk victory.exe: reads avg {0} MB/s, max {1} MB/s",
                Util.F(Util.Mean(use.Select(x => x.ReadMBs)), 1), Util.F(Util.Max(use.Select(x => x.ReadMBs)), 0)));
            b.AppendLine();

            if (s.OtherReadings > 0)
            {
                b.AppendLine("== Other programs beside the game (measured every 5 seconds)");
                b.AppendLine(string.Format(Util.De, "Together up to {0} memory commit and {1} video memory, avg {2} CPU cores.",
                    Util.Size(s.OthersCommitMax), Util.Size(s.OthersCardMax), Util.F(s.OthersCores / s.OtherReadings, 1)));
                b.AppendLine("  Program                         committed         RAM    video   CPU avg (cores)");
                var byCommit = s.Others.OrderByDescending(kv => kv.Value[0]).Take(10).ToList();
                var notable = s.Others.Where(kv => !byCommit.Any(t => t.Key == kv.Key) && (kv.Value[2] >= 300 || kv.Value[3] / s.OtherReadings >= 0.3))
                    .OrderByDescending(kv => kv.Value[2] + kv.Value[3] * 1000).Take(5);
                foreach (var kv in byCommit.Concat(notable))
                    b.AppendLine(string.Format(Util.De, "  {0,-30}{1,13}{2,10}{3,10}{4,9}", kv.Key.Length > 30 ? kv.Key.Substring(0, 29) + "…" : kv.Key,
                        Util.Size(kv.Value[0]), Util.Size(kv.Value[1]), Util.Size(kv.Value[2]), Util.F(kv.Value[3] / s.OtherReadings, 1)));
                b.AppendLine();
            }

            if (s.Log != null) GfxSection(b, s, firstPlay);
            if (s.Log != null) TroubleSection(b, s);

            List<Sample> marked = all.Where(x => !string.IsNullOrEmpty(x.Mark)).ToList();
            if (marked.Count > 0)
            {
                b.AppendLine("== Markers");
                foreach (Sample m in marked)
                    b.AppendLine(string.Format(Util.De, "{0} ({1}): {2} · FPS {3}, p99 {4} ms, hottest thread {5} {6} %, GPU {7} %, bottleneck {8}",
                        Util.Clock(m.T), m.At.ToString("HH:mm:ss", Util.Inv), m.Mark, Util.F(m.Fps, 0), Util.F(m.P99, 0), m.TopName, Util.F(m.TopPct, 0), Util.F(m.Gpu, 0), m.Limit.Length > 0 ? m.Limit : "–"));
                b.AppendLine();
            }

            if (all.Count > 0)
            {
                b.AppendLine("== History (per 10 seconds)");
                b.AppendLine("  Time     FPS  p99ms  >50 >100  Prep.ms  GPUms  Thread%  GPU%  VRAM GB  RAM free  Page MB/s  Draws   Tex  Limit");
                foreach (var group in all.GroupBy(x => (int)(x.T / 10)))
                {
                    List<Sample> g = group.ToList();
                    int cpu = g.Count(x => x.Limit == "CPU"), gpu = g.Count(x => x.Limit == "GPU");
                    string limit = cpu > g.Count / 2 ? "CPU" : gpu > g.Count / 2 ? "GPU" : "";
                    string tex = g.Any(x => x.Room == "voll") ? "voll" : g.Any(x => x.Room == "ok") ? "ok" : "";
                    b.AppendLine(string.Format(Util.De, "  {0,-7}{1,5}{2,7}{3,5}{4,5}{5,9}{6,7}{7,9}{8,6}{9,9}{13,10}{14,11}{10,7}{15,6}  {11}{12}",
                        Util.Clock(group.Key * 10), Util.F(Util.Mean(g.Select(x => x.Fps)), 1), Util.F(Util.Max(g.Select(x => x.P99)), 0),
                        layer ? Util.F(g.Sum(x => double.IsNaN(x.Over50) ? 0 : x.Over50), 0) : "–", layer ? Util.F(g.Sum(x => double.IsNaN(x.Over100) ? 0 : x.Over100), 0) : "–",
                        Util.F(Util.Mean(g.Select(x => x.PrepMs)), 1), Util.F(Util.Mean(g.Select(x => x.GpuMs)), 1), Util.F(Util.Mean(g.Select(x => x.TopPct)), 0),
                        Util.F(Util.Mean(g.Select(x => x.Gpu)), 0), Util.F(Util.Max(g.Select(x => x.VramProcMb)) / 1024, 1), Util.F(Util.Mean(g.Select(x => x.Draws)), 0),
                        limit, g.Any(x => !string.IsNullOrEmpty(x.Mark)) ? "  ← marker" : "",
                        Util.F(Util.Percentile(g.Select(x => x.AvailMb), 0) / 1024, 1), Util.F(Util.Mean(g.Select(x => x.PageInMBs)), 0), tex));
                }
                b.AppendLine();
            }

            if (s.Log != null)
            {
                b.AppendLine(string.Format(Util.De, "== Log: {0:N0} errors, {1:N0} warnings ({2:N0} lines)", s.Log.Errors, s.Log.Warnings, s.Log.Lines));
                foreach (var kv in s.Log.Counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(12))
                    b.AppendLine(string.Format(Util.De, "  {0,6:N0}×  {1}", kv.Value, kv.Key));
                b.AppendLine();
            }

            bool crash = s.Bad || (s.Log != null && s.Log.Crash.Count > 0) || s.Events.Count > 0;
            if (crash)
            {
                b.AppendLine("== Crash and errors");
                if (s.HasExitCode) b.AppendLine("Exit code: " + ProcWatch.ExitText(s.ExitCode));
                if (s.Log != null && s.Log.Crash.Count > 0)
                {
                    b.AppendLine("The layer's lines about it:");
                    foreach (string line in s.Log.Crash.Take(120)) b.AppendLine("  " + line);
                }
                if (s.CrashFile.Count > 0)
                {
                    b.AppendLine("The layer's crashes.log (this process):");
                    foreach (string line in s.CrashFile.Take(120)) b.AppendLine("  " + line);
                }
                if (s.Events.Count > 0)
                {
                    b.AppendLine("Windows event log in this time:");
                    foreach (string e in s.Events.Take(30)) b.AppendLine("  " + e);
                }
                if (s.Log != null && s.Log.Recent.Count > 0)
                {
                    List<string> telling = s.Log.Recent.Where(l => !LogWatch.Periodic(l)).ToList();
                    b.AppendLine("Last log lines before the end (without the statistics lines):");
                    foreach (string line in telling.Skip(Math.Max(0, telling.Count - 40))) b.AppendLine("  " + (line.Length > 400 ? line.Substring(0, 400) + " …" : line));
                }
                if (all.Count > 0)
                {
                    b.AppendLine("The last seconds:");
                    foreach (Sample x in all.Skip(Math.Max(0, all.Count - 10)))
                        b.AppendLine(string.Format(Util.De, "  {0}  FPS {1}  p99 {2} ms  Thread {3} %  GPU {4} %  VRAM {5}  RAM {6}  Commit {7}",
                            Util.Clock(x.T), Util.F(x.Fps, 0), Util.F(x.P99, 0), Util.F(x.TopPct, 0), Util.F(x.Gpu, 0), Util.Size(x.VramProcMb), Util.Size(x.RamProcMb), Util.Size(x.SysCommitMb)));
                }
            }
            return Util.Redact(b.ToString());
        }

        /// --selftest: a session made from one log alone, one sample per frame-rate line.
        public static string SelfTest(string logPath)
        {
            var s = new Session(0, "selftest", false);
            s.Log = new LogWatch(logPath);
            s.Log.Keep = int.MaxValue;
            s.Log.Poll();
            if (s.Log.Gfx.FirstAt != DateTime.MinValue) s.TimeBase = s.Log.Gfx.FirstAt.ToLocalTime();
            List<LayerRecord> records = s.Log.Records.ToList();
            s.Log.Records.Clear();
            int n = 0;
            foreach (LayerRecord r in records)
            {
                var x = new Sample();
                x.T = n++;
                x.At = s.Start.AddSeconds(x.T);
                s.Log.Records.Enqueue(r);
                s.TakeLayer(x);
                s.Add(x);
            }
            if (s.Samples.Count > 5) s.Samples[s.Samples.Count / 2].Mark = "Test marker";
            s.Ended = true;
            s.End = s.Start.AddSeconds(n);
            var b = new StringBuilder();
            b.AppendLine("Self-test: " + s.Log.Lines + " lines, " + s.Log.RecordsSeen + " seconds of the layer");
            b.AppendLine("Redaction test: " + Util.Redact(@"C:\Users\" + Environment.UserName + @"\Saved Games\Mein Spiel\game.exe auf " + Environment.MachineName + @", \\server\share\x.log, https://github.com/a/b"));
            b.AppendLine();
            b.Append(Build(s));
            return b.ToString();
        }
    }

    sealed class Series
    {
        public readonly string Name;
        public readonly Color Color;
        public readonly Func<Sample, double> Value;
        public Series(string name, Color color, Func<Sample, double> value) { Name = name; Color = color; Value = value; }
    }

    /// The last few minutes of some values of the session.
    sealed class Graph : Control
    {
        public string Caption = "", Unit = "";
        public double Ceiling = 60;
        public double[] Guides = new double[0];
        public readonly List<Series> Lines = new List<Series>();
        public Func<Sample, bool> Alarm;
        public int Span = 300;   // seconds shown at most
        List<Sample> data = new List<Sample>();

        public Graph()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Back;
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 0, 10, 8);
        }

        public void SetData(List<Sample> samples)
        {
            data = samples ?? new List<Sample>();
            Invalidate();
        }

        int Y(Rectangle plot, double v) { return plot.Bottom - (int)Math.Round(Math.Max(0, Math.Min(v, Ceiling)) / Ceiling * plot.Height); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Back);
            float k = g.DpiX / 96f;
            int left = (int)(46 * k), right = (int)(8 * k), top = (int)(24 * k), bottom = (int)(20 * k);
            var plot = new Rectangle(left, top, Math.Max(20, ClientSize.Width - left - right), Math.Max(20, ClientSize.Height - top - bottom));
            const TextFormatFlags flat = TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, Caption, Theme.UiBold, new Point(left, 0), Theme.Fore, flat);
            int x = left + TextRenderer.MeasureText(Caption, Theme.UiBold, Size.Empty, flat).Width + (int)(16 * k);
            foreach (Series line in Lines)
            {
                using (var brush = new SolidBrush(line.Color)) g.FillRectangle(brush, x, (int)(7 * k), (int)(12 * k), (int)(4 * k));
                x += (int)(16 * k);
                TextRenderer.DrawText(g, line.Name, Theme.Ui, new Point(x, 0), Theme.Muted, flat);
                x += TextRenderer.MeasureText(line.Name, Theme.Ui, Size.Empty, flat).Width + (int)(12 * k);
            }
            using (var border = new Pen(Theme.Border)) g.DrawRectangle(border, plot);
            using (var guide = new Pen(Theme.Border))
            {
                guide.DashStyle = DashStyle.Dash;
                foreach (double v in Guides)
                {
                    int y = Y(plot, v);
                    g.DrawLine(guide, plot.Left, y, plot.Right, y);
                    string label = v.ToString("0", Util.Inv) + Unit;
                    Size size = TextRenderer.MeasureText(label, Theme.Ui, Size.Empty, flat);
                    TextRenderer.DrawText(g, label, Theme.Ui, new Point(plot.Left - size.Width - (int)(5 * k), y - size.Height / 2), Theme.Muted, flat);
                }
            }
            double shown = data.Count > 0 ? Math.Max(60, Math.Min(Span, Math.Ceiling(data[data.Count - 1].T / 60) * 60)) : Span;
            TextRenderer.DrawText(g, "−" + Util.Clock(shown), Theme.Ui, new Point(plot.Left, plot.Bottom + (int)(3 * k)), Theme.Muted, flat);
            Size nowSize = TextRenderer.MeasureText("jetzt", Theme.Ui, Size.Empty, flat);
            TextRenderer.DrawText(g, "jetzt", Theme.Ui, new Point(plot.Right - nowSize.Width, plot.Bottom + (int)(3 * k)), Theme.Muted, flat);
            if (data.Count == 0)
            {
                TextRenderer.DrawText(g, "Noch keine Daten – startet mit dem Spiel.", Theme.Ui, plot, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            double now = data[data.Count - 1].T;
            int span = (int)Math.Max(60, Math.Min(Span, Math.Ceiling(now / 60) * 60));
            double from = now - span;
            int start = data.Count - 1;
            while (start > 0 && data[start - 1].T >= from) start--;
            if (Alarm != null)
            {
                using (var alarm = new SolidBrush(Theme.Error))
                    for (int i = start; i < data.Count; i++)
                        if (Alarm(data[i]))
                        {
                            int ax = plot.Left + (int)((data[i].T - from) / span * plot.Width);
                            g.FillRectangle(alarm, ax - (int)k, plot.Bottom - (int)(8 * k), Math.Max(2, (int)(2 * k)), (int)(8 * k));
                        }
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (Series line in Lines)
            {
                using (var pen = new Pen(line.Color, 1.6f * k))
                {
                    bool have = false;
                    PointF prev = PointF.Empty;
                    for (int i = start; i < data.Count; i++)
                    {
                        double v = line.Value(data[i]);
                        if (double.IsNaN(v) || double.IsInfinity(v)) { have = false; continue; }
                        var p = new PointF(plot.Left + (float)((data[i].T - from) / span * plot.Width), Y(plot, v));
                        if (have) g.DrawLine(pen, prev, p);
                        prev = p;
                        have = true;
                    }
                }
            }
        }
    }

    /// A box with one number: caption, value, a line below.
    sealed class Tile : Control
    {
        readonly string caption;
        string value = "–", sub = "";
        Color color = Theme.Fore;

        public Tile(string caption)
        {
            this.caption = caption;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Size = new Size(164, 82);
            Margin = new Padding(0, 0, 8, 8);
        }

        public void Set(string v, string s, Color c)
        {
            if (v == value && s == sub && c == color) return;
            value = v;
            sub = s;
            color = c;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Surface);
            float k = g.DpiX / 96f;
            const TextFormatFlags flat = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            int pad = (int)(10 * k);
            TextRenderer.DrawText(g, caption, Theme.Ui, new Rectangle(pad, (int)(6 * k), Width - 2 * pad, (int)(18 * k)), Theme.Muted, flat);
            TextRenderer.DrawText(g, value, Theme.Huge, new Rectangle(pad, (int)(22 * k), Width - 2 * pad, (int)(38 * k)), color, flat);
            TextRenderer.DrawText(g, sub, Theme.Ui, new Rectangle(pad, Height - (int)(22 * k), Width - 2 * pad, (int)(18 * k)), Theme.Muted, flat);
        }
    }

    /// A save (Foxhound profile) in the start area: how long and how well it was played. A click chooses it.
    sealed class SaveCard : Control
    {
        readonly int number;
        SaveStats stats = new SaveStats();
        bool used, chosen, hover;
        double running;   // seconds of the session playing with it (0: none)

        public SaveCard(int number)
        {
            this.number = number;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Surface;
            Size = new Size(250, 66);
            Margin = new Padding(0, 0, 8, 8);
            Cursor = Cursors.Hand;
        }

        public void Set(SaveStats s, bool used, bool chosen)
        {
            stats = s;
            this.used = used;
            this.chosen = chosen;
            Invalidate();
        }

        public void SetRunning(double seconds)
        {
            if (Math.Floor(seconds / 60) == Math.Floor(running / 60) && (seconds > 0) == (running > 0)) return;
            running = seconds;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(hover ? Color.FromArgb(44, 44, 50) : Theme.Surface);
            float k = g.DpiX / 96f;
            const TextFormatFlags flat = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            int pad = (int)(10 * k), w = Width - 2 * pad, h = (int)(18 * k);
            if (chosen)
                using (var pen = new Pen(Theme.Red, Math.Max(2f, 2 * k))) g.DrawRectangle(pen, k, k, Width - 2 * k - 1, Height - 2 * k - 1);
            bool live = running > 0;
            TextRenderer.DrawText(g, "Spielstand " + number, Theme.UiBold, new Rectangle(pad, (int)(6 * k), w, h), Theme.Fore, flat);
            string tag = live ? "● läuft" : chosen ? "● gewählt" : "";
            if (tag.Length > 0) TextRenderer.DrawText(g, tag, Theme.Ui, new Rectangle(pad, (int)(6 * k), w, h), live ? Theme.Good : Theme.Red, flat | TextFormatFlags.Right);
            string second, third, side = "";
            Color secondColor = Theme.Fore;
            int sessions = stats.Sessions + (live ? 1 : 0);
            if (sessions == 0)
            {
                second = used ? "Save vorhanden" : "frei";
                secondColor = used ? Theme.Fore : Theme.Good;
                third = used ? "not measured yet" : "für einen neuen Spielstand";
            }
            else
            {
                second = Saves.Span(stats.Seconds + running) + " gespielt · " + sessions + (sessions == 1 ? " Start" : " Starts");
                if (stats.Crashes > 0) side = stats.Crashes + (stats.Crashes == 1 ? " Absturz" : " Abstürze");
                third = (double.IsNaN(stats.Fps) ? "Ø FPS –" : "Ø " + Util.F(stats.Fps, 1) + " FPS") +
                    (live ? " · läuft gerade" : stats.Last > DateTime.MinValue ? " · zuletzt " + Saves.When(stats.Last) : "");
            }
            TextRenderer.DrawText(g, second, Theme.Ui, new Rectangle(pad, (int)(25 * k), w, h), secondColor, flat);
            if (side.Length > 0) TextRenderer.DrawText(g, side, Theme.Ui, new Rectangle(pad, (int)(25 * k), w, h), Theme.Error, flat | TextFormatFlags.Right);
            TextRenderer.DrawText(g, third, Theme.Ui, new Rectangle(pad, (int)(43 * k), w, h), Theme.Muted, flat);
        }
    }

    /// A small window on top of the game: does not take clicks or focus.
    sealed class OverlayForm : Form
    {
        string[] lines = new string[0];
        Color[] colors = new Color[0];
        public string Corner = "tl";
        public bool OffScreen;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(14, 14, 16);
            Opacity = 0.86;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Bounds = new Rectangle(-20000, -20000, 10, 10);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x20 | 0x80000 | 0x08000000 | 0x8;   // tool window, click-through, layered, no activation, topmost
                return p;
            }
        }

        public void SetLines(string[] text, Color[] color, Screen screen)
        {
            lines = text;
            colors = color;
            int width = 0, height = 0;
            using (Graphics g = CreateGraphics())
            {
                foreach (string line in lines)
                {
                    Size size = TextRenderer.MeasureText(g, line, Theme.OverlayFont, Size.Empty, TextFormatFlags.NoPadding);
                    width = Math.Max(width, size.Width);
                    height += size.Height + 2;
                }
                float k = g.DpiX / 96f;
                int pad = (int)(8 * k), gap = (int)(14 * k);
                var size2 = new Size(width + 2 * pad, height + 2 * pad - 2);
                Rectangle area = screen.Bounds;
                Point at;
                switch (Corner)
                {
                    case "tr": at = new Point(area.Right - size2.Width - gap, area.Top + gap); break;
                    case "bl": at = new Point(area.Left + gap, area.Bottom - size2.Height - gap); break;
                    case "br": at = new Point(area.Right - size2.Width - gap, area.Bottom - size2.Height - gap); break;
                    default: at = new Point(area.Left + gap, area.Top + gap); break;
                }
                if (OffScreen) at = new Point(-20000, -20000);
                Bounds = new Rectangle(at, size2);
            }
            Invalidate();
            if (!OffScreen) Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            float k = g.DpiX / 96f;
            int pad = (int)(8 * k), y = pad;
            for (int i = 0; i < lines.Length; i++)
            {
                TextRenderer.DrawText(g, lines[i], Theme.OverlayFont, new Point(pad, y), i < colors.Length ? colors[i] : Theme.Fore, TextFormatFlags.NoPadding);
                y += TextRenderer.MeasureText(g, lines[i], Theme.OverlayFont, Size.Empty, TextFormatFlags.NoPadding).Height + 2;
            }
        }
    }

    /// Shows a report before it is shared: copy it, or show its file to attach it.
    sealed class ShareDialog : Form
    {
        public ShareDialog(string title, string text, string file)
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = title;
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Font = Theme.Ui;
            ClientSize = new Size(900, 620);
            MinimumSize = new Size(560, 380);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            ShowInTaskbar = false;

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(14);
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(root);

            var note = Theme.MakeLabel("This is the report to pass on. Paths, user and PC names are removed – still, skim it once. " +
                "To send: copy and paste, or attach the file to the message.", Theme.Muted);
            note.MaximumSize = new Size(860, 0);
            note.Margin = new Padding(0, 0, 0, 10);
            root.Controls.Add(note, 0, 0);

            TextBox box = Theme.MakeBox();
            box.Text = text;
            box.BackColor = Theme.Surface;
            root.Controls.Add(box, 0, 1);

            FlowLayoutPanel buttons = Theme.MakeRow();
            buttons.Margin = new Padding(0, 10, 0, 0);
            Button copy = Theme.MakeButton("Copy to clipboard", true);
            copy.Click += delegate
            {
                try { Clipboard.SetText(text.Length == 0 ? " " : text); copy.Text = "Copied ✓"; }
                catch (ExternalException) { MessageBox.Show(this, "The clipboard is busy right now. Please try again.", "Foxhound Monitor"); }
            };
            buttons.Controls.Add(copy);
            if (file != null && File.Exists(file))
            {
                Button show = Theme.MakeButton("Show file in Explorer", false);
                show.Click += delegate { try { Process.Start("explorer.exe", "/select,\"" + file + "\""); } catch (Exception) { } };
                buttons.Controls.Add(show);
            }
            Button close = Theme.MakeButton("Close", false);
            close.Click += delegate { Close(); };
            buttons.Controls.Add(close);
            root.Controls.Add(buttons, 0, 2);
            CancelButton = close;
        }
    }

    sealed class MainForm : Form
    {
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly string shot;
        readonly List<double> shotTimes;
        int shotsTaken;
        readonly DateTime opened = DateTime.Now;
        readonly GpuCounters gpu = new GpuCounters();
        readonly OtherPrograms others = new OtherPrograms();
        DateTime othersAt = DateTime.MinValue;
        readonly OverlayForm overlay = new OverlayForm();
        readonly ToolTip tips = new ToolTip();
        readonly string iniPath = Path.Combine(Program.OutDir, "monitor.ini");
        Session session, last;
        ProcWatch proc;
        DateTime finishAt = DateTime.MaxValue, markedUntil = DateTime.MinValue;
        bool overlayOn = true, rendering, autoplay, askLog = true;
        string foxhoundExe = "";
        readonly Button playButton = Theme.MakeButton("SPIELEN", true);
        readonly CheckBox autoBox = new CheckBox();
        readonly SaveCard[] saveCards = new SaveCard[Saves.Count + 1];
        DateTime savesShown = DateTime.MinValue;
        int shownMessages, marks;

        readonly Label status = Theme.MakeLabel("", Theme.Muted);
        readonly Button overlayButton = Theme.MakeButton("", false);
        readonly ComboBox cornerBox = Theme.MakeCombo(130);
        readonly Tile tFps = new Tile("FPS"), tTime = new Tile("Frame-Zeit p99"), tStutter = new Tile("Frames > 50 ms (60 s)"), tCpu = new Tile("CPU-Thread"),
            tGpu = new Tile("GPU"), tVram = new Tile("VRAM"), tRam = new Tile("RAM");
        readonly Label limit = Theme.MakeLabel("", Theme.Fore), detail = Theme.MakeLabel("", Theme.Muted), gfxLine = Theme.MakeLabel("", Theme.Muted);
        readonly Graph fpsGraph = new Graph(), loadGraph = new Graph();
        readonly TextBox threadsBox = Theme.MakeBox();
        readonly ListBox messages = new ListBox();

        public MainForm(string shot, string after)
        {
            this.shot = shot;
            shotTimes = (after ?? "20").Split(',').Select(v => Util.Num(v.Trim())).Where(v => !double.IsNaN(v)).ToList();
            if (shotTimes.Count == 0) shotTimes.Add(20);
            LoadSettings();

            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Foxhound Monitor";
            BackColor = Theme.Back;
            ForeColor = Theme.Fore;
            Font = Theme.Ui;
            ClientSize = new Size(1240, 910);
            MinimumSize = new Size(900, 600);
            StartPosition = FormStartPosition.CenterScreen;

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(16, 10, 16, 12);
            root.ColumnCount = 1;
            root.RowCount = 8;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 6; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 42));
            Controls.Add(root);

            FlowLayoutPanel head = Theme.MakeRow();
            var title = new Label();
            title.Text = "Foxhound Monitor";
            title.Font = Theme.Title;
            title.ForeColor = Theme.Red;
            title.AutoSize = true;
            title.Margin = new Padding(0, 0, 16, 0);
            status.Margin = new Padding(0, 12, 0, 0);
            head.Controls.Add(title);
            head.Controls.Add(status);
            root.Controls.Add(head, 0, 0);

            FlowLayoutPanel start = Theme.MakeRow();
            playButton.Font = Theme.Big;
            playButton.Padding = new Padding(30, 6, 30, 6);
            playButton.Margin = new Padding(0, 0, 12, 0);
            playButton.Click += delegate { Play(); };
            Button setup = Theme.MakeButton("Foxhound-Einstellungen …", false);
            setup.Margin = new Padding(0, 6, 8, 0);
            setup.Click += delegate { OpenFoxhound(""); };
            Button choose = Theme.MakeButton("Foxhound.exe wählen …", false);
            choose.Margin = new Padding(0, 6, 12, 0);
            choose.Click += delegate { FindFoxhound(true, true); };
            autoBox.Text = "Beim Öffnen gleich spielen";
            autoBox.AutoSize = true;
            autoBox.ForeColor = Theme.Fore;
            autoBox.Margin = new Padding(0, 12, 0, 0);
            autoBox.Checked = autoplay;
            autoBox.CheckedChanged += delegate { autoplay = autoBox.Checked; SaveSettings(); };
            tips.SetToolTip(playButton, "Startet Foxhound.exe mit deinen gespeicherten Einstellungen (wie Play im Launcher). Der Monitor misst automatisch mit.");
            tips.SetToolTip(setup, "Öffnet das Fenster von Foxhound.exe: Auflösung, Bildrate, weitere Schalter. Play dort geht auch – der Monitor misst trotzdem mit.");
            tips.SetToolTip(choose, "Falls Foxhound.exe woanders liegt oder du einen neuen Ordner hast.");
            tips.SetToolTip(autoBox, "Dann reicht ein Doppelklick auf den Monitor: er startet das Spiel sofort.");
            start.Controls.Add(playButton);
            start.Controls.Add(setup);
            start.Controls.Add(choose);
            start.Controls.Add(autoBox);
            root.Controls.Add(start, 0, 1);

            FlowLayoutPanel savesRow = Theme.MakeRow();
            for (int i = 1; i <= Saves.Count; i++)
            {
                int n = i;
                saveCards[n] = new SaveCard(n);
                saveCards[n].Click += delegate { ChooseSave(n); };
                tips.SetToolTip(saveCards[n], "Klick: beim nächsten SPIELEN Spielstand " + n + " laden (Foxhound-Profil " + n + " mit eigenen Saves).");
                savesRow.Controls.Add(saveCards[n]);
            }
            Button fresh = Theme.MakeButton("Neuer Spielstand …", false);
            fresh.Margin = new Padding(4, 14, 0, 0);
            fresh.Click += delegate { NewSave(); };
            tips.SetToolTip(fresh, "Startet das Spiel mit einem leeren Spielstand. Ist keiner frei, kommt der gewählte vorher ins Archiv (verschoben, nicht gelöscht).");
            savesRow.Controls.Add(fresh);
            root.Controls.Add(savesRow, 0, 2);
            RefreshSaves();
            Activated += delegate { if ((DateTime.Now - savesShown).TotalSeconds >= 3) RefreshSaves(); };

            FlowLayoutPanel actions = Theme.MakeRow();
            overlayButton.Click += delegate { overlayOn = !overlayOn; SaveSettings(); UpdateOverlayButton(); if (!overlayOn) overlay.Hide(); };
            cornerBox.Items.AddRange(new object[] { "oben links", "oben rechts", "unten links", "unten rechts" });
            cornerBox.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { "tl", "tr", "bl", "br" }, overlay.Corner));
            cornerBox.SelectedIndexChanged += delegate { overlay.Corner = new[] { "tl", "tr", "bl", "br" }[Math.Max(0, cornerBox.SelectedIndex)]; SaveSettings(); };
            Button mark = Theme.MakeButton("Markieren (Strg+Alt+M)", false);
            mark.Click += delegate { AddMark(); };
            Button report = Theme.MakeButton("Bericht ansehen …", false);
            report.Click += delegate { ShowReport(); };
            Button folder = Theme.MakeButton("Berichte-Ordner", false);
            folder.Click += delegate { try { Directory.CreateDirectory(Program.OutDir); Process.Start("explorer.exe", "\"" + Program.OutDir + "\""); } catch (Exception) { } };
            tips.SetToolTip(overlayButton, "Ein kleines Fenster über dem Spiel mit FPS, Frame-Zeit und Auslastung. Es nimmt keine Klicks an.");
            tips.SetToolTip(mark, "Merkt sich diesen Moment (z. B. „hier ruckelt es“). Im Spiel: Strg+Alt+M. Die Markierung steht im Bericht.");
            tips.SetToolTip(report, "Der Bericht der laufenden oder letzten Sitzung – ohne Pfade, Benutzer- und PC-Namen.");
            actions.Controls.Add(report);
            actions.Controls.Add(mark);
            actions.Controls.Add(overlayButton);
            actions.Controls.Add(Theme.MakeLabel("Overlay-Ecke", Theme.Muted));
            actions.Controls.Add(cornerBox);
            actions.Controls.Add(folder);
            root.Controls.Add(actions, 0, 3);

            FlowLayoutPanel tiles = Theme.MakeRow();
            foreach (Tile t in new[] { tFps, tTime, tStutter, tCpu, tGpu, tVram, tRam }) tiles.Controls.Add(t);
            root.Controls.Add(tiles, 0, 4);
            tips.SetToolTip(tCpu, "Der Thread von victory.exe, der gerade am meisten rechnet. 100 % = ein voller Kern: dann bremst er die Bildrate.");
            tips.SetToolTip(tGpu, "Auslastung der Grafikkarte durch victory.exe (wie im Task-Manager).");

            FlowLayoutPanel why = Theme.MakeRow();
            why.FlowDirection = FlowDirection.TopDown;
            why.WrapContents = false;
            limit.Font = Theme.Big;
            limit.Margin = new Padding(0, 0, 0, 2);
            detail.Margin = new Padding(0, 0, 0, 2);
            gfxLine.Margin = new Padding(0, 0, 0, 6);
            why.Controls.Add(limit);
            why.Controls.Add(detail);
            why.Controls.Add(gfxLine);
            tips.SetToolTip(gfxLine, "Grafik-Check: ob neue Texturen Platz auf der Karte haben, wie viel Grafikspeicher Windows dem Spiel gibt, ob Foxhound das Vorladen von Texturen bremst (zu wenig RAM frei) und wie viele weggelassene Effekte das Spiel schon gebraucht hat. Mehr im Bericht unter „Grafik-Check“.");
            root.Controls.Add(why, 0, 5);

            var graphs = new TableLayoutPanel();
            graphs.Dock = DockStyle.Fill;
            graphs.Margin = new Padding(0);
            graphs.ColumnCount = 2;
            graphs.RowCount = 1;
            graphs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            graphs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            graphs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            fpsGraph.Caption = "Bildrate";
            fpsGraph.Ceiling = 70;
            fpsGraph.Guides = new double[] { 30, 60 };
            fpsGraph.Lines.Add(new Series("FPS", Theme.Good, x => x.Fps));
            fpsGraph.Lines.Add(new Series("1 000 / p99", Theme.Warn, x => x.P99 > 0 ? 1000 / x.P99 : double.NaN));
            fpsGraph.Alarm = x => !double.IsNaN(x.Over100) && x.Over100 > 0;
            loadGraph.Caption = "Auslastung %";
            loadGraph.Ceiling = 100;
            loadGraph.Unit = " %";
            loadGraph.Guides = new double[] { 50, 100 };
            loadGraph.Lines.Add(new Series("CPU-Thread", Theme.Orange, x => x.TopPct));
            loadGraph.Lines.Add(new Series("GPU", Theme.Blue, x => x.Gpu));
            loadGraph.Lines.Add(new Series("VRAM", Theme.Violet, x => Hardware.VramGb > 0 ? x.VramProcMb / 1024 / Hardware.VramGb * 100 : double.NaN));
            loadGraph.Lines.Add(new Series("CPU gesamt", Theme.Muted, x => x.CpuSystem));
            graphs.Controls.Add(fpsGraph, 0, 0);
            graphs.Controls.Add(loadGraph, 1, 0);
            root.Controls.Add(graphs, 0, 6);

            var bottom = new TableLayoutPanel();
            bottom.Dock = DockStyle.Fill;
            bottom.Margin = new Padding(0);
            bottom.ColumnCount = 2;
            bottom.RowCount = 2;
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 360));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            bottom.Controls.Add(Theme.MakeLabel("Threads von victory.exe (100 % = ein Kern)", Theme.Muted), 0, 0);
            bottom.Controls.Add(Theme.MakeLabel("Warnungen und Fehler aus dem Log", Theme.Muted), 1, 0);
            threadsBox.Margin = new Padding(0, 4, 12, 0);
            threadsBox.BackColor = Theme.Surface;
            bottom.Controls.Add(threadsBox, 0, 1);
            messages.Dock = DockStyle.Fill;
            messages.Margin = new Padding(0, 4, 0, 0);
            messages.BackColor = Theme.Surface;
            messages.ForeColor = Theme.Fore;
            messages.BorderStyle = BorderStyle.None;
            messages.Font = Theme.Mono;
            messages.DrawMode = DrawMode.OwnerDrawFixed;
            messages.ItemHeight = TextRenderer.MeasureText("Ag", Theme.Mono).Height + 1;
            messages.IntegralHeight = false;
            messages.HorizontalScrollbar = true;
            messages.HorizontalExtent = 4000;
            messages.DrawItem += DrawMessage;
            bottom.Controls.Add(messages, 1, 1);
            root.Controls.Add(bottom, 0, 7);
            ResumeLayout(true);

            UpdateOverlayButton();
            Waiting("Bereit – klick auf SPIELEN.");
            timer.Interval = 1000;
            timer.Tick += delegate { Tick(); };
            if (shot != null)
            {
                rendering = true;
                StartPosition = FormStartPosition.Manual;
                Location = new Point(-20000, -20000);
                ShowInTaskbar = false;
                overlay.OffScreen = true;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!rendering)
            {
                Rectangle area = Screen.FromControl(this).WorkingArea;
                if (Width > area.Width || Height > area.Height)
                {
                    Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
                    Location = new Point(area.Left, area.Top);
                }
            }
            messages.ItemHeight = TextRenderer.MeasureText("Ag", Theme.Mono).Height + 1;
            Tick();
            timer.Start();
            if (autoplay && session == null) BeginInvoke(new MethodInvoker(Play));
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (shot == null) Native.RegisterHotKey(Handle, 1, 0x0001 | 0x0002 | 0x4000, (uint)Keys.M);   // Alt+Ctrl+M, no repeat
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == 1) AddMark();
            base.WndProc(ref m);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            timer.Stop();
            if (session != null && !session.Finished)
            {
                session.MonitorClosed = true;
                try { File.WriteAllText(session.ReportPath, Report.Build(session), new UTF8Encoding(false)); }
                catch (Exception) { }
                Saves.Record(session);
                session.Dispose();
            }
            if (shot == null) Native.UnregisterHotKey(Handle, 1);
            overlay.Close();
            base.OnFormClosing(e);
        }

        void LoadSettings()
        {
            try
            {
                foreach (string line in Util.ReadLinesShared(iniPath))
                {
                    if (line.StartsWith("overlay=", StringComparison.Ordinal)) overlayOn = line.Substring(8).Trim() != "0";
                    if (line.StartsWith("corner=", StringComparison.Ordinal)) overlay.Corner = line.Substring(7).Trim();
                    if (line.StartsWith("foxhound=", StringComparison.Ordinal)) foxhoundExe = line.Substring(9).Trim();
                    if (line.StartsWith("autoplay=", StringComparison.Ordinal)) autoplay = line.Substring(9).Trim() == "1";
                    if (line.StartsWith("asklog=", StringComparison.Ordinal)) askLog = line.Substring(7).Trim() != "0";
                }
            }
            catch (Exception) { }
        }

        void SaveSettings()
        {
            try
            {
                File.WriteAllText(iniPath, "overlay=" + (overlayOn ? "1" : "0") + "\r\ncorner=" + overlay.Corner + "\r\nfoxhound=" + foxhoundExe +
                    "\r\nautoplay=" + (autoplay ? "1" : "0") + "\r\nasklog=" + (askLog ? "1" : "0") + "\r\n");
            }
            catch (Exception) { }
        }

        void UpdateOverlayButton() { overlayButton.Text = overlayOn ? "Overlay: an" : "Overlay: aus"; }

        void Waiting(string text)
        {
            status.Text = text;
            status.ForeColor = Theme.Muted;
        }

        void Tick()
        {
            playButton.Enabled = session == null || session.Ended;
            if (session == null)
            {
                bool preparing;
                ProcWatch found = ProcWatch.FindGame(out preparing);
                if (found != null) Begin(found);
                else if (last == null) Waiting(preparing ? "Bereitet vor: Shader und Pipelines werden übersetzt …" : "Bereit – klick auf SPIELEN.");
                else if (preparing) Waiting("Bereitet vor: Shader und Pipelines werden übersetzt …");
            }
            if (session != null)
            {
                if (session.Log == null)
                {
                    string path = LogWatch.Find(session.Start);
                    if (path != null) session.Log = new LogWatch(path);
                }
                if (session.Log != null) session.Log.Poll();
                if (!session.Ended)
                {
                    var s = new Sample();
                    s.At = DateTime.Now;
                    s.T = (s.At - session.Start).TotalSeconds;
                    proc.Sample(s);
                    if (proc.Exited) End();
                    else
                    {
                        gpu.Sample(proc.Pid, s);
                        if ((DateTime.Now - othersAt).TotalSeconds >= 5)
                        {
                            others.Sample(proc.Pid, gpu.DedicatedByPid);
                            session.AddOthers(others.Now);
                            othersAt = DateTime.Now;
                        }
                        session.TakeLayer(s);
                        TakeTitle(s);
                        session.Add(s);
                        Show(s);
                    }
                }
                ShowMessages();
                if (session != null && session.Ended && DateTime.Now >= finishAt) Finish();
            }
            ShowRunning();
            if (shot != null && shotsTaken < shotTimes.Count && (DateTime.Now - opened).TotalSeconds >= shotTimes[shotsTaken])
            {
                Render(shotsTaken + 1);
                shotsTaken++;
                if (shotsTaken >= shotTimes.Count) Close();
            }
        }

        /// The graphics check in one line: room for new textures, the card's memory Windows gives the game, the brake
        /// on texture loading for want of RAM, effects left out that the game wanted, draws without a pipeline.
        string GfxText(out Color color)
        {
            color = Theme.Muted;
            if (session == null || session.Log == null) return "";
            GfxStats g = session.Log.Gfx;
            var parts = new List<string>();
            if (g.Looks.Count > 0)
            {
                parts.Add(g.NoRoomNow ? "Texturen: KEIN PLATZ, neue warten" : "Texturen: Platz ok");
                if (g.NoRoomNow) color = Theme.Orange;
            }
            if (!double.IsNaN(g.BudgetNow)) parts.Add("Windows gibt dem Spiel " + Util.Size(g.BudgetNow) + " von " + Util.F(Hardware.VramGb, 0) + " GB Grafikspeicher");
            if (g.PressureNow) { parts.Add("RAM-Bremse für Texturen an (unter 3 GB frei)"); color = Theme.Orange; }
            if (g.LeftOut.Count > 0 || g.ListedAll > 0) parts.Add("fehlende Effekte gebraucht: " + (g.FirstWanted.Count + g.CrashListAsked.Count));
            if (!double.IsNaN(g.DroppedNow)) parts.Add("ohne Pipeline " + Util.F(g.DroppedNow, 0) + "/Bild");
            return parts.Count == 0 ? "" : "Grafik-Check: " + string.Join(" · ", parts.ToArray());
        }

        /// The frame rate from the game's title for a second the log has none for (Log "Warnings only": never).
        /// A title unchanged for 3.5 s gives nothing: its numbers are old.
        void TakeTitle(Sample s)
        {
            if (!double.IsNaN(s.Fps)) { s.FpsFrom = "Log"; return; }
            double fps, ms, draws, still;
            if (!proc.Title(out fps, out ms, out draws, out still) || still >= 3.5) return;
            s.Fps = fps;
            s.MsFrame = ms;
            if (double.IsNaN(s.Draws)) s.Draws = draws;
            s.FpsFrom = "Titel";
            session.TitleSeconds++;
        }

        void Begin(ProcWatch found)
        {
            proc = found;
            proc.FollowTitle();
            others.Prime();
            othersAt = DateTime.Now;
            session = new Session(found.Pid, found.Name, true);
            session.Profile = Saves.Chosen();
            shownMessages = 0;
            marks = 0;
            messages.Items.Clear();
            status.Text = "Spiel läuft – Aufnahme seit " + session.Start.ToString("HH:mm:ss", Util.Inv);
            status.ForeColor = Theme.Good;
        }

        void End()
        {
            session.Ended = true;
            session.End = DateTime.Now;
            session.HasExitCode = proc.HasExitCode;
            session.ExitCode = proc.ExitCode;
            finishAt = DateTime.Now.AddSeconds(6);
            overlay.Hide();
            status.Text = "Spiel beendet – werte aus …";
            status.ForeColor = Theme.Warn;
        }

        void Finish()
        {
            if (session.Log == null)
            {
                string path = LogWatch.Find(session.Start);
                if (path != null) session.Log = new LogWatch(path);
            }
            if (session.Log != null) session.Log.Poll();
            session.CrashFile = CrashLog.Of(session.Pid);
            session.Events = EventScan.Between(session.Start.AddSeconds(-30), DateTime.Now);
            session.Finished = true;
            string text = Report.Build(session);
            try { File.WriteAllText(session.ReportPath, text, new UTF8Encoding(false)); }
            catch (Exception) { }
            Saves.Record(session);
            session.Dispose();
            if (proc != null) { proc.Dispose(); proc = null; }
            last = session;
            session = null;
            finishAt = DateTime.MaxValue;
            RefreshSaves();
            bool bad = last.Bad;
            status.Text = (bad ? "ABSTURZ / FEHLER erkannt" : "Sitzung beendet") + " – Bericht gespeichert (" + Path.GetFileName(last.ReportPath) + "). Wartet auf den nächsten Start.";
            status.ForeColor = bad ? Theme.Error : Theme.Good;
            limit.Text = bad ? "Das Spiel ist abgestürzt oder mit einem Fehler beendet. Der Bericht ist gespeichert: „Bericht ansehen …“."
                : "Sitzung beendet. Der Bericht ist gespeichert: „Bericht ansehen …“. Die Kacheln zeigen die letzte Sekunde.";
            limit.ForeColor = bad ? Theme.Error : Theme.Good;
            if (bad && !rendering)
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
                new ShareDialog("Foxhound Monitor – Bericht (Absturz)", text, last.ReportPath).Show(this);
            }
        }

        /// Foxhound.exe: the one chosen before, the one beside this program, or (asking) one the user picks.
        string FindFoxhound(bool ask, bool again)
        {
            if (!again)
            {
                if (foxhoundExe.Length > 0 && File.Exists(foxhoundExe)) return foxhoundExe;
                string beside = Path.Combine(Application.StartupPath, "Foxhound.exe");
                if (File.Exists(beside)) return beside;
            }
            if (!ask) return null;
            using (var dialog = new OpenFileDialog())
            {
                dialog.Title = "Wo liegt Foxhound.exe?";
                dialog.Filter = "Foxhound.exe|Foxhound.exe|Programme (*.exe)|*.exe";
                dialog.CheckFileExists = true;
                try { if (foxhoundExe.Length > 0) dialog.InitialDirectory = Path.GetDirectoryName(foxhoundExe); }
                catch (Exception) { }
                if (dialog.ShowDialog(this) != DialogResult.OK) return null;
                string name = Path.GetFileName(dialog.FileName);
                if (name.StartsWith("victory", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Foxhound Monitor", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, "Bitte Foxhound.exe auswählen – den Launcher, nicht " + name + ".", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return null;
                }
                foxhoundExe = dialog.FileName;
                SaveSettings();
                status.Text = "Foxhound.exe gemerkt. Klick auf SPIELEN.";
                status.ForeColor = Theme.Good;
                return foxhoundExe;
            }
        }

        /// The saves' numbers and which one Foxhound starts next.
        void RefreshSaves()
        {
            SaveStats[] stats = Saves.Stats();
            int chosen = Saves.Chosen();
            for (int n = 1; n <= Saves.Count; n++) saveCards[n].Set(stats[n], Saves.Used(n), n == chosen);
            ShowRunning();
            savesShown = DateTime.Now;
        }

        /// The save the running game plays with counts its time live.
        void ShowRunning()
        {
            int live = session != null && !session.Ended ? Saves.Of(session) : 0;
            for (int n = 1; n <= Saves.Count; n++) saveCards[n].SetRunning(n == live ? (DateTime.Now - session.Start).TotalSeconds : 0);
        }

        /// Foxhound's settings are changed only while it is closed: it keeps them in memory and saves them over ours.
        bool FoxhoundClosed(string what)
        {
            if (!LauncherSettings.Open()) return true;
            MessageBox.Show(this, "Foxhound ist gerade offen (das Spiel oder sein Fenster) und würde die Änderung wieder überschreiben. " +
                "Bitte erst Foxhound schließen, dann " + what + ".", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        /// Chooses save `n` for the next start (Foxhound's profile).
        void ChooseSave(int n)
        {
            if (Saves.Chosen() == n) { status.Text = "Spielstand " + n + " ist gewählt – klick auf SPIELEN."; status.ForeColor = Theme.Good; return; }
            if (!FoxhoundClosed("den Spielstand wählen")) return;
            if (!LauncherSettings.Set("profile", n.ToString(Util.Inv)))
            {
                MessageBox.Show(this, "Die Auswahl ließ sich nicht in Foxhounds Einstellungen speichern.", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RefreshSaves();
            status.Text = "Spielstand " + n + " gewählt – klick auf SPIELEN.";
            status.ForeColor = Theme.Good;
        }

        /// Starts the game with an empty save: a free profile, else the chosen one after putting its save away.
        void NewSave()
        {
            if (session != null && !session.Ended)
            {
                MessageBox.Show(this, "Erst das Spiel beenden – dann geht ein neuer Spielstand.", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!FoxhoundClosed("einen neuen Spielstand anlegen")) return;
            SaveStats[] stats = Saves.Stats();
            int chosen = Saves.Chosen(), target = 0;
            if (!Saves.Used(chosen)) target = chosen;
            for (int n = 1; n <= Saves.Count && target == 0; n++) if (!Saves.Used(n)) target = n;
            if (target > 0)
            {
                if (MessageBox.Show(this, "Spielstand " + target + " ist frei. Das Spiel startet jetzt damit – ohne Save, also von vorn.\n\nDie anderen Spielstände bleiben, wie sie sind.",
                    "Foxhound Monitor – Neuer Spielstand", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                if (stats[target].Sessions > 0) Saves.Restart(target, "");
            }
            else
            {
                if (MessageBox.Show(this, "Alle 4 Spielstände haben ein Save.\n\nDen gewählten Spielstand " + chosen + " (" + Saves.Describe(stats[chosen]) + ") ins Archiv verschieben und damit von vorn anfangen?\n\n" +
                    "Gelöscht wird nichts: der alte Spielstand kommt nach AppData\\Local\\victory\\archiv und lässt sich zurückholen. " +
                    "Lieber einen anderen ersetzen? Abbrechen, dessen Karte anklicken und nochmal „Neuer Spielstand …“.",
                    "Foxhound Monitor – Neuer Spielstand", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
                string error;
                if (Saves.Archive(chosen, out error) == null)
                {
                    MessageBox.Show(this, "Der Spielstand ließ sich nicht verschieben (" + error + "). Es wurde nichts geändert.", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                target = chosen;
            }
            if (target != chosen && !LauncherSettings.Set("profile", target.ToString(Util.Inv)))
            {
                MessageBox.Show(this, "Die Auswahl ließ sich nicht in Foxhounds Einstellungen speichern.", "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                RefreshSaves();
                return;
            }
            RefreshSaves();
            Play();
        }

        void Play()
        {
            if (session != null && !session.Ended) { status.Text = "Das Spiel läuft schon."; return; }
            if (!CheckLog()) return;
            if (!OpenFoxhound("--play")) return;
            status.Text = "Foxhound startet das Spiel … (nach einem Update werden zuerst die Shader vorbereitet, das dauert ein paar Minuten)";
            status.ForeColor = Theme.Warn;
        }

        /// Foxhound's "Log" on "Warnings only" leaves the layer's frame lines out (frame times, stutter, the bottleneck):
        /// asks to set it to "Full" (once more after "no" only when asked to). False: cancelled.
        bool CheckLog()
        {
            if (!askLog || !LauncherSettings.LogWarn()) return true;
            if (LauncherSettings.Open())
            {
                status.Text = "Tipp: In Foxhound steht „Log“ auf „Warnings only“ – für Frame-Zeiten und Ruckler dort „Full“ wählen.";
                status.ForeColor = Theme.Warn;
                return true;
            }
            DialogResult answer = MessageBox.Show(this,
                "In Foxhound steht „Log“ auf „Warnings only“. Dann schreibt die Layer keine Frame-Zeilen: der Monitor sieht nur die FPS im Fenstertitel, " +
                "ohne Frame-Zeiten, Ruckler und Engpass.\n\nAuf „Full“ umstellen? Nur diese eine Einstellung ändert sich (das Log wird etwa 50 MB pro Stunde groß, " +
                "Foxhound behält die letzten 8).\n\nNein: so lassen und nicht mehr fragen.",
                "Foxhound Monitor", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel) return false;
            if (answer == DialogResult.No) { askLog = false; SaveSettings(); return true; }
            if (!LauncherSettings.SetLogFull())
                MessageBox.Show(this, "Die Einstellung ließ sich nicht ändern. Bitte unter „Foxhound-Einstellungen …“ bei „Log“ „Full“ wählen.", "Foxhound Monitor",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return true;
        }

        /// Starts Foxhound.exe with `args` ("--play": at once with the saved settings; "": its window).
        bool OpenFoxhound(string args)
        {
            string exe = FindFoxhound(true, false);
            if (exe == null) return false;
            try
            {
                var psi = new ProcessStartInfo(exe, args);
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Foxhound.exe ließ sich nicht starten: " + ex.Message, "Foxhound Monitor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        void AddMark()
        {
            if (session == null || session.Ended) { status.Text = "Markieren geht nur, während das Spiel läuft."; return; }
            marks++;
            session.Mark("Markierung " + marks);
            markedUntil = DateTime.Now.AddSeconds(3);
            status.Text = "Markierung " + marks + " gesetzt (" + Util.Clock((DateTime.Now - session.Start).TotalSeconds) + ").";
        }

        void ShowReport()
        {
            string text = null, file = null;
            if (session != null) { text = Report.Build(session); file = null; }
            else if (last != null) { file = last.ReportPath; text = File.Exists(file) ? File.ReadAllText(file) : Report.Build(last); }
            else
            {
                try
                {
                    string newest = Directory.Exists(Program.OutDir) ? Directory.GetFiles(Program.OutDir, "bericht-*.txt").OrderByDescending(f => f, StringComparer.Ordinal).FirstOrDefault() : null;
                    if (newest != null) { file = newest; text = File.ReadAllText(newest); }
                }
                catch (Exception) { }
            }
            if (text == null) { MessageBox.Show(this, "Noch kein Bericht: er entsteht, sobald das Spiel einmal gelaufen ist.", "Foxhound Monitor"); return; }
            using (var d = new ShareDialog("Foxhound Monitor – Bericht", text, file)) d.ShowDialog(this);
        }

        void Show(Sample s)
        {
            List<Sample> all = session.Samples;
            bool layer = session.Log != null && session.Log.RecordsSeen > 0, titled = s.FpsFrom == "Titel";
            tFps.Set(Util.F(s.Fps, 0), "ms/Frame " + Util.F(s.MsFrame, 1) + (titled ? " (Titel)" : ""), Theme.ForFps(s.Fps));
            tTime.Set(Util.F(s.P99, 0) + " ms", "Median " + Util.F(s.Median, 1) + " · max " + Util.F(s.Longest, 0), double.IsNaN(s.P99) ? Theme.Muted : s.P99 > 50 ? Theme.Error : s.P99 > 40 ? Theme.Warn : Theme.Good);
            double over50 = 0, over100 = 0;
            for (int i = Math.Max(0, all.Count - 60); i < all.Count; i++)
            {
                if (!all[i].Play) continue;
                if (!double.IsNaN(all[i].Over50)) over50 += all[i].Over50;
                if (!double.IsNaN(all[i].Over100)) over100 += all[i].Over100;
            }
            tStutter.Set(Util.F(over50, 0), "davon " + Util.F(over100, 0) + " über 100 ms", over100 > 0 ? Theme.Error : over50 > 10 ? Theme.Warn : Theme.Good);
            if (!layer && session.TitleSeconds > 0)
            {
                tTime.Set("–", "nur mit Log „Full“", Theme.Muted);
                tStutter.Set("–", "nur mit Log „Full“", Theme.Muted);
            }
            tCpu.Set(Util.F(s.TopPct, 0) + " %", s.TopName.Length > 0 ? s.TopName : "–", !double.IsNaN(s.TopPct) && s.TopPct >= 90 ? Theme.Warn : Theme.Fore);
            tGpu.Set(Util.F(s.Gpu, 0) + " %", gpu.Ok ? "laut Layer " + Util.F(s.CardBusy, 0) + " %" : "Zähler fehlen", !double.IsNaN(s.Gpu) && s.Gpu >= 95 ? Theme.Warn : Theme.Fore);
            tVram.Set(Util.Size(s.VramProcMb), "von " + Util.F(Hardware.VramGb, 0) + " GB",
                Hardware.VramGb > 0 && s.VramProcMb / 1024 > Hardware.VramGb * 0.92 ? Theme.Warn : Theme.Fore);
            tRam.Set(Util.Size(s.RamProcMb), "Commit " + Util.F(s.SysCommitMb / 1024, 0) + "/" + Util.F(s.SysCommitLimitMb / 1024, 0) + " GB",
                s.SysCommitLimitMb > 0 && s.SysCommitMb > s.SysCommitLimitMb * 0.9 ? Theme.Error : Theme.Fore);

            string why;
            Color color = Theme.Fore;
            if (double.IsNaN(s.Fps))
            {
                why = session.Log == null ? "Noch keine Frame-Daten: kein Log gefunden und keine FPS im Fenstertitel." : "Noch keine Frame-Daten (Ladebildschirm oder Shader werden vorbereitet).";
                color = Theme.Muted;
            }
            else if (!layer && s.Limit == "CPU")
            {
                why = string.Format(Util.De, "Engpass: CPU – der Thread „{0}“ läuft zu {1} % (Details nur mit Foxhound-Log „Full“).", s.TopName, Util.F(s.TopPct, 0));
                color = Theme.Orange;
            }
            else if (!layer)
            {
                why = session.Log != null && session.Log.Header.Contains("VICTORY_LOG=warn")
                    ? "FPS aus dem Fenstertitel. Foxhound-Log steht auf „Warnings only“ – für Frame-Zeiten und Ruckler: Log → Full."
                    : "FPS aus dem Fenstertitel – noch keine Frame-Zeilen im Log.";
                color = Theme.Muted;
            }
            else if (s.Limit == "CPU")
            {
                why = string.Format(Util.De, "Engpass: CPU – der Submit-Thread bereitet {0} ms pro Frame vor (Kopien {1} ms, {2} MB), die Karte wartet {3} ms auf ihn.",
                    Util.F(s.PrepMs, 1), Util.F(s.CopyMs, 1), Util.F(s.CopyMb, 0), Util.F(s.BehindMs, 1));
                color = Theme.Orange;
            }
            else if (s.Limit == "GPU")
            {
                why = string.Format(Util.De, "Engpass: GPU – der Submit-Thread wartet {0} ms pro Frame auf die Karte (laut Layer zu {1} % belegt).", Util.F(s.StoodMs, 1), Util.F(s.CardBusy, 0));
                color = Theme.Blue;
            }
            else if (s.Fps >= 29) { why = "Kein Engpass zu sehen: das 30-FPS-Limit ist erreicht."; color = Theme.Good; }
            else why = "Kein eindeutiger Engpass in dieser Sekunde.";
            bool full = !double.IsNaN(s.SysCommitLimitMb) && s.SysCommitMb > s.SysCommitLimitMb * 0.9;
            if (full || (!double.IsNaN(s.AvailMb) && s.AvailMb < 1500))
            {
                string top = string.Join(", ", others.Now.Where(o => o.CommitMb >= 1024).Take(2).Select(o => o.Name + " " + Util.Size(o.CommitMb)).ToArray());
                why = (full ? string.Format(Util.De, "Speicher fast voll ({0} von {1} GB zugesagt)", Util.F(s.SysCommitMb / 1024, 0), Util.F(s.SysCommitLimitMb / 1024, 0))
                    : "RAM fast voll (" + Util.Size(s.AvailMb) + " frei)") + ": Windows lagert aus, das ruckelt." + (top.Length > 0 ? " Größte andere: " + top + "." : "");
                color = Theme.Error;
            }
            if (DateTime.Now < markedUntil) why = "✓ Markierung gesetzt – " + why;
            limit.Text = why;
            limit.ForeColor = color;
            detail.Text = string.Format(Util.De, "Draws/Frame {0} · ohne Pipeline {1} · in Arbeit {2} · CPU gesamt {4} % · victory.exe {5} Kerne · GPU geteilt {6} · RAM frei {9} · Auslagerung {10} MB/s · Lesen {7} MB/s · {8}",
                Util.F(s.Draws, 0), Util.F(s.Dropped, 0), Util.F(s.Making, 0), Util.F(s.GpuMs, 1), Util.F(s.CpuSystem, 0), Util.F(s.ProcCores, 1), Util.Size(s.SharedMb), Util.F(s.ReadMBs, 0), Util.Clock(s.T),
                Util.Size(s.AvailMb), Util.F(s.PageInMBs, 0));
            Color gfxColor;
            gfxLine.Text = GfxText(out gfxColor);
            gfxLine.ForeColor = gfxColor;

            fpsGraph.SetData(all);
            loadGraph.SetData(all);
            var t = new StringBuilder();
            foreach (var th in s.Threads) t.AppendLine(string.Format(Util.De, "{0,-30} {1,5} %", th.Key.Length > 30 ? th.Key.Substring(0, 30) : th.Key, Util.F(th.Value, 0)));
            if (s.Threads.Count == 0) t.AppendLine("(noch keine Daten)");
            threadsBox.Text = t.ToString();

            if (overlayOn)
            {
                IntPtr window = proc.Window();
                Screen screen = window != IntPtr.Zero ? Screen.FromHandle(window) : Screen.PrimaryScreen;
                string first = "FPS " + Util.F(s.Fps, 0) + "  " + Util.F(s.MsFrame, 1) + " ms" + (double.IsNaN(s.P99) ? "" : "  p99 " + Util.F(s.P99, 0) + " ms");
                string second = "CPU-Thread " + Util.F(s.TopPct, 0) + " %  GPU " + Util.F(s.Gpu, 0) + " %" + (s.Limit.Length > 0 ? "  · Engpass " + s.Limit : "");
                string third = "VRAM " + Util.F(s.VramProcMb / 1024, 1) + "/" + Util.F(Hardware.VramGb, 0) + " GB  RAM " + Util.F(s.RamProcMb / 1024, 1) + " GB";
                var text = new List<string> { first, second, third };
                var colors = new List<Color> { Theme.ForFps(s.Fps), !double.IsNaN(s.TopPct) && s.TopPct >= 90 ? Theme.Warn : Theme.Fore, Theme.Muted };
                if (DateTime.Now < markedUntil) { text.Add("✓ markiert"); colors.Add(Theme.Good); }
                if (!overlay.Visible) overlay.Show();
                overlay.SetLines(text.ToArray(), colors.ToArray(), screen);
            }
        }

        void ShowMessages()
        {
            if (session == null || session.Log == null) return;
            int total = session.Log.MessageTotal;
            if (total <= shownMessages) return;
            List<LogLine> list = session.Log.Messages;
            int fresh = Math.Min(total - shownMessages, list.Count);
            messages.BeginUpdate();
            foreach (LogLine line in list.Skip(list.Count - fresh)) messages.Items.Add(line);
            while (messages.Items.Count > 500) messages.Items.RemoveAt(0);
            messages.EndUpdate();
            messages.TopIndex = Math.Max(0, messages.Items.Count - 1);
            shownMessages = total;
        }

        void DrawMessage(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= messages.Items.Count) return;
            var line = (LogLine)messages.Items[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (var back = new SolidBrush(selected ? Theme.Border : Theme.Surface)) e.Graphics.FillRectangle(back, e.Bounds);
            string text = line.Text.Length > 600 ? line.Text.Substring(0, 600) + " …" : line.Text;
            TextRenderer.DrawText(e.Graphics, text, Theme.Mono, new Point(e.Bounds.Left + 4, e.Bounds.Top), line.Level >= 3 ? Theme.Error : Theme.Warn,
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        /// --screenshot: the window (and the overlay, if shown) as PNG files.
        void Render(int index)
        {
            string png = shotTimes.Count > 1 ? Path.ChangeExtension(shot, null) + "-" + index + ".png" : shot;
            using (var bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                bmp.Save(png, ImageFormat.Png);
            }
            if (overlay.Visible && overlay.Width > 10)
            {
                using (var bmp = new Bitmap(overlay.Width, overlay.Height))
                {
                    overlay.DrawToBitmap(bmp, new Rectangle(0, 0, overlay.Width, overlay.Height));
                    bmp.Save(Path.ChangeExtension(png, null) + "-overlay.png", ImageFormat.Png);
                }
            }
        }
    }
}
