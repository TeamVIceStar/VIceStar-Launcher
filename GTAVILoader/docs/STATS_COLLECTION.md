# Stats Collection — How ALFRED Gathers Every Window Title Metric
# Source: victory/crates/victory-gpu/src/host/caption.rs
# This documents every stat, the Windows API behind it, the struct it lives in,
# and the exact function name so you can wire it out of the title bar into anything.

---

## Where the Code Lives

    victory/crates/victory-gpu/src/host/caption.rs   (70 KB -- the whole stats engine)
    victory/crates/victory-gpu/src/host.rs            (references caption:: module)
    victory/crates/victory-gpu/src/watch/ahead.rs     (frame timing lookahead)

The window title is assembled by:
    caption::text(name, kind, &figures, &sample)

Which produces the full string. After our rebrand this becomes:
    rage_gpu::host::caption::text(...)

---

## The Two Core Structs

### Figures  (per-frame counters, updated every frame)
Comes from the frame submission path, not polled from OS.

    pub struct Figures {
        pub fps:        f64,   // frames per second
        pub ms:         f64,   // frame time in milliseconds
        pub preparing:  f64,   // CPU host-prepare time ms/frame
        pub waits:      f64,   // host wait time ms/frame
        pub draws:      f64,   // draw calls this frame
    }

fps and ms are calculated from a Meter::frame() window reset each read.
draws is incremented per draw call in the submission path.
preparing and waits come from frame-line's own timing.

### Sample  (OS-polled stats, updated on a slower interval)
Polled from Windows APIs, not every frame.

    pub struct Sample {
        gpu:  Option<f64>,           // GPU 3D engine % (0.0 - 100.0)
        cpu:  Option<f64>,           // CPU % of all cores combined
        ram:  Option<u64>,           // private RAM bytes
        vram: Option<(u64, u64)>,    // (current usage bytes, budget bytes)
        up:   Option<Duration>,      // process uptime
        card: Option<&'static str>,  // GPU card name string (static, set once)
    }

---

## Every Stat, Its Windows API, and Its Function

---

### FPS + MS/FRAME
Source: Figures struct, updated from frame timing in the submission path.
No OS API -- measured internally by counting frames over a time window.

    fps = frames_counted / elapsed_seconds
    ms  = elapsed_ms / frames_counted

Relevant function in the frame loop:
    Meter::frame() -- resets the window and returns fps + ms together

---

### DRAWS/FRAME
Source: Figures.draws
Incremented in the GPU command list submission path each time a draw call is recorded.
No OS API -- purely internal counter reset each frame.

---

### GPU 3D PERCENT
Windows API: D3DKMTQueryStatistics (kernel-mode graphics subsystem query)
Struct returned: D3DKMT_QUERYSTATISTICS_PROCESS_NODE

Function:
    fn running_times(luid: LUID, nodes: &[u32]) -> Option<Vec<i64>>

Flow:
    1. Open adapter with D3DKMTOpenAdapterFromLuid(luid)
    2. Query D3DKMTQueryAdapterInfo to enumerate engine nodes
    3. Filter nodes where engine_type == DXGK_ENGINE_TYPE_3D
    4. For each 3D node, call D3DKMTQueryStatistics with
       D3DKMT_QUERYSTATISTICS_PROCESS_NODE to get RunningTime in 100ns units
    5. Sample twice (before + after a wall-clock interval)
    6. gpu_pct = (running_time_now - running_time_before) * 100.0
                 / wall_elapsed_100ns
    7. Take the busiest 3D node if there are multiple

Result: "this process's share of the busiest 3D engine over the last sample interval"
Stored in Sample.gpu as Option<f64>

---

### CPU PERCENT (all cores)
Windows API: GetProcessTimes

Function:
    fn process_times() -> Option<(u64, u64)>
        -- returns (creation_time_100ns, total_cpu_time_100ns)
        -- total_cpu_time = kernel_time + user_time

    fn cpu_share(before: u64, now: u64, wall: Duration, processors: u32) -> Option<f64>

Flow:
    1. Call GetProcessTimes twice (before + after interval)
    2. cpu_delta = (now_cpu - before_cpu) in 100ns units
    3. wall_100ns = wall.as_nanos() / 100
    4. cpu_pct = cpu_delta * 100.0 / wall_100ns / processor_count
    5. Clamp to 100.0 max

