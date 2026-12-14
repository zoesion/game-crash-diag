// GameCrashDiag 的 Rust 采集 sidecar（实验）
//
// 作用：唯一调用 nvml.dll 的进程，每 500ms 写一行采样到指定文件。
// 格式与 C# 版 NvmlServer 完全一致，主程序不需要改读取逻辑：
//   ticks|temp|power|clockSm|clockMem|utilGpu|utilMem|memUsedMb|memTotalMb|pstate|throttle|powerLimitW|name
//
// 用法：
//   gcd-sensor.exe <sample-path>     持续写入
//   gcd-sensor.exe --once            打印一行到 stdout（用于测试）
//
// 说明：nvml.dll 用 LoadLibrary 动态加载，不依赖 .lib/.a 导入库，
// 这样 GNU 工具链也能直接编译；顺带在缺驱动时优雅退出而不是加载失败。

use std::env;
use std::ffi::{c_char, c_void, CStr};
use std::fs;
use std::io::Write;
use std::path::PathBuf;
use std::thread;
use std::time::{Duration, SystemTime, UNIX_EPOCH};

type NvmlDevice = *mut c_void;

#[repr(C)]
struct Utilization {
    gpu: u32,
    memory: u32,
}

#[repr(C)]
struct Memory {
    total: u64,
    free: u64,
    used: u64,
}

#[link(name = "kernel32")]
extern "system" {
    fn LoadLibraryA(name: *const u8) -> *mut c_void;
    fn GetProcAddress(module: *mut c_void, name: *const u8) -> *mut c_void;
    fn FreeLibrary(module: *mut c_void) -> i32;
    fn CreateMutexA(attr: *mut c_void, owner: i32, name: *const u8) -> *mut c_void;
    fn GetLastError() -> u32;
}

type FnInit = unsafe extern "system" fn() -> i32;
type FnShutdown = unsafe extern "system" fn() -> i32;
type FnGetHandle = unsafe extern "system" fn(u32, *mut NvmlDevice) -> i32;
type FnGetName = unsafe extern "system" fn(NvmlDevice, *mut c_char, u32) -> i32;
type FnGetTemp = unsafe extern "system" fn(NvmlDevice, u32, *mut u32) -> i32;
type FnGetPower = unsafe extern "system" fn(NvmlDevice, *mut u32) -> i32;
type FnGetClock = unsafe extern "system" fn(NvmlDevice, u32, *mut u32) -> i32;
type FnGetUtil = unsafe extern "system" fn(NvmlDevice, *mut Utilization) -> i32;
type FnGetMem = unsafe extern "system" fn(NvmlDevice, *mut Memory) -> i32;
type FnGetPstate = unsafe extern "system" fn(NvmlDevice, *mut u32) -> i32;
type FnGetThrottle = unsafe extern "system" fn(NvmlDevice, *mut u64) -> i32;
type FnGetLimit = unsafe extern "system" fn(NvmlDevice, *mut u32) -> i32;

struct Api {
    module: *mut c_void,
    init: FnInit,
    shutdown: FnShutdown,
    get_handle: FnGetHandle,
    get_name: FnGetName,
    get_temp: FnGetTemp,
    get_power: FnGetPower,
    get_clock: FnGetClock,
    get_util: FnGetUtil,
    get_mem: FnGetMem,
    get_pstate: FnGetPstate,
    get_throttle: FnGetThrottle,
    get_limit: FnGetLimit,
}

impl Api {
    fn load() -> Option<Api> {
        unsafe {
            let module = LoadLibraryA(b"nvml.dll\0".as_ptr());
            if module.is_null() {
                return None;
            }
            macro_rules! sym {
                ($name:literal, $ty:ty) => {{
                    let p = GetProcAddress(module, concat!($name, "\0").as_ptr());
                    if p.is_null() {
                        FreeLibrary(module);
                        return None;
                    }
                    std::mem::transmute::<*mut c_void, $ty>(p)
                }};
            }
            Some(Api {
                module,
                init: sym!("nvmlInit_v2", FnInit),
                shutdown: sym!("nvmlShutdown", FnShutdown),
                get_handle: sym!("nvmlDeviceGetHandleByIndex_v2", FnGetHandle),
                get_name: sym!("nvmlDeviceGetName", FnGetName),
                get_temp: sym!("nvmlDeviceGetTemperature", FnGetTemp),
                get_power: sym!("nvmlDeviceGetPowerUsage", FnGetPower),
                get_clock: sym!("nvmlDeviceGetClockInfo", FnGetClock),
                get_util: sym!("nvmlDeviceGetUtilizationRates", FnGetUtil),
                get_mem: sym!("nvmlDeviceGetMemoryInfo", FnGetMem),
                get_pstate: sym!("nvmlDeviceGetPerformanceState", FnGetPstate),
                get_throttle: sym!("nvmlDeviceGetCurrentClocksThrottleReasons", FnGetThrottle),
                get_limit: sym!("nvmlDeviceGetEnforcedPowerLimit", FnGetLimit),
            })
        }
    }
}

impl Drop for Api {
    fn drop(&mut self) {
        unsafe {
            (self.shutdown)();
            if !self.module.is_null() {
                FreeLibrary(self.module);
            }
        }
    }
}

