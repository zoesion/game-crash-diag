# GameCrashDiag · Status API (`-Status`)

[中文](Status-API.md) · [English](Status-API.en.md) · [Русский](Status-API.ru-RU.md) · [Español](Status-API.es-ES.md) · [Français](Status-API.fr-FR.md) · [Deutsch](Status-API.de-DE.md) · [Türkçe](Status-API.tr-TR.md) · [繁體中文](Status-API.zh-TW.md) · [日本語](Status-API.ja-JP.md) · [한국어](Status-API.ko-KR.md) · [Português](Status-API.pt-BR.md)

**schema 1 / api 1.0** — one command line, one JSON line on stdout.

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- works while the tray app is running (read-only, does not take the single-instance lock)
- roughly 250 ms per call (one internal `nvidia-smi` fallback)
- call once per batch of work, not once per image

## Compatibility rules

| Rule | Meaning |
|---|---|
| **Field names never change** | Existing fields keep their names and units forever |
| **Add only, never remove** | New fields are appended; old ones stay |
| **`schema` field** | Bumped when the shape changes; parsers should check `schema == 1` |
| Numeric units | See the table below; all numbers are numeric (not strings), booleans are `true/false` |

Parsers should ignore unknown fields instead of failing on them.

## Fields

| Field | Type | Unit | Meaning |
|---|---|---|---|
| `schema` | int | — | Structure version, currently 1 |
| `api` | string | — | API version, currently "1.0" |
| `gpu_name` | string | — | GPU model |
| `gpu_temp_c` | number | °C | GPU core temperature |
| `gpu_power_w` | number | W | Current GPU power draw |
| `gpu_util_pct` | number | % | GPU utilisation |
| `vram_used_mb` | number | MB | VRAM in use |
| `vram_total_mb` | number | MB | VRAM total |
| `power_limit_w` | number | W | GPU power limit (150 by default) |
| `cpu_temp_c` | number | °C | CPU temperature (ACPI thermal zone, or DTS when available) |
| `sys_power_w` | number | W | Estimated whole-system power (CPU package + GPU + the rest; set `overhead_w` in `data\power.ini`, default 20) |
| `sys_power_est` | bool | — | Whether that value is an estimate |
| `sys_power_source` | string | — | `measured` (battery discharge), `calibrated` (auto-learned overhead) or `estimate` (default 20 W) |
| `cpu_mhz` | int | MHz | Current CPU clock |
| `cpu_util_pct` | number | % | CPU utilisation |
| `ram_used_pct` | number | % | Memory utilisation |
| `gpu_faults_30m` | int | events | GPU driver resets in the last 30 min (events of one reset are merged within 10 s) |
| `ec_timeouts_30m` | int | events | Embedded-controller timeouts in the last 30 min |
| `critical_battery_30m` | int | events | Spurious critical-battery events in the last 30 min |
| `unclean_shutdown_30m` | int | events | Unexpected shutdowns in the last 30 min |
| `throttlestop` | bool | — | Whether ThrottleStop is running |
| `ac_online` | bool | — | Whether AC power is connected |
| `battery_v` | number | V | Battery voltage |
| `monitor_running` | bool | — | Whether the monitor itself is running |
| `cpu_temp_source` | string | — | `DTS`, `ACPI` or empty when unknown |
| `pawnio` | string | — | `present` / `missing` — the signed driver used for DTS |
| `game` | string | — | Detected game key, empty when idle |
| `session_minutes` | number | min | How long the current session has been running |
| `in_session` | bool | — | Whether a game session is being recorded |
| `recording` | bool | — | Whether telemetry is being written |
| `time` | string | — | Sample time `yyyy-MM-dd HH:mm:ss` |

## Suggested health checks

| Condition | Action |
|---|---|
| `gpu_faults_30m > 0` | Pause the batch until it clears (or lower the load) |
| `power_limit_w != 150` | Check MSI Center — the machine may be in a game profile |
| `gpu_temp_c >= 80` | Slow down or pause |
| `vram_used_mb >= 15000` | Reduce batch size or resolution |
| `ec_timeouts_30m > 0` | Consider an EC reset |
| `throttlestop == false` | The CPU power wall may be 200 W; temperatures will spike |
| `monitor_running == false` | The monitor is not running — start the tray app |

## Example

```json
{"schema":1,"api":"1.0",
 "gpu_name":"NVIDIA GeForce RTX 3080 Ti Laptop GPU",
 "gpu_temp_c":35,"gpu_power_w":20.5,"gpu_util_pct":25,
 "vram_used_mb":7877.95,"vram_total_mb":16384,
 "power_limit_w":150,
 "cpu_temp_c":45.1,"cpu_mhz":976,"cpu_util_pct":8,"ram_used_pct":33,
 "gpu_faults_30m":0,"ec_timeouts_30m":0,"critical_battery_30m":0,"unclean_shutdown_30m":0,
 "throttlestop":true,"ac_online":true,"battery_v":16.02,
 "monitor_running":true,"time":"2026-12-07 13:05:49"}
```

## Python

```python
import json, subprocess

EXE = r"D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe"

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
    print("pause: GPU errors", s["gpu_faults_30m"])
```

## Other read-only switches (also callable while the tray app runs)

| Switch | Output |
|---|---|
| `-TestGpuReport` | 24-hour GPU error classification with a verdict |
| `-TestPower` | 24-hour EC / battery / shutdown / GPU event counts |
| `-TestCodes` | Self-check of the error-code table |