processor_count comes from GetSystemInfo().dwNumberOfProcessors
Stored in Sample.cpu as Option<f64>

---

### RAM PRIVATE BYTES
Windows API: K32GetProcessMemoryInfo

Function:
    fn memory_counters() -> Option<PROCESS_MEMORY_COUNTERS_EX>

Flow:
    1. Call K32GetProcessMemoryInfo(process_handle, &mut pmc, size_of::<PROCESS_MEMORY_COUNTERS_EX>())
    2. Read pmc.PrivateUsage (NOT WorkingSetSize -- private committed bytes only)
    3. Display as MB: private_bytes / 1_048_576

Stored in Sample.ram as Option<u64> (raw bytes)
Displayed as "{ram} MB private"

---

### VRAM USAGE + BUDGET (card cap)
Windows API: IDXGIAdapter3::QueryVideoMemoryInfo

Function:
    fn video_memory(&mut self) -> Option<DXGI_QUERY_VIDEO_MEMORY_INFO>

Flow:
    1. Hold IDXGIAdapter3 reference (obtained once at startup from EnumAdapterByLuid)
    2. Call adapter.QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &mut info)
    3. Read info.CurrentUsage  (bytes currently used by this process)
    4. Read info.Budget        (bytes DXGI is allowing this process to use)
    5. Display as GB: usage / 1_073_741_824 and budget / 1_073_741_824

Stored in Sample.vram as Option<(u64, u64)>  -- (usage, budget)
Displayed as "VRAM {usage:.1} of {budget:.1} GB"

Note: Budget can be less than the card's physical VRAM if other apps are using it.
      This is why it shows "of your card's reported cap" -- it's DXGI's budget, not raw VRAM.

---

### UPTIME
Windows API: GetProcessTimes (same call as CPU, reuses creation_time)

Function:
    fn uptime(up: Duration) -> String

Flow:
    1. GetProcessTimes returns CreationTime as FILETIME (100ns intervals since 1601-01-01)
    2. Convert to Unix epoch: subtract 116_444_736_000_000_000 (100ns units between epochs)
    3. uptime = Instant::now().elapsed() since first measurement
       OR: SystemTime::now() - creation_time
    4. Format as "up Xh Ym" or "up Xm Ys" depending on duration

Stored in Sample.up as Option<Duration>

---

### HOST PREPARE TIME (preparing ms/frame)
Source: Figures.preparing
Measured internally in the frame submission path.
Time from "start preparing host command list" to "done preparing."
No OS API -- Instant::now() delta inside the submission code.

Displayed as "preparing {prep:.1} ms/frame"

---

### HOST WAITS (waits ms/frame)
Source: Figures.waits
Time the CPU spent waiting on GPU fences during submission.
No OS API -- Instant::now() delta around fence wait calls.

Displayed as "host waits {waits:.1} ms/frame"

---

### GPU CARD NAME
Windows API: IDXGIAdapter3::GetDesc1

Function:
    fn card_name(name: &str) -> String

Flow:
    1. adapter.GetDesc1(&mut desc)
    2. desc.Description is a [u16; 128] WCHAR array
    3. Convert to String via String::from_utf16_lossy()
    4. card_name() trims and cleans the string

Stored as &'static str (set once at startup, never changes)
Displayed as the card name in the title

---

### VRAM CAPACITY (card's GB in title)
Windows API: IDXGIAdapter1::GetDesc1

Flow:
    1. Same GetDesc1 call as card name
    2. desc.DedicatedVideoMemory is usize (bytes of dedicated VRAM)
    3. Display as GB: dedicated_vram / 1_073_741_824

Displayed as "{card}, {vram_gb:.0} GB"

---

### DRIVER VERSION
Windows API: IDXGIDevice interface check via IDXGIAdapter

Function:
    fn driver_version(vendor: u32, raw: Option<i64>) -> Option<String>

