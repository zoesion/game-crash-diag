# GameCrashDiag · ステータス API（`-Status`）

コマンド 1 回で JSON を 1 行出力します。完全版: [Status-API.en.md](Status-API.en.md)。

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- フィールド名は変更・削除されず、追加のみです。
- 解析前に `schema == 1` を確認してください。
- 数値は数値型、真偽値は `true/false` です。

## フィールド

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | 構造バージョン（1） |
| `api` | string | — | API バージョン（1.0） |
| `gpu_name` | string | — | GPU 名 |
| `gpu_temp_c` | number | °C | GPU コア温度 |
| `gpu_power_w` | number | W | GPU 消費電力 |
| `gpu_util_pct` | number | % | GPU 使用率 |
| `vram_used_mb` | number | MB | VRAM 使用量 |
| `vram_total_mb` | number | MB | VRAM 総量 |
| `power_limit_w` | number | W | GPU 電力上限 |
| `cpu_temp_c` | number | °C | CPU 温度（DTS または ACPI） |
| `cpu_mhz` | int | MHz | CPU クロック |
| `cpu_util_pct` | number | % | CPU 使用率 |
| `ram_used_pct` | number | % | メモリ使用率 |
| `gpu_faults_30m` | int | events | 直近 30 分の GPU エラー |
| `ec_timeouts_30m` | int | events | 直近 30 分の EC タイムアウト |
| `critical_battery_30m` | int | events | 直近 30 分の誤った電池警告 |
| `unclean_shutdown_30m` | int | events | 直近 30 分の異常終了 |
| `throttlestop` | bool | — | ThrottleStop の稼働 |
| `ac_online` | bool | — | 電源接続 |
| `battery_v` | number | V | バッテリー電圧 |
| `monitor_running` | bool | — | 監視の稼働 |
| `cpu_temp_source` | string | — | 温度の取得元 DTS / ACPI |
| `pawnio` | string | — | PawnIO ドライバー |
| `game` | string | — | 検出中のゲーム |
| `session_minutes` | number | min | セッション時間 |
| `in_session` | bool | — | セッション中か |
| `recording` | bool | — | 記録中か |
| `sys_power_w` | number | W | システム電力（推定） |
| `sys_power_est` | bool | — | 推定値か |
| `sys_power_source` | string | — | 取得元 measured / calibrated / estimate |
| `time` | string | — | サンプル時刻 |

## 簡易チェック

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | 処理を止め、負荷を下げるかドライバーを確認。 |
| `gpu_temp_c >= 80` | 負荷を下げるか停止。 |
| `throttlestop == false` | CPU の電力上限が 200W の可能性。温度が上がります。 |

> フィールド名は固定インターフェースのため英語のままです。