const TEMPERATURE_GPU: u32 = 0;
const CLOCK_SM: u32 = 1;
const CLOCK_MEM: u32 = 2;

// 0001-01-01 到 1970-01-01 的 100ns 数，用来对齐 C# DateTime.Ticks
const TICKS_1970: u64 = 621_355_968_000_000_000;

struct Sampler {
    api: Api,
    device: NvmlDevice,
    name: String,
}

impl Sampler {
    fn init() -> Option<Sampler> {
        let api = Api::load()?;
        unsafe {
            if (api.init)() != 0 {
                return None;
            }
            let mut dev: NvmlDevice = std::ptr::null_mut();
            if (api.get_handle)(0, &mut dev) != 0 {
                return None;
            }
            let mut buf = [0i8; 96];
            let mut name = String::from("GPU");
            if (api.get_name)(dev, buf.as_mut_ptr(), buf.len() as u32) == 0 {
                if let Ok(s) = CStr::from_ptr(buf.as_ptr()).to_str() {
                    name = s.to_string();
                }
            }
            Some(Sampler { api, device: dev, name })
        }
    }

    fn line(&self) -> Option<String> {
        unsafe {
            let mut temp: u32 = 0;
            let mut power_mw: u32 = 0;
            let mut clk_sm: u32 = 0;
            let mut clk_mem: u32 = 0;
            let mut util = Utilization { gpu: 0, memory: 0 };
            let mut mem = Memory { total: 0, free: 0, used: 0 };
            let mut pstate: u32 = 0;
            let mut throttle: u64 = 0;
            let mut limit_mw: u32 = 0;

            if (self.api.get_temp)(self.device, TEMPERATURE_GPU, &mut temp) != 0 {
                return None;
            }
            (self.api.get_power)(self.device, &mut power_mw);
            (self.api.get_clock)(self.device, CLOCK_SM, &mut clk_sm);
            (self.api.get_clock)(self.device, CLOCK_MEM, &mut clk_mem);
            (self.api.get_util)(self.device, &mut util);
            (self.api.get_mem)(self.device, &mut mem);
            (self.api.get_pstate)(self.device, &mut pstate);
            (self.api.get_throttle)(self.device, &mut throttle);
            (self.api.get_limit)(self.device, &mut limit_mw);

            let ticks = SystemTime::now()
                .duration_since(UNIX_EPOCH)
                .map(|d| d.as_nanos() as u64 / 100 + TICKS_1970)
                .unwrap_or(TICKS_1970);

            let name = self.name.replace('|', "/");
            Some(format!(
                "{}|{:.1}|{:.1}|{}|{}|{}|{}|{:.1}|{:.1}|P{}|{}|{:.1}|{}",
                ticks,
                temp as f64,
                power_mw as f64 / 1000.0,
                clk_sm,
                clk_mem,
                util.gpu,
                util.memory,
                mem.used as f64 / 1048576.0,
                mem.total as f64 / 1048576.0,
                pstate,
                throttle,
                limit_mw as f64 / 1000.0,
                name
            ))
        }
    }
}

fn write_atomic(path: &PathBuf, text: &str) {
    let tmp = path.with_extension("tmp");
    if fs::write(&tmp, text).is_ok() {
        let _ = fs::remove_file(path);
        let _ = fs::rename(&tmp, path);
    }
}

fn install_panic_hook() {
    std::panic::set_hook(Box::new(|info| {
        let msg = format!("{}", info);
        let ts = SystemTime::now().duration_since(UNIX_EPOCH).map(|d| d.as_secs()).unwrap_or(0);
        if let Ok(exe) = std::env::current_exe() {
            if let Some(dir) = exe.parent() {
                let data = dir.join("data");
                let _ = fs::create_dir_all(&data);
                if let Ok(mut f) = fs::OpenOptions::new().create(true).append(true).open(data.join("sensor-crash.log")) {
                    let _ = writeln!(f, "{} {}", ts, msg);
                }
            }
        }
    }));
}

fn main() {
    install_panic_hook();
    // 单实例：多个采集进程同时写同一个文件会互相覆盖
    unsafe {
        let m = CreateMutexA(std::ptr::null_mut(), 0, b"Global\\GameCrashDiagSensor\0".as_ptr());
        if m.is_null() || GetLastError() == 183 {
            return;
        }
    }

    let args: Vec<String> = env::args().collect();
    let once = args.iter().any(|a| a == "--once");
    let out = args
        .iter()
        .skip(1)
        .find(|a| !a.starts_with("--"))
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from("data/nvml-sample.txt"));

    let mut sampler = Sampler::init();
    loop {
        if sampler.is_none() {
            thread::sleep(Duration::from_secs(2));
            sampler = Sampler::init();
            if sampler.is_none() {
                continue;
            }
        }
        let line = sampler.as_ref().and_then(|s| s.line());
        match line {
            Some(l) => {
                if once {
                    println!("{}", l);
                    return;
                }
                write_atomic(&out, &l);
            }
            None => {
                sampler = None;
            }
        }
        thread::sleep(Duration::from_millis(500));
    }
}