Flow:
    1. adapter.CheckInterfaceSupport(&IDXGIDevice::IID) returns i64
    2. The i64 is a LARGE_INTEGER containing a 64-bit version number
    3. Split into four 16-bit parts:
         part0 = (raw >> 48) & 0xFFFF
         part1 = (raw >> 32) & 0xFFFF
         part2 = (raw >> 16) & 0xFFFF
         part3 =  raw        & 0xFFFF
    4. Format differs by vendor (vendor from GetDesc1().VendorId):
         NVIDIA (0x10DE): "{part2}.{part3}" (e.g. "566.14")
         AMD    (0x1002): "{part0}.{part1}.{part2}.{part3}"
         Intel  (0x8086): "{part0}.{part1}.{part2}.{part3}"
         Other:           full four-part

Stored in Sample via card field (card includes driver suffix)
Displayed as "driver {version}"

---

## The Full Title Format String

    " | {name} {kind} | {fps:.0} fps {ms:.1} ms/frame | {gpu}, {cpu}, {ram} |
      {draws:.0} draws/frame{vram} | {up} | preparing {preparing:.1},
      host waits {waits:.1} ms/frame{card}"

Where each segment is:
    {name}          -- game/build name (we set this to "Grand Theft Auto VI")
    {kind}          -- build kind string
    {fps:.0}        -- Figures.fps, no decimal
    {ms:.1}         -- Figures.ms, one decimal
    {gpu}           -- "gpu 3D X%" or "-" if unavailable
    {cpu}           -- "cpu X% of all cores" or "-"
    {ram}           -- "ram X MB private" or "-"
    {draws:.0}      -- Figures.draws, no decimal
    {vram}          -- " | VRAM X.X of Y.Y GB" or "" if unavailable
    {up}            -- "up Xh Ym" etc or "" if unavailable
    {preparing:.1}  -- Figures.preparing
    {waits:.1}      -- Figures.waits
    {card}          -- " | {card_name}, {vram_gb} GB, driver {ver}" or ""

Dashes replace metrics that failed to query.
Narrow windows drop the card segment first (longest, least critical).

---

## How to Wire This Out of the Title Bar

The stats engine is self-contained in caption.rs. To use the data elsewhere
(overlay panel, internal console, log file, C# UI via IPC) you have two options:

### Option A -- Read from Figures + Sample directly (in Rust)
Both structs are plain Copy types. Pass them to whatever render path you add.
The caption::text() function is just a format!() call on them.
You can call the same underlying functions and format however you like.

### Option B -- Expose via shared memory or named pipe (cross-process to C# loader)
Add a small shared memory block that GrandTheftAutoVI.exe writes each frame:

    // In Rust -- write stats to named shared memory
    // "Global\ViceStarStats" -- readable by GrandTheftAutoVI_Loader.exe

    #[repr(C)]
    struct SharedStats {
        fps:        f64,
        ms:         f64,
        draws:      f64,
        gpu_pct:    f64,
        cpu_pct:    f64,
        ram_mb:     u64,
        vram_used:  f64,  // GB
        vram_budget: f64, // GB
        uptime_secs: u64,
        preparing:  f64,
        waits:      f64,
    }

    // In C# loader -- read from shared memory and display in overlay/console
    using System.IO.MemoryMappedFiles;
    var mmf  = MemoryMappedFile.OpenExisting("Global\\ViceStarStats");
    var view = mmf.CreateViewAccessor();
    double fps = view.ReadDouble(0);
    // etc.

This lets the loader show a live stats panel without needing to be in-process.

### Option C -- Named pipe (simpler than shared memory)
GrandTheftAutoVI.exe writes a JSON line each second to a named pipe.
The loader reads it and updates its UI. Easier to parse in C#, slightly more latency.

---

## Import Map (after our rebrand)

If merging into our codebase, the ALFRED names map to:

    victory-gpu     --> rage-gpu
    caption::text() --> rage_gpu::host::caption::text()
    Figures         --> same name, same fields
    Sample          --> same name, same fields
    running_times() --> same logic, lives in rage_gpu::host::caption
    memory_counters() --> same
    video_memory()  --> same

The Windows API calls themselves (D3DKMTQueryStatistics, GetProcessTimes,
K32GetProcessMemoryInfo, QueryVideoMemoryInfo, IDXGIAdapter3::GetDesc1)
are unchanged -- they are OS APIs, not Victory-specific.
