// sysmon.rs — ViceStarTeam standalone process monitor
// Extracted and generalized from VIctory-ALFRED caption.rs
// Works on ANY Windows process by PID — GTA VI, RDR2, GTA V, whatever.
//
// Original API calls are unchanged. Only GetCurrentProcess() is replaced
// with OpenProcess(pid) so the target is configurable.
//
// Dependencies (Cargo.toml):
//   [dependencies]
//   windows = { version = "0.58", features = [
//       "Win32_Foundation",
//       "Win32_Graphics_Dxgi",
//       "Win32_Graphics_Dxgi_Common",
//       "Win32_System_Threading",
//       "Win32_System_ProcessStatus",
//       "Win32_System_SystemInformation",
//       "Wdk_Graphics_Direct3D",
//   ]}

#![allow(non_snake_case, dead_code)]

use std::time::{Duration, Instant};
use windows::core::Interface;
use windows::Win32::Foundation::{CloseHandle, HANDLE, LUID};
use windows::Win32::Graphics::Dxgi::{
    CreateDXGIFactory2, IDXGIAdapter3, IDXGIDevice, IDXGIFactory4,
    DXGI_ADAPTER_DESC1, DXGI_CREATE_FACTORY_FLAGS,
};
use windows::Win32::System::ProcessStatus::{
    K32GetProcessMemoryInfo, PROCESS_MEMORY_COUNTERS, PROCESS_MEMORY_COUNTERS_EX,
};
use windows::Win32::System::SystemInformation::GetSystemInfo;
use windows::Win32::System::Threading::{
    GetProcessTimes, OpenProcess,
    PROCESS_QUERY_INFORMATION, PROCESS_VM_READ,
};
use windows::Wdk::Graphics::Direct3D::{
    D3DKMTCloseAdapter, D3DKMTOpenAdapterFromLuid, D3DKMTQueryAdapterInfo,
    D3DKMTQueryStatistics, D3DKMTQueryVideoMemoryInfo, D3DKMT_CLOSEADAPTER, D3DKMT_OPENADAPTERFROMLUID,
    D3DKMT_QUERYADAPTERINFO, D3DKMT_QUERYSTATISTICS,
    D3DKMT_QUERYSTATISTICS_0, D3DKMT_QUERYSTATISTICS_ADAPTER,
    D3DKMT_QUERYSTATISTICS_PROCESS_NODE, D3DKMT_QUERYSTATISTICS_QUERY_NODE,
    D3DKMT_QUERYVIDEOMEMORYINFO, D3DKMT_MEMORY_SEGMENT_GROUP_LOCAL,
    D3DKMT_NODEMETADATA,
    KMTQAITYPE_ADAPTERTYPE, KMTQAITYPE_NODEMETADATA,
};

// ---------------------------------------------------------------------------
// Public stats output — everything the monitor can tell you each sample
// ---------------------------------------------------------------------------

#[derive(Debug, Clone, Default)]
pub struct Stats {
    /// Frames per second (must be fed from your frame loop — not OS-queryable)
    pub fps:          Option<f64>,
    /// Frame time in milliseconds
    pub ms_per_frame: Option<f64>,
    /// GPU 3D engine utilisation 0.0–100.0 for the target process
    pub gpu_pct:      Option<f64>,
    /// CPU utilisation 0.0–100.0 across all logical cores for the target process
    pub cpu_pct:      Option<f64>,
    /// Private committed RAM in bytes for the target process
    pub ram_private:  Option<u64>,
    /// Local VRAM currently used by the target process (bytes)
    pub vram_used:    Option<u64>,
    /// Local VRAM budget assigned to the target process (bytes)
    pub vram_budget:  Option<u64>,
    /// Process uptime since it was created
    pub uptime:       Option<Duration>,
    /// GPU adapter description string (e.g. "RTX 4090")
    pub card_name:    Option<String>,
    /// Dedicated VRAM on the card in bytes
    pub card_vram:    Option<u64>,
    /// Driver version string (e.g. "566.14" on NVIDIA)
    pub driver:       Option<String>,
}

impl Stats {
    /// Format uptime as "h:mm:ss" or "m:ss"
    pub fn uptime_str(&self) -> Option<String> {
        let s = self.uptime?.as_secs();
        let (h, m, s) = (s / 3600, s / 60 % 60, s % 60);
        Some(if h == 0 {
            format!("{m}:{s:02}")
        } else {
            format!("{h}:{m:02}:{s:02}")
        })
    }

