# GameCrashDiag · 状态接口（-Status）

[中文](Status-API.md) · [English](Status-API.en.md) · [Русский](Status-API.ru-RU.md) · [Español](Status-API.es-ES.md) · [Français](Status-API.fr-FR.md) · [Deutsch](Status-API.de-DE.md) · [Türkçe](Status-API.tr-TR.md) · [繁體中文](Status-API.zh-TW.md) · [日本語](Status-API.ja-JP.md) · [한국어](Status-API.ko-KR.md) · [Português](Status-API.pt-BR.md)

**版本：schema 1 / api 1.0**　调用方式：命令行，输出一行 JSON。

```powershell
D:\Program Files\GameCrashDiag6\GameCrashDiag6.exe -Status
```

- 托盘版正在运行时也能调用（只读，不抢单实例锁）
- 每次调用约 250 ms（内部有一次 nvidia-smi 回退）
- 建议每批任务前调用 1 次，不要每张图调用

## 兼容性约定

| 规则 | 说明 |
|---|---|
| **字段名不改** | 已有字段永远不改名、不改单位 |
| **只加不删** | 新字段可以追加，旧字段保留 |
| **schema 字段** | 结构变化时递增；解析方应检查 `schema == 1` |
| 数值单位 | 见下表，全部为数值型（非字符串），布尔为 `true/false` |

解析方建议：忽略不认识的字段，不要因为多出字段而报错。

## 字段表

| 字段 | 类型 | 单位 | 说明 |
|---|---|---|---|
| `schema` | int | — | 结构版本，当前为 1 |
| `api` | string | — | 接口版本，当前 "1.0" |
| `gpu_name` | string | — | 显卡型号 |
| `gpu_temp_c` | number | °C | GPU 核心温度 |
| `gpu_power_w` | number | W | GPU 当前功耗 |
| `gpu_util_pct` | number | % | GPU 核心占用 |
| `vram_used_mb` | number | MB | 显存已用 |
| `vram_total_mb` | number | MB | 显存总量 |
| `power_limit_w` | number | W | GPU 功耗上限（默认 150） |
| `cpu_temp_c` | number | °C | CPU 温度（ACPI 热区） |
| `sys_power_w` | number | W | 整机功耗估算（CPU 封装 + GPU + 其它，见 `data\power.ini` 的 `overhead_w`，默认 20） |
| `sys_power_est` | bool | — | 整机功耗是否为估算值 |
| `sys_power_source` | string | — | `measured`（电池放电实测）/ `calibrated`（已自动校准）/ `estimate`（默认开销估算） |
| `cpu_mhz` | int | MHz | CPU 当前频率 |
| `cpu_util_pct` | number | % | CPU 占用 |
| `ram_used_pct` | number | % | 内存占用 |
| `gpu_faults_30m` | int | 条 | 最近 30 分钟显卡驱动重置次数（同一次重置的连发事件按 10 秒聚合） |
| `ec_timeouts_30m` | int | 次 | 最近 30 分钟 EC 通信超时 |
| `critical_battery_30m` | int | 次 | 最近 30 分钟临界电量误报 |
| `unclean_shutdown_30m` | int | 次 | 最近 30 分钟非正常关机事件 |
| `throttlestop` | bool | — | ThrottleStop 是否在运行 |
| `ac_online` | bool | — | 是否接着电源 |
| `battery_v` | number | V | 电池电压 |
| `monitor_running` | bool | — | 监控程序自身是否在运行 |
| `time` | string | — | 采集时间 `yyyy-MM-dd HH:mm:ss` |

## 建议的健康判定

| 条件 | 处理 |
|---|---|
| `gpu_faults_30m > 0` | 暂停批量，等清零（或降低负载） |
| `power_limit_w != 150` | 检查 MSI Center，可能切到了游戏模式 |
| `gpu_temp_c >= 80` | 降速或暂停 |
| `vram_used_mb >= 15000` | 减小批量/分辨率 |
| `ec_timeouts_30m > 0` | 建议做 EC 复位 |
| `throttlestop == false` | CPU 功耗墙可能是 200W，温度会飙 |
| `monitor_running == false` | 监控没启动，建议先启动托盘版 |

## 示例

```json
{"schema":1,"api":"1.0",
 "gpu_name":"NVIDIA GeForce RTX 3080 Ti Laptop GPU",
 "gpu_temp_c":35,"gpu_power_w":20.5,"gpu_util_pct":25,
 "vram_used_mb":7877.95,"vram_total_mb":16384,
 "power_limit_w":150,
 "cpu_temp_c":45.1,"cpu_mhz":976,"cpu_util_pct":8,"ram_used_pct":33,
 "gpu_faults_30m":0,"ec_timeouts_30m":0,"critical_battery_30m":0,"unclean_shutdown_30m":0,
 "throttlestop":true,"ac_online":true,"battery_v":16.02,
 "monitor_running":true,"time":"2026-11-29 13:05:49"}
```

## Python 调用

```python
import json, subprocess

EXE = r"D:\Program Files\GameCrashDiag6\GameCrashDiag6.exe"

def status():
    out = subprocess.check_output([EXE, "-Status"], text=True,
                                  encoding="utf-8", errors="replace", timeout=15)
    for line in out.splitlines():
        if line.strip().startswith("{"):
            return json.loads(line)
    raise RuntimeError("no JSON: " + out[:200])

s = status()
assert s["schema"] == 1
if s["gpu_faults_30m"] > 0:
    print("暂停：显卡报错", s["gpu_faults_30m"])
```

或者直接用仓库里的 `tools/gpu_guard.py`（已封装阈值判断和等待逻辑）。

## 其他只读开关（同样可在托盘运行时调用）

| 开关 | 输出 |
|---|---|
| `-TestGpuReport` | 24 小时显卡报错分类统计 + 结论 |
| `-TestPower` | 24 小时 EC / 电池 / 关机 / 显卡事件统计 |
| `-TestCodes` | 错误码解读自检 |
