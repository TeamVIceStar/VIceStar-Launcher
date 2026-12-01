using System.Runtime.InteropServices;
using System.Text;

namespace SocialClubOverlay;

internal sealed unsafe class MonitorService : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal unsafe struct Snapshot
    {
        public uint Flags;
        private uint padding;
        public double Fps, MsPerFrame, GpuPct, CpuPct;
        public ulong RamPrivate, VramUsed, VramBudget, UptimeSeconds, CardVram;
        public fixed byte CardName[128];
        public fixed byte Driver[64];

        internal bool Has(int bit) => (Flags & (1u << bit)) != 0;
        internal string CardNameText
        {
            get { fixed (byte* p = CardName) return Decode(p, 128); }
        }
        internal string DriverText
        {
            get { fixed (byte* p = Driver) return Decode(p, 64); }
        }
        static string Decode(byte* bytes, int capacity)
        {
            int length = 0;
            while (length < capacity && bytes[length] != 0) length++;
            return Encoding.UTF8.GetString(bytes, length);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr CreateDelegate(uint pid);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SampleDelegate(IntPtr monitor, double fps, double msPerFrame, uint frameValid, out Snapshot snapshot);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void DestroyDelegate(IntPtr monitor);

    readonly IntPtr library;
    readonly IntPtr monitor;
    readonly SampleDelegate? sample;
    readonly DestroyDelegate? destroy;
    readonly object sync = new();

    internal bool Available => library != IntPtr.Zero && monitor != IntPtr.Zero && sample is not null;

    internal MonitorService(int processId)
    {
        try
        {
            string architecture = Environment.Is64BitProcess ? "x64" : "x86";
            string path = Path.Combine(AppContext.BaseDirectory, "Native", architecture, "vicestar_sysmon.dll");
            if (!File.Exists(path)) return;
            library = NativeLibrary.Load(path);
            var create = Marshal.GetDelegateForFunctionPointer<CreateDelegate>(NativeLibrary.GetExport(library, "vicestar_monitor_create"));
            sample = Marshal.GetDelegateForFunctionPointer<SampleDelegate>(NativeLibrary.GetExport(library, "vicestar_monitor_sample"));
            destroy = Marshal.GetDelegateForFunctionPointer<DestroyDelegate>(NativeLibrary.GetExport(library, "vicestar_monitor_destroy"));
            monitor = create(unchecked((uint)Math.Max(0, processId)));
        }
        catch
        {
            if (library != IntPtr.Zero) { NativeLibrary.Free(library); library = IntPtr.Zero; }
            monitor = IntPtr.Zero;
            sample = null;
            destroy = null;
        }
    }

    internal bool TrySample(double fps, bool hasFrameCounter, out Snapshot snapshot)
    {
        snapshot = default;
        lock (sync)
        {
            if (!Available) return false;
            try { return sample!(monitor, fps, fps > 0 ? 1000.0 / fps : 0, hasFrameCounter ? 1u : 0u, out snapshot) != 0; }
            catch { return false; }
        }
    }

    public void Dispose()
    {
        lock (sync)
        {
            try { if (monitor != IntPtr.Zero) destroy?.Invoke(monitor); } catch { }
            try { if (library != IntPtr.Zero) NativeLibrary.Free(library); } catch { }
        }
    }
}
