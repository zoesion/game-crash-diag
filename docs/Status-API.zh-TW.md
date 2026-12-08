# GameCrashDiag · 狀態介面（`-Status`）

一行命令輸出一行 JSON。完整版本：[Status-API.en.md](Status-API.en.md)。

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- 欄位名稱不變、不刪除，只會追加。
- 解析前請檢查 `schema == 1`。
- 數值為數字型別，布林為 `true/false`。

## 欄位

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | 結構版本（1） |
| `api` | string | — | 介面版本（1.0） |
| `gpu_name` | string | — | 顯示卡型號 |
| `gpu_temp_c` | number | °C | GPU 核心溫度 |
| `gpu_power_w` | number | W | GPU 功耗 |
| `gpu_util_pct` | number | % | GPU 使用率 |
| `vram_used_mb` | number | MB | 已用顯示記憶體 |
| `vram_total_mb` | number | MB | 顯示記憶體總量 |
| `power_limit_w` | number | W | GPU 功耗上限 |
| `cpu_temp_c` | number | °C | CPU 溫度（DTS 或 ACPI） |
| `cpu_mhz` | int | MHz | CPU 頻率 |
| `cpu_util_pct` | number | % | CPU 使用率 |
| `ram_used_pct` | number | % | 記憶體使用率 |
| `gpu_faults_30m` | int | events | 近 30 分鐘 GPU 驅動錯誤 |
| `ec_timeouts_30m` | int | events | 近 30 分鐘 EC 逾時 |
| `critical_battery_30m` | int | events | 近 30 分鐘臨界電量誤報 |
| `unclean_shutdown_30m` | int | events | 近 30 分鐘非正常關機 |
| `throttlestop` | bool | — | ThrottleStop 是否執行 |
| `ac_online` | bool | — | 是否接著電源 |
| `battery_v` | number | V | 電池電壓 |
| `monitor_running` | bool | — | 監控是否執行 |
| `cpu_temp_source` | string | — | 溫度來源 DTS / ACPI |
| `pawnio` | string | — | PawnIO 驅動狀態 |
| `game` | string | — | 目前偵測到的遊戲 |
| `session_minutes` | number | min | 本局時長 |
| `in_session` | bool | — | 是否在對局中 |
| `recording` | bool | — | 是否在記錄 |
| `sys_power_w` | number | W | 整機功耗（估算） |
| `sys_power_est` | bool | — | 是否為估算值 |
| `sys_power_source` | string | — | 來源 measured / calibrated / estimate |
| `time` | string | — | 取樣時間 |

## 快速判斷

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | 暫停批次，降低負載或檢查驅動。 |
| `gpu_temp_c >= 80` | 降低負載或暫停。 |
| `throttlestop == false` | CPU 功耗牆可能為 200W，溫度會升高。 |

> 欄位名稱刻意保留英文：它們是固定介面，不翻譯。
