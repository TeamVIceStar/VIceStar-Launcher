# ViceStarTeam SysMon — Universal Process Monitor
# Works on ANY game: GTA VI, RDR2, GTA V, or anything else running on Windows.
# Source: monitor/sysmon.rs

---

## Can These Stats Be Read for Any Game?

Yes. Every API used is game-agnostic.
The only thing ALFRED does that makes it "ALFRED only" is call GetCurrentProcess()
to monitor itself. Replace that with OpenProcess(pid) and you monitor anything.

API breakdown:

    Stat                 API                              Needs injecting?
    -----------------------------------------------------------------------
    GPU 3D %             D3DKMTQueryStatistics            NO  (kernel query)
    CPU % all cores      GetProcessTimes                  NO  (any handle)
    RAM private bytes    K32GetProcessMemoryInfo          NO  (any handle)
    VRAM used/budget     IDXGIAdapter3::QueryVideoMemInfo NO  (adapter-level)
    Uptime               GetProcessTimes creation time    NO  (any handle)
    Card name/VRAM cap   IDXGIAdapter3::GetDesc1          NO  (adapter-level)
    Driver version       IDXGIAdapter::CheckInterface     NO  (adapter-level)
    FPS / ms/frame       Your own frame loop hook         Depends on approach
    Draws/frame          D3D12 command list wrap needed   Only if you wrap D3D