    /// Format VRAM as "X.X of Y.Y GB"
    pub fn vram_str(&self) -> Option<String> {
        let used   = self.vram_used?   as f64 / 1_073_741_824.0;
        let budget = self.vram_budget? as f64 / 1_073_741_824.0;
        Some(format!("{used:.1} of {budget:.1} GB"))
    }

    /// Format RAM as "X MB private"
    pub fn ram_str(&self) -> Option<String> {
        Some(format!("{} MB private", self.ram_private? / 1_048_576))
    }

    /// Build a window-title-style summary string (same style as ALFRED)
    pub fn title_line(&self) -> String {
        let fps   = self.fps.map_or("-".into(),       |v| format!("{v:.0} fps"));
        let ms    = self.ms_per_frame.map_or("-".into(), |v| format!("{v:.1} ms/frame"));
        let gpu   = self.gpu_pct.map_or("-".into(),   |v| format!("gpu 3D {v:.0}%"));
        let cpu   = self.cpu_pct.map_or("-".into(),   |v| format!("cpu {v:.0}% of all cores"));
        let ram   = self.ram_str().unwrap_or("-".into());
        let vram  = self.vram_str().map_or(String::new(), |v| format!(" | VRAM {v}"));
        let up    = self.uptime_str().map_or(String::new(), |v| format!(" | up {v}"));
        let card  = match (&self.card_name, self.card_vram, &self.driver) {
            (Some(n), Some(v), Some(d)) => format!(" | {n}, {:.0} GB, driver {d}", v as f64 / 1_073_741_824.0),
            _ => String::new(),
        };
        format!("{fps} {ms} | {gpu}, {cpu}, {ram}{vram}{up}{card}")
    }
}

// ---------------------------------------------------------------------------
// Monitor — holds state between samples (GPU delta, CPU delta)
// ---------------------------------------------------------------------------

pub struct Monitor {
    pid:          u32,
    adapter:      Option<AdapterInfo>,
    gpu_last:     Option<(Vec<i64>, Instant)>,
    cpu_last:     Option<(u64, Instant)>,
    proc_created: Option<u64>,   // creation time in 100ns from 1601 epoch
    processors:   u32,
}

struct AdapterInfo {
    adapter3:  IDXGIAdapter3,
    luid:      LUID,
    nodes_3d:  Vec<u32>,
    desc:      DXGI_ADAPTER_DESC1,
    driver_raw: Option<i64>,
}

const UNIX_EPOCH_OFFSET: u64 = 116_444_736_000_000_000;
const NVIDIA_VENDOR:     u32 = 0x10DE;

impl Monitor {
    /// Create a monitor for any process by PID.
    /// Pass pid = 0 to monitor the current process.
    pub fn new(pid: u32) -> Self {
        let processors = unsafe {
            let mut info = std::mem::zeroed();
            GetSystemInfo(&mut info);
            info.dwNumberOfProcessors.max(1)
        };
        let adapter = find_best_adapter();
        Self {
            pid,
            adapter,
            gpu_last: None,
            cpu_last: None,
            proc_created: None,
            processors,
        }
    }

    /// Open a handle to the target process. Returns None if access denied.
    fn open_process(&self) -> Option<OwnedHandle> {
        if self.pid == 0 {
            // current process — use pseudo-handle, no need to close
            return Some(OwnedHandle::pseudo());
        }
        let rights = PROCESS_QUERY_INFORMATION | PROCESS_VM_READ;
        let handle = unsafe { OpenProcess(rights, false, self.pid).ok()? };
        Some(OwnedHandle::real(handle))
    }

