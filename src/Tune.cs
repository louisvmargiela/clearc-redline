using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Windows DLLs are only ever loaded from System32, so a planted copy next to the app is ignored.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace Redline
{
    // KTuning. The rules:
    // 1. Read the parts first. If anything cannot be read, do not touch it.
    // 2. Never stack on top of another overclock.
    // 3. Small steps, a check after each one, then back off. Any mistake puts the card back to stock.
    // 4. Voltage is never raised, and nothing is saved in the card. A restart always clears it.

    class StopTune : Exception { public StopTune(string s) : base(s) { } }

    // The driver gave up on the work, which is what a clock that is too high looks like.
    class LoadDied : Exception { public LoadDied(string s) : base(s) { } }

    class CardNow { public int Temp, Clock, Watts, Use; }

    interface ILoad : IDisposable
    {
        void Learn();
        bool Round(bool light, out double work, out double seconds); // false: a wrong answer
    }

    interface ICard
    {
        string Name { get; }
        string Driver { get; }
        string Why { get; }          // null when it can be tuned
        int CoreMax { get; }         // MHz
        int PowerMin { get; }        // watts
        int PowerStock { get; }
        int PowerMax { get; }
        int HotLimit { get; }        // we stop here
        int CoreNow();
        int PowerNow();
        int? Curve();                // MHz another app added to the curve, null when it cannot be read
        CardNow Read();
        void SetCore(int mhz);
        void SetPower(int watts);
        void SetCap(int mhz);        // 0 takes the cap off
        ILoad NewLoad();
    }

    // What KTuning remembers. Kept in ktuning.json.
    class TuneState
    {
        public string Card = "", Driver = "", Mode = "", When = "";
        public int Core, Power, Cap;
        public double Gain;
        public bool Saved, Untested;
        public bool On;
        public int OnCore, OnPower, OnCap;
        // Written before every step, so a crash is noticed the next time the app opens.
        public int Trying, TryPower, CrashedAt;
        public int CpuSet, CpuPassed = -1, CpuFailed = -1;
        public bool CpuTrying;

        static TuneState current;
        public static TuneState Current { get { if (current == null) current = Store.Load<TuneState>("ktuning.json"); return current; } }
        public static void Reset() { current = null; }
        public static void Save() { Store.Save("ktuning.json", Current); }
    }

    // ---------- the real card ----------

    class NvCard : ICard
    {
        [StructLayout(LayoutKind.Sequential)] struct Off { public uint Version; public int Type, State, Offset, Min, Max; }
        [StructLayout(LayoutKind.Sequential)] struct Use2 { public uint Gpu, Mem; }
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint n);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr d);
        [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlDeviceGetName(IntPtr d, StringBuilder s, uint len);
        [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlSystemGetDriverVersion(StringBuilder s, uint len);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetArchitecture(IntPtr d, out uint a);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockOffsets(IntPtr d, ref Off o);
        [DllImport("nvml.dll")] static extern int nvmlDeviceSetClockOffsets(IntPtr d, ref Off o);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerManagementLimitConstraints(IntPtr d, out uint min, out uint max);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerManagementDefaultLimit(IntPtr d, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerManagementLimit(IntPtr d, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceSetPowerManagementLimit(IntPtr d, uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperatureThreshold(IntPtr d, int kind, out uint t);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr d, int kind, out uint t);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr d, int kind, out uint mhz);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr d, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr d, out Use2 u);
        [DllImport("nvml.dll")] static extern int nvmlDeviceSetGpuLockedClocks(IntPtr d, uint min, uint max);
        [DllImport("nvml.dll")] static extern int nvmlDeviceResetGpuLockedClocks(IntPtr d);

        [DllImport("nvapi64.dll", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr Ask1(uint id);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Start();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int List([Out] IntPtr[] h, out int n);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Get(IntPtr h, IntPtr data);

        const int MostCore = 150; // our own limit, far under what the driver would accept
        IntPtr dev;

        public string Name { get; private set; }
        public string Driver { get; private set; }
        public string Why { get; private set; }
        public int CoreMax { get; private set; }
        public int PowerMin { get; private set; }
        public int PowerStock { get; private set; }
        public int PowerMax { get; private set; }
        public int HotLimit { get; private set; }

        public NvCard()
        {
            Name = "Graphics card";
            Driver = "";
            try { Why = Open(); }
            catch (DllNotFoundException) { Why = "No NVIDIA card found. KTuning only knows NVIDIA cards for now, and it will not guess."; }
            catch (EntryPointNotFoundException) { Why = "Your NVIDIA driver is too old for this. Update it first."; }
        }

        string Open()
        {
            uint n, a, min, max, stock, slow;
            if (nvmlInit_v2() != 0 || nvmlDeviceGetCount_v2(out n) != 0 || n == 0) return "No NVIDIA card found. KTuning only knows NVIDIA cards for now, and it will not guess.";
            if (nvmlDeviceGetHandleByIndex_v2(0, out dev) != 0) return "The driver did not answer.";
            StringBuilder s = new StringBuilder(96);
            if (nvmlDeviceGetName(dev, s, 96) == 0) Name = s.ToString();
            s = new StringBuilder(80);
            if (nvmlSystemGetDriverVersion(s, 80) == 0) Driver = s.ToString();
            if (n > 1) return "There is more than one NVIDIA card. KTuning only does PCs with one.";
            if (Name.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) >= 0 || Name.IndexOf("Max-Q", StringComparison.OrdinalIgnoreCase) >= 0 || CpuSpecs.Read().Laptop) return "This is a laptop. Heat is too tight in a laptop, so KTuning leaves it alone.";
            if (nvmlDeviceGetArchitecture(dev, out a) != 0 || a < 6) return "This card is older than what KTuning knows (GTX 16, RTX 20 and newer).";
            Off o = Ask(0);
            if (nvmlDeviceGetPowerManagementLimitConstraints(dev, out min, out max) != 0 || nvmlDeviceGetPowerManagementDefaultLimit(dev, out stock) != 0) return "The card does not share its power limits, so KTuning will not touch it.";
            if (nvmlDeviceGetTemperatureThreshold(dev, 1, out slow) != 0 || slow < 70) return "The card does not share its heat limit, so KTuning will not touch it.";
            CoreMax = Math.Min(MostCore, o.Max);
            PowerMin = (int)(min / 1000);
            PowerStock = (int)(stock / 1000);
            PowerMax = (int)(max / 1000);
            HotLimit = Math.Min(84, (int)slow - 8);
            return CoreMax < 45 ? "The driver does not allow a higher clock on this card." : null;
        }

        static void Need(int code, string what)
        {
            if (code == 0) return;
            throw new StopTune(code == 4 ? "Windows did not allow it. Open the app as admin." : code == 3 ? "This card does not support it: " + what + "." : "The driver said no (" + code + "): " + what + ".");
        }

        Off Ask(int state)
        {
            Off o = new Off { Version = 24u | (1u << 24), Type = 0, State = state };
            Need(nvmlDeviceGetClockOffsets(dev, ref o), "read the clock");
            return o;
        }

        public int CoreNow() { return Ask(0).Offset; }
        public int PowerNow() { uint w; Need(nvmlDeviceGetPowerManagementLimit(dev, out w), "read the power limit"); return (int)(w / 1000); }

        // Afterburner writes to the voltage curve, and the normal driver call does not show that. Read only.
        public int? Curve()
        {
            IntPtr data = IntPtr.Zero;
            try
            {
                IntPtr a = Ask1(0x0150E828), b = Ask1(0xE5AC921F), c = Ask1(0x23F1B133);
                if (a == IntPtr.Zero || b == IntPtr.Zero || c == IntPtr.Zero) return null;
                IntPtr[] cards = new IntPtr[64];
                int n;
                if (((Start)Marshal.GetDelegateForFunctionPointer(a, typeof(Start)))() != 0) return null;
                if (((List)Marshal.GetDelegateForFunctionPointer(b, typeof(List)))(cards, out n) != 0 || n != 1) return null;
                const int size = 9248;
                data = Marshal.AllocHGlobal(size);
                Marshal.Copy(new byte[size], 0, data, size);
                Marshal.WriteInt32(data, size | (1 << 16));
                for (int i = 4; i < 20; i++) Marshal.WriteByte(data, i, 0xFF);
                if (((Get)Marshal.GetDelegateForFunctionPointer(c, typeof(Get)))(cards[0], data) != 0) return null;
                int most = 0;
                for (int i = 20; i < size; i += 4)
                {
                    int v = Marshal.ReadInt32(data, i);
                    if (v > -1000000 && v < 1000000 && Math.Abs(v) >= 1000 && Math.Abs(v) > Math.Abs(most)) most = v;
                }
                return most / 1000;
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            finally { if (data != IntPtr.Zero) Marshal.FreeHGlobal(data); }
        }

        public CardNow Read()
        {
            uint t, c, w;
            Use2 u;
            // No heat reading means no tuning.
            Need(nvmlDeviceGetTemperature(dev, 0, out t), "read the heat");
            Need(nvmlDeviceGetClockInfo(dev, 0, out c), "read the speed");
            return new CardNow { Temp = (int)t, Clock = (int)c, Watts = nvmlDeviceGetPowerUsage(dev, out w) == 0 ? (int)(w / 1000) : 0, Use = nvmlDeviceGetUtilizationRates(dev, out u) == 0 ? (int)u.Gpu : 0 };
        }

        public void SetCore(int mhz)
        {
            Off o = new Off { Version = 24u | (1u << 24), Type = 0, State = 0, Offset = mhz };
            Need(nvmlDeviceSetClockOffsets(dev, ref o), "set the clock");
            if (CoreNow() != mhz) throw new StopTune("The card did not take the clock it was given.");
        }

        public void SetPower(int watts)
        {
            if (PowerNow() == watts) return;
            Need(nvmlDeviceSetPowerManagementLimit(dev, (uint)watts * 1000), "set the power limit");
            if (PowerNow() != watts) throw new StopTune("The card did not take the power limit it was given.");
        }

        public void SetCap(int mhz)
        {
            if (mhz > 0) Need(nvmlDeviceSetGpuLockedClocks(dev, 210, (uint)mhz), "hold the top speed");
            else Need(nvmlDeviceResetGpuLockedClocks(dev), "let go of the top speed");
        }

        public ILoad NewLoad() { return new GpuLoad(); }
    }

    // Heavy math on the card with a known answer. A card that is pushed too far gets it wrong or stops.
    class GpuLoad : ILoad
    {
        [DllImport("OpenCL.dll")] static extern int clGetPlatformIDs(uint n, [Out] IntPtr[] p, out uint count);
        [DllImport("OpenCL.dll")] static extern int clGetPlatformInfo(IntPtr p, uint what, UIntPtr size, byte[] data, out UIntPtr got);
        [DllImport("OpenCL.dll")] static extern int clGetDeviceIDs(IntPtr p, ulong kind, uint n, [Out] IntPtr[] d, out uint count);
        [DllImport("OpenCL.dll")] static extern IntPtr clCreateContext(IntPtr props, uint n, IntPtr[] d, IntPtr call, IntPtr data, out int err);
        [DllImport("OpenCL.dll")] static extern IntPtr clCreateCommandQueue(IntPtr c, IntPtr d, ulong props, out int err);
        [DllImport("OpenCL.dll", CharSet = CharSet.Ansi)] static extern IntPtr clCreateProgramWithSource(IntPtr c, uint n, string[] src, IntPtr len, out int err);
        [DllImport("OpenCL.dll", CharSet = CharSet.Ansi)] static extern int clBuildProgram(IntPtr p, uint n, IntPtr[] d, string opt, IntPtr call, IntPtr data);
        [DllImport("OpenCL.dll", CharSet = CharSet.Ansi)] static extern IntPtr clCreateKernel(IntPtr p, string name, out int err);
        [DllImport("OpenCL.dll")] static extern IntPtr clCreateBuffer(IntPtr c, ulong flags, UIntPtr size, IntPtr host, out int err);
        [DllImport("OpenCL.dll")] static extern int clSetKernelArg(IntPtr k, uint i, UIntPtr size, ref IntPtr v);
        [DllImport("OpenCL.dll")] static extern int clSetKernelArg(IntPtr k, uint i, UIntPtr size, ref uint v);
        [DllImport("OpenCL.dll")] static extern int clEnqueueNDRangeKernel(IntPtr q, IntPtr k, uint dim, IntPtr off, UIntPtr[] global, IntPtr local, uint n, IntPtr wait, IntPtr ev);
        [DllImport("OpenCL.dll")] static extern int clEnqueueReadBuffer(IntPtr q, IntPtr b, uint block, UIntPtr off, UIntPtr size, [Out] uint[] data, uint n, IntPtr wait, IntPtr ev);
        [DllImport("OpenCL.dll")] static extern int clReleaseMemObject(IntPtr o);
        [DllImport("OpenCL.dll")] static extern int clReleaseKernel(IntPtr o);
        [DllImport("OpenCL.dll")] static extern int clReleaseProgram(IntPtr o);
        [DllImport("OpenCL.dll")] static extern int clReleaseCommandQueue(IntPtr o);
        [DllImport("OpenCL.dll")] static extern int clReleaseContext(IntPtr o);

        const int Items = 1 << 20, Few = 1 << 17;
        const string Source = @"
__kernel void work(__global uint* o, uint n)
{
    uint id = (uint)get_global_id(0);
    float4 a = (float4)(id * 1e-6f + 0.1f, id * 2e-6f + 0.2f, id * 3e-6f + 0.3f, id * 4e-6f + 0.4f);
    float4 b = a.wzyx + 0.5f;
    uint4 h = (uint4)(id, id + 7u, id * 3u, id ^ 0x9E3779B9u);
    for (uint i = 0; i < n; i++)
    {
        a = mad(a, (float4)(0.731f), b * 0.217f);
        b = mad(b, (float4)(0.683f), a * 0.291f + 0.013f);
        h = h * 1664525u + 1013904223u;
        h ^= h >> 13;
        a += convert_float4(h & 255u) * 1e-5f;
    }
    uint4 x = as_uint4(a) ^ as_uint4(b) ^ h;
    o[id] = x.x ^ x.y ^ x.z ^ x.w;
}";

        IntPtr context, queue, program, kernel, buffer;
        uint loops = 400;
        uint[] answer;
        readonly uint[] got = new uint[Items];

        static void Need(int code, string what) { if (code != 0) throw new LoadDied(what + " (" + code + ")"); }

        public GpuLoad()
        {
            try { Open(); }
            catch (DllNotFoundException) { throw new StopTune("The test could not start. The NVIDIA driver is missing a part (OpenCL)."); }
            catch { Dispose(); throw; }
        }

        void Open()
        {
            uint n;
            int e;
            IntPtr[] ps = new IntPtr[16], ds = new IntPtr[1];
            Need(clGetPlatformIDs(16, ps, out n), "find the card");
            IntPtr dev = IntPtr.Zero;
            for (int i = 0; i < Math.Min(n, 16u) && dev == IntPtr.Zero; i++)
            {
                byte[] name = new byte[256];
                UIntPtr len;
                uint c;
                if (clGetPlatformInfo(ps[i], 0x0902, (UIntPtr)256, name, out len) != 0 || Encoding.ASCII.GetString(name).IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (clGetDeviceIDs(ps[i], 4, 1, ds, out c) == 0 && c > 0) dev = ds[0];
            }
            if (dev == IntPtr.Zero) throw new StopTune("The test could not find your NVIDIA card.");
            context = clCreateContext(IntPtr.Zero, 1, ds, IntPtr.Zero, IntPtr.Zero, out e);
            Need(e, "open the card");
            queue = clCreateCommandQueue(context, dev, 0, out e);
            Need(e, "open the queue");
            program = clCreateProgramWithSource(context, 1, new[] { Source }, IntPtr.Zero, out e);
            Need(e, "load the test");
            Need(clBuildProgram(program, 1, ds, "", IntPtr.Zero, IntPtr.Zero), "build the test");
            kernel = clCreateKernel(program, "work", out e);
            Need(e, "open the test");
            buffer = clCreateBuffer(context, 1, (UIntPtr)(Items * 4), IntPtr.Zero, out e);
            Need(e, "get memory");
            Need(clSetKernelArg(kernel, 0, (UIntPtr)IntPtr.Size, ref buffer), "set the test");
        }

        double Go(int items)
        {
            Stopwatch w = Stopwatch.StartNew();
            Need(clSetKernelArg(kernel, 1, (UIntPtr)4, ref loops), "set the test");
            Need(clEnqueueNDRangeKernel(queue, kernel, 1, IntPtr.Zero, new[] { (UIntPtr)items }, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero), "start the test");
            Need(clEnqueueReadBuffer(queue, buffer, 1, UIntPtr.Zero, (UIntPtr)(items * 4), got, 0, IntPtr.Zero, IntPtr.Zero), "read the answer");
            return w.Elapsed.TotalSeconds;
        }

        public void Learn()
        {
            for (int i = 0; i < 6; i++) Go(Items);
            // About 25 ms a round, so the screen stays smooth.
            for (int i = 0; i < 4; i++) loops = (uint)Math.Max(200, Math.Min(60000, loops * Math.Max(0.25, Math.Min(4, 0.025 / Go(Items)))));
            Go(Items);
            uint[] first = (uint[])got.Clone();
            for (int i = 0; i < 8; i++)
            {
                Go(Items);
                if (!Same(first, Items)) throw new StopTune("Your card made a mistake before anything was changed. Do not overclock it. Check its heat and its driver first.");
            }
            answer = first;
        }

        bool Same(uint[] a, int n) { for (int i = 0; i < n; i++) if (a[i] != got[i]) return false; return true; }

        public bool Round(bool light, out double work, out double seconds)
        {
            int n = light ? Few : Items;
            seconds = Go(n);
            work = (double)n * loops;
            if (light) Thread.Sleep(20); // lets the card jump to its highest speed, which heavy work never does
            return Same(answer, n);
        }

        public void Dispose()
        {
            if (buffer != IntPtr.Zero) clReleaseMemObject(buffer);
            if (kernel != IntPtr.Zero) clReleaseKernel(kernel);
            if (program != IntPtr.Zero) clReleaseProgram(program);
            if (queue != IntPtr.Zero) clReleaseCommandQueue(queue);
            if (context != IntPtr.Zero) clReleaseContext(context);
            buffer = kernel = program = queue = context = IntPtr.Zero;
        }
    }

    // ---------- the tuner ----------

    class Probe
    {
        public bool Ok, Hot;
        public string Why = "";
        public int Temp, Clock;
        public double Rate;
    }

    class Tuner
    {
        public static double Pace = 1; // tests make this tiny
        const int Step = 15, Back = 30;

        readonly ICard card;
        readonly Action<string> say;
        readonly CancellationToken stop;
        readonly Func<bool> game;
        TuneState S { get { return TuneState.Current; } }

        public Tuner(ICard card, Action<string> say, CancellationToken stop, Func<bool> game)
        {
            this.card = card;
            this.say = say;
            this.stop = stop;
            this.game = game;
        }

        public static bool IsOn(ICard c)
        {
            TuneState s = TuneState.Current;
            return s.On && c.Why == null && c.CoreNow() == s.OnCore && c.PowerNow() == s.OnPower;
        }

        // Says which other overclock is on the card, or null when it is at stock or ours.
        public static string Foreign(ICard c)
        {
            if (IsOn(c)) return null;
            int core = c.CoreNow(), power = c.PowerNow();
            int? curve = c.Curve();
            if (curve == null) return "KTuning could not check for another overclock on this driver, so it will not add its own.";
            int add = core != 0 ? core : curve.Value;
            if (add == 0 && power == c.PowerStock) return null;
            List<string> l = new List<string>();
            if (add != 0) l.Add((add > 0 ? "+" : "") + add + " MHz");
            if (power != c.PowerStock) l.Add("power limit " + power + " watts (normal is " + c.PowerStock + ")");
            return "Another app already changed this card: " + string.Join(", ", l) + ".";
        }

        void Ready(bool changing)
        {
            if (card.Why != null) throw new StopTune(card.Why);
            if (game()) throw new StopTune("A game is open. Close it first.");
            CardNow n = card.Read();
            if (n.Use > 30) throw new StopTune("Something is using your graphics card right now (" + n.Use + "%). Close videos, OBS and games first.");
            if (n.Temp > 70) throw new StopTune("The card is already at " + n.Temp + "\u00B0C. Let it cool down first.");
            if (!changing) return;
            if (S.On) ToStock();
            string other = Foreign(card);
            if (other != null) throw new StopTune(other.StartsWith("Another") ? other + " Put that back to normal first. KTuning never stacks on another overclock." : other);
        }

        // Takes off only what KTuning set.
        public void ToStock()
        {
            List<string> bad = new List<string>();
            foreach (Action a in new Action[] { delegate { card.SetCore(0); }, delegate { card.SetPower(card.PowerStock); }, delegate { card.SetCap(0); } })
                try { a(); } catch (StopTune e) { bad.Add(e.Message); }
            S.On = false;
            TuneState.Save();
            if (bad.Count > 0) { Log.Write("KTuning could not go to stock: " + string.Join(" ", bad)); throw new StopTune("The card did not go back to normal. Restart the PC. A restart always clears it. " + bad[0]); }
            Log.Write("KTuning: card back to stock");
        }

        // The app or the PC stopped in the middle of a test. That speed is never tried again.
        public static string Recover(ICard c)
        {
            TuneState s = TuneState.Current;
            string r = null;
            if (s.CpuTrying)
            {
                s.CpuTrying = false;
                s.CpuFailed = s.CpuSet;
                TuneState.Save();
                r = "The PC stopped during the last processor test, so that setting counts as failed.";
            }
            if (s.Trying > 0)
            {
                s.CrashedAt = s.CrashedAt == 0 ? s.Trying : Math.Min(s.CrashedAt, s.Trying);
                int core = s.Trying, power = s.TryPower;
                s.Trying = 0;
                s.Saved = false;
                TuneState.Save();
                Log.Write("KTuning: the last test never finished, at +" + core);
                // Still on the card when only the app stopped and not the PC.
                if (c.Why == null && c.CoreNow() == core)
                {
                    c.SetCore(0);
                    if (c.PowerNow() == power) c.SetPower(c.PowerStock);
                    c.SetCap(0);
                }
                r = "The last test stopped in the middle at +" + core + " MHz. The card is back to normal, and KTuning will stay well under that from now on.";
            }
            return r;
        }

        void Wait(double seconds) { if (stop.WaitHandle.WaitOne((int)(seconds * 1000 * Pace))) stop.ThrowIfCancellationRequested(); }

        Probe Hold(ILoad load, double seconds, string words)
        {
            Probe p = new Probe();
            Stopwatch w = Stopwatch.StartNew();
            double next = 0, work = 0, time = 0;
            long clocks = 0;
            int reads = 0;
            for (int n = 0; n < 12 || w.Elapsed.TotalSeconds < seconds * Pace; n++)
            {
                stop.ThrowIfCancellationRequested();
                // Mostly heavy work, with short light parts where the card runs at its very highest speed.
                bool light = Pace < 0.5 ? n % 4 == 3 : w.Elapsed.TotalSeconds % 5 > 3.5;
                double a, b;
                try { if (!load.Round(light, out a, out b)) { p.Why = "The card got an answer wrong."; return p; } }
                catch (LoadDied e) { p.Why = "The driver stopped the test: " + e.Message + "."; return p; }
                if (!light) { work += a; time += b; }
                if (w.Elapsed.TotalSeconds < next) continue;
                next = w.Elapsed.TotalSeconds + 0.5 * Pace;
                CardNow r = card.Read();
                p.Temp = Math.Max(p.Temp, r.Temp);
                if (!light) { clocks += r.Clock; reads++; }
                say(words + "   " + r.Clock + " MHz   " + r.Temp + "\u00B0C   " + r.Watts + " watts");
                if (r.Temp >= card.HotLimit) { p.Hot = true; p.Why = "It got to " + r.Temp + "\u00B0C."; return p; }
                if (game()) throw new StopTune("A game opened, so the test stopped.");
            }
            p.Ok = true;
            p.Rate = time > 0 ? work / time : 0;
            p.Clock = reads > 0 ? (int)(clocks / reads) : 0;
            return p;
        }

        void Mark(int core, int power) { S.Trying = core; S.TryPower = power; TuneState.Save(); }

        static bool DriverErrors(DateTime since) { return Pace >= 0.5 && Events.Any("nvlddmkm", since); }

        // The whole job: measure, climb, back off, prove it. Leaves the card tuned, or exactly as it was.
        public string Auto(string mode)
        {
            say("Reading your card...");
            Ready(true);
            bool keep = false;
            ILoad load = null;
            DateTime began = DateTime.Now;
            try
            {
                load = card.NewLoad();
                load.Learn();
                Probe stock = Hold(load, 25, "Normal speed");
                if (stock.Hot) throw new StopTune("Your card gets to " + stock.Temp + "\u00B0C at its normal speed. Clean the dust and check the fans first. Overclocking would make it worse.");
                if (!stock.Ok) throw new StopTune("Your card failed at its normal speed. Do not overclock it. " + stock.Why);

                int power = mode == "R" ? card.PowerMax : card.PowerStock;
                int most = card.CoreMax;
                if (S.CrashedAt > 0) most = Math.Min(most, S.CrashedAt - 45);
                card.SetPower(power);
                int good = 0;
                string ended = "It passed every step we allow.";
                for (int c = Step; c <= most; c += Step)
                {
                    Mark(c, power);
                    card.SetCore(c);
                    Probe p = Hold(load, 12, "Trying +" + c + " MHz");
                    if (!p.Ok) { ended = "It stopped at +" + c + " MHz. " + p.Why; break; }
                    good = c;
                }
                Log.Write("KTuning " + mode + ": climbed to +" + good + ". " + ended);

                int pick = Math.Max(0, good - Back);
                Probe end = null;
                while (pick >= Step)
                {
                    // Start clean, because a failed step can leave the driver in a bad way.
                    card.SetCore(0);
                    Mark(0, 0);
                    load.Dispose();
                    Wait(3);
                    load = card.NewLoad();
                    load.Learn();
                    began = DateTime.Now; // a driver error from the climb must not fail this test
                    int cap = mode == "CIVIC" ? stock.Clock / 15 * 15 : 0;
                    Mark(pick, power);
                    card.SetCore(pick);
                    if (cap > 0) card.SetCap(cap);
                    end = Hold(load, 180, "Long test at +" + pick + " MHz");
                    if (end.Ok && !DriverErrors(began.AddSeconds(5)))
                    {
                        Mark(0, 0);
                        S.Card = card.Name;
                        S.Driver = card.Driver;
                        S.Mode = mode;
                        S.When = DateTime.Now.ToString("g");
                        S.Core = S.OnCore = pick;
                        S.Power = S.OnPower = power;
                        S.Cap = S.OnCap = cap;
                        S.Gain = stock.Rate > 0 ? (end.Rate / stock.Rate - 1) * 100 : 0;
                        S.Saved = S.On = true;
                        S.Untested = false;
                        TuneState.Save();
                        keep = true;
                        Log.Write("KTuning " + mode + ": kept +" + pick + " MHz, " + power + " watts, cap " + cap + ", " + stock.Temp + " to " + end.Temp + " C, " + S.Gain.ToString("0.0") + "%");
                        return "+" + pick + " MHz, tested for 3 minutes.\n\nHeat: " + stock.Temp + "\u00B0C before, " + end.Temp + "\u00B0C now.\nSpeed in our test: " + (S.Gain >= 0 ? "+" : "") + S.Gain.ToString("0.0") + "%.\n\n" + ended + " Then we backed off to be safe.\n\nIf a game ever crashes, press BACK TO STOCK. A restart also clears it.";
                    }
                    if (end.Hot && power > card.PowerStock) { power = card.PowerStock; card.SetPower(power); }
                    else pick -= Back;
                    began = DateTime.Now;
                }
                return null; // no safe room on this card
            }
            catch (LoadDied e) { throw new StopTune("The test stopped working: " + e.Message + ". The card is back to normal."); }
            finally
            {
                if (load != null) load.Dispose();
                if (!keep) ToStock();
                Mark(0, 0);
            }
        }

        // Puts a saved tune back on after a restart, with a quick check.
        public void TurnOn()
        {
            if (!S.Saved || S.Untested) throw new StopTune("There is no tested tune yet.");
            if (S.Card != card.Name || S.Driver != card.Driver) throw new StopTune("Your card or its driver changed since the test. Run the auto tune again.");
            Ready(true);
            Set(S.Core, S.Power, S.Cap, 20);
        }

        void Set(int core, int power, int cap, double test)
        {
            bool keep = false;
            ILoad load = null;
            try
            {
                if (test > 0) { load = card.NewLoad(); load.Learn(); }
                Mark(core, power);
                card.SetPower(power);
                card.SetCore(core);
                if (cap > 0) card.SetCap(cap);
                if (test > 0)
                {
                    Probe p = Hold(load, test, "Testing +" + core + " MHz");
                    if (!p.Ok) throw new StopTune("It failed the test, so the card is back to normal. " + p.Why);
                }
                S.On = true;
                S.OnCore = core;
                S.OnPower = power;
                S.OnCap = cap;
                keep = true;
            }
            catch (LoadDied e) { throw new StopTune("The driver stopped the test, so the card is back to normal. " + e.Message); }
            finally
            {
                if (load != null) load.Dispose();
                if (!keep) ToStock();
                Mark(0, 0);
            }
        }

        // Numbers picked by the person. Still held inside the limits, whatever is asked for.
        public void Manual(int core, int power, bool test)
        {
            Ready(true);
            core = Math.Max(0, Math.Min(card.CoreMax, core));
            power = Math.Max(card.PowerMin, Math.Min(card.PowerMax, power));
            Log.Write("KTuning: the user picked +" + core + " MHz and " + power + " watts, " + (test ? "with" : "WITHOUT") + " a test, after the warning");
            Set(core, power, 0, test ? 60 : 0);
            S.Untested = !test;
            S.Mode = "OWN";
            S.Saved = false;
            TuneState.Save();
        }

        // Checks what is on the card now. Changes nothing.
        public string TestNow()
        {
            Ready(false);
            DateTime began = DateTime.Now;
            using (ILoad load = card.NewLoad())
            {
                Probe p;
                try { load.Learn(); p = Hold(load, 60, "Testing what is on the card now"); }
                catch (LoadDied e) { p = new Probe { Why = "The driver stopped the test: " + e.Message + "." }; }
                bool errors = p.Ok && DriverErrors(began);
                Log.Write("KTuning test of the card as it is: " + (p.Ok && !errors ? "passed" : "failed. " + p.Why) + " " + p.Clock + " MHz " + p.Temp + " C");
                if (p.Ok && !errors) return "PASSED for 1 minute.\n\nHottest: " + p.Temp + "\u00B0C. Speed: about " + p.Clock + " MHz.\n\nA short test cannot promise it never crashes in a game.";
                return "FAILED.\n\n" + (errors ? "Windows logged a graphics driver error during the test." : p.Why) + "\n\nTurn the overclock down, or put it back to normal.";
            }
        }
    }

    static class Events
    {
        // Only counts problems logged since the test began.
        public static bool Any(string provider, DateTime since)
        {
            string q = "*[System[Provider[@Name='" + provider + "'] and (Level=1 or Level=2 or Level=3) and TimeCreated[@SystemTime>='" + since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + "']]]";
            try { using (EventLogReader r = new EventLogReader(new EventLogQuery("System", PathType.LogName, q))) using (EventRecord e = r.ReadEvent()) return e != null; }
            catch (EventLogException x) { Log.Write("Could not read the Windows log: " + x.Message); return false; }
        }
    }

    // ---------- the processor ----------

    class CpuSpecs
    {
        public string Name = "Processor", Socket = "", Board = "", Maker = "";
        public int Cores = 1, Threads = Environment.ProcessorCount;
        public bool Laptop;
        // Ryzen on AM5 is the only kind we give numbers for. Anything else gets the test and no advice.
        public bool Curve { get { return !Laptop && Socket == "AM5" && Name.IndexOf("Ryzen", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public bool Msi { get { return Maker.IndexOf("Micro-Star", StringComparison.OrdinalIgnoreCase) >= 0; } }

        static CpuSpecs one;
        public static CpuSpecs Read()
        {
            if (one != null) return one;
            CpuSpecs c = new CpuSpecs();
            foreach (ManagementObject o in Ask("SELECT Name,SocketDesignation,NumberOfCores FROM Win32_Processor"))
            {
                c.Name = System.Text.RegularExpressions.Regex.Replace((o["Name"] ?? "").ToString(), @"\s+\d+-Core Processor|\s{2,}", " ").Trim();
                c.Socket = (o["SocketDesignation"] ?? "").ToString().Trim().ToUpperInvariant();
                c.Cores = Convert.ToInt32(o["NumberOfCores"]);
            }
            foreach (ManagementObject o in Ask("SELECT Manufacturer,Product FROM Win32_BaseBoard")) { c.Maker = (o["Manufacturer"] ?? "").ToString(); c.Board = (o["Product"] ?? "").ToString(); }
            foreach (ManagementObject o in Ask("SELECT PCSystemType FROM Win32_ComputerSystem")) c.Laptop = Convert.ToInt32(o["PCSystemType"]) == 2;
            return one = c;
        }

        static List<ManagementObject> Ask(string q) { using (ManagementObjectSearcher s = new ManagementObjectSearcher(q)) return s.Get().Cast<ManagementObject>().ToList(); }
    }

    static class CpuTest
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll", SetLastError = true)] static extern UIntPtr SetThreadAffinityMask(IntPtr t, UIntPtr mask);

        public static readonly int[] Steps = { 0, 10, 15, 20 };
        public static int Break; // tests set this to make one answer wrong

        // The same math every time, so every core has to get the same answer.
        static ulong Chunk(double[] a, ulong[] h)
        {
            for (int i = 0; i < a.Length; i++) { a[i] = i * 0.001 + 1; h[i] = (ulong)i * 0x9E3779B97F4A7C15UL; }
            for (int k = 0; k < 60; k++)
                for (int i = 1; i < a.Length; i++)
                {
                    a[i] = Math.Sqrt(a[i] * 1.0001 + a[i - 1] * 0.37) + a[i] / (a[i - 1] + 1.5);
                    h[i] = (h[i] ^ (h[i - 1] >> 7)) * 6364136223846793005UL + 1442695040888963407UL;
                }
            ulong r = 0;
            for (int i = 0; i < a.Length; i++) r = r * 31 + ((ulong)BitConverter.DoubleToInt64Bits(a[i]) ^ h[i]);
            return r;
        }

        // Returns null when it passed. One core at a time first, because that is where a voltage that is too low shows up.
        public static string Run(CpuSpecs c, Action<string> say, CancellationToken stop, Func<bool> game)
        {
            if (game()) throw new StopTune("A game is open. Close it first.");
            DateTime began = DateTime.Now;
            ulong right = Chunk(new double[4096], new ulong[4096]);
            int threads = Math.Min(Environment.ProcessorCount, 64), jump = threads >= c.Cores * 2 ? 2 : 1;
            for (int i = 0; i < threads; i += jump)
            {
                say("Testing core " + (i / jump + 1) + " of " + threads / jump + "...");
                if (!Load(new[] { i }, 20, right, stop, game)) return "Core " + (i / jump + 1) + " got an answer wrong.";
            }
            say("Testing every core at once, 1 minute...");
            if (!Load(Enumerable.Range(0, threads).ToArray(), 60, right, stop, game)) return "It got an answer wrong with every core busy.";
            if (Tuner.Pace >= 0.5 && Events.Any("Microsoft-Windows-WHEA-Logger", began)) return "Windows logged a hardware error during the test.";
            return null;
        }

        static bool Load(int[] cores, double seconds, ulong right, CancellationToken stop, Func<bool> game)
        {
            int bad = 0, end = 0;
            Thread[] all = cores.Select(core => new Thread(delegate()
            {
                Thread.BeginThreadAffinity();
                SetThreadAffinityMask(GetCurrentThread(), (UIntPtr)(1UL << core));
                double[] a = new double[4096];
                ulong[] h = new ulong[4096];
                do { if (Chunk(a, h) != right || Break == core + 1) { Interlocked.Increment(ref bad); break; } }
                while (Volatile.Read(ref end) == 0 && Volatile.Read(ref bad) == 0);
                Thread.EndThreadAffinity();
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }).ToArray();
            foreach (Thread t in all) t.Start();
            bool opened = false;
            Stopwatch w = Stopwatch.StartNew();
            while (w.Elapsed.TotalSeconds < seconds * Tuner.Pace && Volatile.Read(ref bad) == 0 && !stop.WaitHandle.WaitOne(Tuner.Pace < 0.5 ? 5 : 500) && !(opened = game())) { }
            Volatile.Write(ref end, 1);
            foreach (Thread t in all) t.Join();
            stop.ThrowIfCancellationRequested();
            if (opened) throw new StopTune("A game opened, so the test stopped.");
            return bad == 0;
        }

        // Runs the test for the number the person set in the BIOS, and remembers how it went.
        public static string Judge(CpuSpecs c, Action<string> say, CancellationToken stop, Func<bool> game)
        {
            TuneState s = TuneState.Current;
            string bad = null;
            s.CpuTrying = true;
            TuneState.Save();
            try { bad = Run(c, say, stop, game); }
            finally { s.CpuTrying = false; TuneState.Save(); }
            if (bad == null) { s.CpuPassed = Math.Max(s.CpuPassed, s.CpuSet); if (s.CpuFailed == s.CpuSet) s.CpuFailed = -1; }
            else { s.CpuFailed = s.CpuFailed < 0 ? s.CpuSet : Math.Min(s.CpuFailed, s.CpuSet); if (s.CpuPassed >= s.CpuSet) s.CpuPassed = Steps.LastOrDefault(x => x < s.CpuSet); }
            TuneState.Save();
            Log.Write("KTuning processor test at -" + s.CpuSet + ": " + (bad ?? "passed"));
            return bad;
        }

        // The next number to try, or -1 when this is the one to stay on.
        public static int Next(TuneState s)
        {
            if (s.CpuPassed < 0 || s.CpuFailed == 0) return -1;
            int n = Steps.FirstOrDefault(x => x > s.CpuPassed);
            return n == 0 || (s.CpuFailed > 0 && n >= s.CpuFailed) ? -1 : n;
        }
    }
}