No DLL injection required for any stat except FPS/draws (which require hooking
the game's render loop or D3D12 present call if you want those externally).
Everything else is pure Windows kernel/DXGI API — readable from any process.

---

## How to Get the PID of a Running Game

    // PowerShell
    Get-Process "RDR2" | Select-Object Id
    Get-Process "GTA5" | Select-Object Id

    // C# in the launcher (by exe name)
    var proc = Process.GetProcessesByName("RDR2").FirstOrDefault();
    var pid  = proc?.Id;

    // Rust
    // Use sysinfo crate or enumerate via CreateToolhelp32Snapshot

Pass that PID to Monitor::new(pid).

---

## Integrating sysmon.rs into a Rust Project

Drop sysmon.rs into any Rust crate and add the windows dependency:

    [dependencies]
    windows = { version = "0.58", features = [
        "Win32_Foundation",
        "Win32_Graphics_Dxgi",
        "Win32_Graphics_Dxgi_Common",
        "Win32_System_Threading",
        "Win32_System_ProcessStatus",
        "Win32_System_SystemInformation",
        "Wdk_Graphics_Direct3D",
    ]}

Then use it:

    mod sysmon;
    use sysmon::Monitor;

    // Monitor RDR2 at PID 5678
    let mut mon = Monitor::new(5678);

    loop {
        let stats = mon.sample(None, None);
        println!("{}", stats.title_line());
        std::thread::sleep(std::time::Duration::from_secs(1));
    }

For self-monitoring (like ALFRED does for GTA VI):

    let mut mon = Monitor::new(0);  // 0 = current process
    // Feed fps/ms from your frame loop
    let stats = mon.sample(Some(fps), Some(ms_per_frame));

---

## Wiring FPS and MS/Frame for External Games

FPS and frame time are NOT available from the OS — the kernel has no concept of
"frames." To get them for an external game you have three options:

### Option 1 — DXGI Present Hook (most accurate)
Hook IDXGISwapChain::Present via vtable patch or MinHook.
Count calls per second = FPS. Time between calls = ms/frame.
Requires a DLL loaded into the target process.
Common approach used by MSI Afterburner, RivaTuner, SpecialK.

### Option 2 — D3DKMT GPU Busy Time (approximation, no injection)
Use the same D3DKMTQueryStatistics data already collected for GPU%.
GPU busy time per second approximates frame rate when GPU is the bottleneck.
Not accurate at low GPU load but good enough for an overlay.

### Option 3 — PresentMon API (Microsoft's official solution, no injection)
Microsoft ships PresentMon as an open API for exactly this purpose.
It hooks ETW (Event Tracing for Windows) events from DXGI Present calls.
Works on any D3D9/D3D11/D3D12/Vulkan game without injection.
GitHub: microsoft/PresentMon
NuGet: not available as a crate but can be P/Invoked from Rust via windows-rs.

For most purposes Option 2 or 3 is fine without needing a DLL.

---

## Wiring Stats into the C# Loader UI

If you want the GTAVILoader (C#) to display live stats for GTA VI or any game,
GrandTheftAutoVI.exe (Rust) can write stats to a named shared memory block
that the loader reads.

### Rust side — write stats each second:

    use windows::Win32::System::Memory::{
        CreateFileMappingA, MapViewOfFile, FILE_MAP_WRITE, PAGE_READWRITE,
    };

    #[repr(C)]
    struct SharedStats {
        fps:        f64,
        ms:         f64,
        gpu_pct:    f64,
        cpu_pct:    f64,
        ram_mb:     u32,
        vram_used_gb:   f32,
        vram_budget_gb: f32,
        uptime_secs:    u64,
    }

    // Create named shared memory "Global\ViceStarStats" (4KB)
    // Write SharedStats into it each second

### C# side — read stats and show in overlay:

    using System.IO.MemoryMappedFiles;
    using System.Runtime.InteropServices;

    var mmf  = MemoryMappedFile.OpenExisting("Global\\ViceStarStats");
    var view = mmf.CreateViewAccessor();

    double fps      = view.ReadDouble(0);   // offset 0
    double ms       = view.ReadDouble(8);   // offset 8
    double gpu      = view.ReadDouble(16);  // offset 16
    double cpu      = view.ReadDouble(24);  // offset 24
    uint   ram      = view.ReadUInt32(32);  // offset 32
    float  vramUsed = view.ReadSingle(36);  // offset 36
    float  vramBgt  = view.ReadSingle(40);  // offset 40
    ulong  uptime   = view.ReadUInt64(44);  // offset 44

    StatsOverlay.Update(fps, ms, gpu, cpu, ram, vramUsed, vramBgt, uptime);

This keeps the loader and game fully decoupled — no injection, no sockets.

---

## Using with RDR2 / GTA V Specifically

RDR2 (RDR2.exe) and GTA V (GTA5.exe) are both D3D11/D3D12 on PC.
The sysmon.rs code works for them out of the box — just pass the PID.

    // Find RDR2 process
    let pid = find_pid_by_name("RDR2.exe")?;
    let mut mon = Monitor::new(pid);
    let stats = mon.sample(None, None);  // fps = None unless you hook Present
    println!("RDR2 GPU: {:.0}%  CPU: {:.0}%  RAM: {} MB",
        stats.gpu_pct.unwrap_or(0.0),
        stats.cpu_pct.unwrap_or(0.0),
        stats.ram_private.unwrap_or(0) / 1_048_576);

One caveat: if the game is running with admin rights and your monitor is not,
OpenProcess will fail. Run your monitor/launcher as administrator too.

---

## File Index

    monitor/sysmon.rs       The full standalone monitoring module
    monitor/Cargo.toml      Dependency manifest to build it as a crate
    docs/SYSMON_USAGE.md    This file

The module is self-contained. It has no dependency on any other ViceStarTeam
or Victory/ALFRED code. Drop sysmon.rs into any project, add the windows crate,
and it works.

---

## Stats Reference

    Stats field         Type            What it means
    -------------------------------------------------------
    fps                 Option<f64>     Frames per second (fed from frame loop)
    ms_per_frame        Option<f64>     Frame time in ms (fed from frame loop)
    gpu_pct             Option<f64>     GPU 3D engine % for target process
    cpu_pct             Option<f64>     CPU % across all logical cores
    ram_private         Option<u64>     Private committed RAM in bytes
    vram_used           Option<u64>     VRAM used by adapter in bytes
    vram_budget         Option<u64>     VRAM budget (card cap) in bytes
    uptime              Option<Duration> Time since process started
    card_name           Option<String>  GPU name e.g. "RTX 4090"
    card_vram           Option<u64>     Dedicated VRAM on card in bytes
    driver              Option<String>  Driver version e.g. "566.14"

Helper methods:
    stats.uptime_str()   "1:23:45" or "23:45"
    stats.vram_str()     "7.2 of 24.0 GB"
    stats.ram_str()      "8192 MB private"
    stats.title_line()   Full ALFRED-style summary string