    /// Take one stat sample. Call this once per second (or whatever interval you want).
    /// fps and ms_per_frame must come from your own frame loop — the OS cannot supply them.
    pub fn sample(&mut self, fps: Option<f64>, ms_per_frame: Option<f64>) -> Stats {
        let now = Instant::now();
        let proc = self.open_process();

        let (cpu_pct, uptime) = if let Some(ref h) = proc {
            self.sample_times(h.handle(), now)
        } else {
            (None, None)
        };

        let ram_private = proc.as_ref().and_then(|h| sample_ram(h.handle()));

        let adapter = self.adapter.take();
        let gpu_pct = match (adapter.as_ref(), proc.as_ref()) {
            (Some(a), Some(h)) => self.sample_gpu(h.handle(), a, now),
            _ => None,
        };
        self.adapter = adapter;

        // Query the target process handle so the monitor reports the game's
        // local VRAM use/budget instead of the overlay companion's.
        let (vram_used, vram_budget) = match (self.adapter.as_ref(), proc.as_ref()) {
            (Some(adapter), Some(process)) => sample_vram(process.handle(), adapter)
                .map(|(usage, budget)| (Some(usage), Some(budget)))
                .unwrap_or((None, None)),
            _ => (None, None),
        };

        let (card_name, card_vram, driver) = self.adapter.as_ref()
            .map(|a| adapter_strings(a))
            .unwrap_or((None, None, None));

        Stats {
            fps,
            ms_per_frame,
            gpu_pct,
            cpu_pct,
            ram_private,
            vram_used,
            vram_budget,
            uptime,
            card_name,
            card_vram,
            driver,
        }
    }

    // ── CPU % + uptime ────────────────────────────────────────────────────

    fn sample_times(&mut self, handle: HANDLE, now: Instant) -> (Option<f64>, Option<Duration>) {
        let (created, cpu_now) = match process_times(handle) {
            Some(v) => v,
            None    => return (None, None),
        };

        // Uptime — set creation time once, then use elapsed
        if self.proc_created.is_none() {
            self.proc_created = Some(created);
        }
        let up = self.proc_created.map(|c| {
            let created_unix = c.saturating_sub(UNIX_EPOCH_OFFSET);
            let now_unix = std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap_or_default()
                .as_nanos() as u64 / 100;
            Duration::from_nanos(now_unix.saturating_sub(created_unix).saturating_mul(100))
        });

        // CPU % — delta between two samples
        let cpu = match self.cpu_last.take() {
            Some((before, then)) => {
                let wall = now.duration_since(then);
                self.cpu_last = Some((cpu_now, now));
                cpu_share(before, cpu_now, wall, self.processors)
            }
            None => {
                self.cpu_last = Some((cpu_now, now));
                None
            }
        };

        (cpu, up)
    }

    // ── GPU 3D % ──────────────────────────────────────────────────────────

    fn sample_gpu(&mut self, handle: HANDLE, adapter: &AdapterInfo, now: Instant) -> Option<f64> {
        // An empty node list is unsupported telemetry, not a measured 0% load.
        if adapter.nodes_3d.is_empty() {
            self.gpu_last = None;
            return None;
        }
        let times_now = running_times(handle, adapter.luid, &adapter.nodes_3d)?;

        let result = match self.gpu_last.take() {
            Some((before, then)) => {
                let wall = now.duration_since(then);
                self.gpu_last = Some((times_now, now));
                gpu_share(&before, &self.gpu_last.as_ref().unwrap().0, wall)
            }
            None => {
                self.gpu_last = Some((times_now, now));
                None
            }
        };
        result
    }
}

// ---------------------------------------------------------------------------
// Low-level Windows API wrappers
// ---------------------------------------------------------------------------

fn process_times(handle: HANDLE) -> Option<(u64, u64)> {
    use windows::Win32::Foundation::FILETIME;
    let zero = FILETIME { dwLowDateTime: 0, dwHighDateTime: 0 };
    let (mut created, mut exited, mut kernel, mut user) = (zero, zero, zero, zero);
    let ok = unsafe { GetProcessTimes(handle, &mut created, &mut exited, &mut kernel, &mut user) };
    if ok.is_err() { return None; }
    let ticks = |f: FILETIME| (u64::from(f.dwHighDateTime) << 32) | u64::from(f.dwLowDateTime);
    Some((ticks(created), ticks(kernel) + ticks(user)))
}

fn cpu_share(before: u64, now: u64, wall: Duration, processors: u32) -> Option<f64> {
    let wall_100ns = (wall.as_nanos() / 100) as u64;
    if now < before || processors == 0 || wall_100ns == 0 { return None; }
    Some(((now - before) as f64 * 100.0 / wall_100ns as f64 / f64::from(processors)).min(100.0))
}

fn sample_ram(handle: HANDLE) -> Option<u64> {
    let mut c = PROCESS_MEMORY_COUNTERS_EX {
        cb: std::mem::size_of::<PROCESS_MEMORY_COUNTERS_EX>() as u32,
        ..Default::default()
    };
    let ok = unsafe {
        K32GetProcessMemoryInfo(handle, (&raw mut c).cast::<PROCESS_MEMORY_COUNTERS>(), c.cb)
    };
    (ok.as_bool()).then_some(c.PrivateUsage as u64)
}

fn running_times(handle: HANDLE, luid: LUID, nodes: &[u32]) -> Option<Vec<i64>> {
    nodes.iter().map(|&node| {
        let mut q = D3DKMT_QUERYSTATISTICS {
            Type: D3DKMT_QUERYSTATISTICS_PROCESS_NODE,
            AdapterLuid: luid,
            hProcess: handle,
            Anonymous: D3DKMT_QUERYSTATISTICS_0 {
                QueryProcessNode: D3DKMT_QUERYSTATISTICS_QUERY_NODE { NodeId: node },
            },
            ..Default::default()
        };
        if unsafe { D3DKMTQueryStatistics(&raw mut q) }.0 < 0 { return None; }
        let running = unsafe { q.QueryResult.ProcessNodeInformation.RunningTime };
        (running >= 0).then_some(running)
    }).collect()
}

fn gpu_share(before: &[i64], now: &[i64], wall: Duration) -> Option<f64> {
    // D3DKMT_PROCESS_NODE_INFORMATION.RunningTime is reported in microseconds.
    let wall_micros = wall.as_micros() as u64;
    if before.is_empty() || before.len() != now.len() || wall_micros == 0 { return None; }
    let mut busiest: u64 = 0;
    for (&b, &n) in before.iter().zip(now) {
        if b < 0 || n < b { return None; }
        busiest = busiest.max((n - b) as u64);
    }
    Some((busiest as f64 * 100.0 / wall_micros as f64).min(100.0))
}

fn sample_vram(handle: HANDLE, adapter: &AdapterInfo) -> Option<(u64, u64)> {
    let mut open = D3DKMT_OPENADAPTERFROMLUID { AdapterLuid: adapter.luid, hAdapter: 0 };
    if unsafe { D3DKMTOpenAdapterFromLuid(&mut open) }.0 < 0 { return None; }

    let mut info = D3DKMT_QUERYVIDEOMEMORYINFO {
        hProcess: handle,
        hAdapter: open.hAdapter,
        MemorySegmentGroup: D3DKMT_MEMORY_SEGMENT_GROUP_LOCAL,
        ..Default::default()
    };
    let result = unsafe { D3DKMTQueryVideoMemoryInfo(&mut info) };
    unsafe { let _ = D3DKMTCloseAdapter(&D3DKMT_CLOSEADAPTER { hAdapter: open.hAdapter }); }
    (result.0 >= 0).then_some((info.CurrentUsage, info.Budget))
}

fn adapter_strings(a: &AdapterInfo) -> (Option<String>, Option<u64>, Option<String>) {
    let raw_name = String::from_utf16_lossy(
        &a.desc.Description.iter().map(|&c| c as u16).collect::<Vec<_>>()
    );
    let name = raw_name
        .trim_matches(|c: char| c == '\0' || c.is_whitespace())
        .strip_prefix("NVIDIA GeForce ")
        .unwrap_or(raw_name.trim())
        .chars().take(40).collect::<String>()
        .trim_end().to_owned();

    let vram = Some(a.desc.DedicatedVideoMemory as u64);

    let driver = a.driver_raw.map(|raw| {
        let raw = raw as u64;
        let part = |at: u32| (raw >> at) & 0xffff;
        let (_, _, sub, build) = (part(48), part(32), part(16), part(0));
        if a.desc.VendorId == NVIDIA_VENDOR {
            let n = sub % 10 * 10_000 + build % 10_000;
            format!("{:03}.{:02}", n / 100, n % 100)
        } else {
            format!("{}.{}.{}.{}", part(48), part(32), part(16), part(0))
        }
    });

    (Some(name), vram, driver)
}

// ---------------------------------------------------------------------------
// Adapter discovery — find the best discrete GPU via DXGI
// ---------------------------------------------------------------------------

fn find_best_adapter() -> Option<AdapterInfo> {
    unsafe {
        let factory: IDXGIFactory4 = CreateDXGIFactory2(DXGI_CREATE_FACTORY_FLAGS(0)).ok()?;

        // Try high-performance adapter first (discrete GPU over integrated)
        let adapter3: IDXGIAdapter3 = (0u32..)
            .find_map(|i| factory.EnumAdapters1(i).ok()?.cast::<IDXGIAdapter3>().ok())
            ?;

        let desc: DXGI_ADAPTER_DESC1 = adapter3.GetDesc1().ok()?;

        let luid = desc.AdapterLuid;
        let nodes_3d = engines_3d(luid).unwrap_or_default();

        // Driver version via CheckInterfaceSupport
        let driver_raw = adapter3
            .CheckInterfaceSupport(&IDXGIDevice::IID)
            .ok();

        Some(AdapterInfo { adapter3, luid, nodes_3d, desc, driver_raw })
    }
}

fn engines_3d(luid: LUID) -> Option<Vec<u32>> {
    const ENGINE_TYPE_3D: u32 = 1;
    const SOFTWARE_FLAG: u32  = 1 << 2;

    let mut open = D3DKMT_OPENADAPTERFROMLUID { AdapterLuid: luid, hAdapter: 0 };
    if unsafe { D3DKMTOpenAdapterFromLuid(&mut open) }.0 < 0 { return None; }
    let h = open.hAdapter;

    let ask = |kind, buf: &mut [u8]| -> bool {
        let mut info = D3DKMT_QUERYADAPTERINFO {
            hAdapter: h,
            Type: kind,
            pPrivateDriverData: buf.as_mut_ptr().cast(),
            PrivateDriverDataSize: buf.len() as u32,
        };
        unsafe { D3DKMTQueryAdapterInfo(&mut info) }.0 >= 0
    };

    let nodes = (|| {
        // Reject software adapters
        let mut kind = [0u8; 4];
        if !ask(KMTQAITYPE_ADAPTERTYPE, &mut kind) { return None; }
        if u32::from_le_bytes(kind) & SOFTWARE_FLAG != 0 { return None; }

        // Get node count
        let mut qs = D3DKMT_QUERYSTATISTICS {
            Type: D3DKMT_QUERYSTATISTICS_ADAPTER,
            AdapterLuid: luid,
            ..Default::default()
        };
        if unsafe { D3DKMTQueryStatistics(&raw mut qs) }.0 < 0 { return None; }
        let count = unsafe { qs.QueryResult.AdapterInformation.NodeCount };

        // Find 3D engine nodes
        let nodes: Vec<u32> = (0..count).filter(|&node| {
            let mut meta = D3DKMT_NODEMETADATA::default();
            meta.NodeOrdinalAndAdapterIndex = node;
            let mut info = D3DKMT_QUERYADAPTERINFO {
                hAdapter: h,
                Type: KMTQAITYPE_NODEMETADATA,
                pPrivateDriverData: (&mut meta as *mut D3DKMT_NODEMETADATA).cast(),
                PrivateDriverDataSize: std::mem::size_of::<D3DKMT_NODEMETADATA>() as u32,
            };
            if unsafe { D3DKMTQueryAdapterInfo(&mut info) }.0 < 0 { return false; }
            meta.NodeData.EngineType.0 as u32 == ENGINE_TYPE_3D
        }).collect();

        Some(nodes)
    })();

    unsafe { let _ = D3DKMTCloseAdapter(&D3DKMT_CLOSEADAPTER { hAdapter: h }); }
    nodes
}

// ---------------------------------------------------------------------------
// RAII handle wrapper
// ---------------------------------------------------------------------------

struct OwnedHandle(HANDLE, bool); // (handle, should_close)

impl OwnedHandle {
    fn real(h: HANDLE) -> Self { Self(h, true) }
    fn pseudo() -> Self {
        // GetCurrentProcess() returns a pseudo-handle (-1), no CloseHandle needed
        Self(HANDLE(-1isize as *mut _), false)
    }
    fn handle(&self) -> HANDLE { self.0 }
}

impl Drop for OwnedHandle {
    fn drop(&mut self) {
        if self.1 { unsafe { let _ = CloseHandle(self.0); } }
    }
}

// Stable C ABI consumed by the Social Club overlay. Values are marked valid
// independently so unsupported GPU counters render as unavailable, not zero.
#[repr(C)]
pub struct VsMonitorSnapshot {
    pub flags: u32,
    pub _padding: u32,
    pub fps: f64,
    pub ms_per_frame: f64,
    pub gpu_pct: f64,
    pub cpu_pct: f64,
    pub ram_private: u64,
    pub vram_used: u64,
    pub vram_budget: u64,
    pub uptime_seconds: u64,
    pub card_vram: u64,
    pub card_name: [u8; 128],
    pub driver: [u8; 64],
}

impl Default for VsMonitorSnapshot {
    fn default() -> Self {
        Self {
            flags: 0, _padding: 0, fps: 0.0, ms_per_frame: 0.0, gpu_pct: 0.0, cpu_pct: 0.0,
            ram_private: 0, vram_used: 0, vram_budget: 0, uptime_seconds: 0, card_vram: 0,
            card_name: [0; 128], driver: [0; 64],
        }
    }
}

fn copy_c_string(target: &mut [u8], value: Option<&str>) {
    target.fill(0);
    if let Some(value) = value {
        let bytes = value.as_bytes();
        let count = bytes.len().min(target.len().saturating_sub(1));
        target[..count].copy_from_slice(&bytes[..count]);
    }
}

#[no_mangle]
pub extern "system" fn vicestar_monitor_create(pid: u32) -> *mut Monitor {
    std::panic::catch_unwind(|| Box::into_raw(Box::new(Monitor::new(pid))))
        .unwrap_or(std::ptr::null_mut())
}

#[no_mangle]
pub unsafe extern "system" fn vicestar_monitor_sample(
    monitor: *mut Monitor,
    fps: f64,
    ms_per_frame: f64,
    frame_counter_valid: u32,
    output: *mut VsMonitorSnapshot,
) -> i32 {
    if monitor.is_null() || output.is_null() { return 0; }
    std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| {
        let monitor = unsafe { &mut *monitor };
        let output = unsafe { &mut *output };
        *output = VsMonitorSnapshot::default();
        let stats = monitor.sample(
            (frame_counter_valid != 0).then_some(fps),
            (frame_counter_valid != 0).then_some(ms_per_frame),
        );
        if let Some(v) = stats.fps { output.flags |= 1 << 0; output.fps = v; }
        if let Some(v) = stats.ms_per_frame { output.flags |= 1 << 1; output.ms_per_frame = v; }
        if let Some(v) = stats.gpu_pct { output.flags |= 1 << 2; output.gpu_pct = v; }
        if let Some(v) = stats.cpu_pct { output.flags |= 1 << 3; output.cpu_pct = v; }
        if let Some(v) = stats.ram_private { output.flags |= 1 << 4; output.ram_private = v; }
        if let Some(v) = stats.vram_used { output.flags |= 1 << 5; output.vram_used = v; }
        if let Some(v) = stats.vram_budget { output.flags |= 1 << 6; output.vram_budget = v; }
        if let Some(v) = stats.uptime { output.flags |= 1 << 7; output.uptime_seconds = v.as_secs(); }
        if let Some(v) = stats.card_vram { output.flags |= 1 << 8; output.card_vram = v; }
        if stats.card_name.is_some() { output.flags |= 1 << 9; }
        if stats.driver.is_some() { output.flags |= 1 << 10; }
        copy_c_string(&mut output.card_name, stats.card_name.as_deref());
        copy_c_string(&mut output.driver, stats.driver.as_deref());
        1
    })).unwrap_or(0)
}

#[no_mangle]
pub unsafe extern "system" fn vicestar_monitor_destroy(monitor: *mut Monitor) {
    if !monitor.is_null() {
        let _ = std::panic::catch_unwind(std::panic::AssertUnwindSafe(|| unsafe { drop(Box::from_raw(monitor)); }));
    }
}

// ---------------------------------------------------------------------------
// Example usage
// ---------------------------------------------------------------------------
//
// // Monitor GTA V (replace 1234 with actual PID from Task Manager)
// let mut mon = Monitor::new(1234);
// loop {
//     let stats = mon.sample(None, None);  // fps/ms come from your frame hook if any
//     println!("{}", stats.title_line());
//     println!("GPU: {:?}%  CPU: {:?}%  RAM: {:?} MB  VRAM: {:?}",
//         stats.gpu_pct,
//         stats.cpu_pct,
//         stats.ram_private.map(|b| b / 1_048_576),
//         stats.vram_str());
//     std::thread::sleep(std::time::Duration::from_secs(1));
// }
//
// // Monitor the current process (self-monitoring, like ALFRED does)
// let mut mon = Monitor::new(0);
// let stats = mon.sample(Some(60.0), Some(16.7));
