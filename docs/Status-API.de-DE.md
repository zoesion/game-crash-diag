# GameCrashDiag · Status-API (`-Status`)

Ein Befehl, eine JSON-Zeile auf der Standardausgabe. Vollständige Fassung: [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- Feldnamen ändern sich nicht und verschwinden nicht; sie werden nur ergänzt.
- Vor dem Auswerten `schema == 1` prüfen.
- Zahlen sind numerisch, Wahrheitswerte `true/false`.

## Felder

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | Strukturversion (1) |
| `api` | string | — | API-Version (1.0) |
| `gpu_name` | string | — | GPU-Modell |
| `gpu_temp_c` | number | °C | GPU-Kerntemperatur |
| `gpu_power_w` | number | W | GPU-Leistung |
| `gpu_util_pct` | number | % | GPU-Last |
| `vram_used_mb` | number | MB | Belegter VRAM |
| `vram_total_mb` | number | MB | VRAM gesamt |
| `power_limit_w` | number | W | GPU-Leistungslimit |
| `cpu_temp_c` | number | °C | CPU-Temperatur (DTS oder ACPI) |
| `cpu_mhz` | int | MHz | CPU-Takt |
| `cpu_util_pct` | number | % | CPU-Last |
| `ram_used_pct` | number | % | Belegter Arbeitsspeicher |
| `gpu_faults_30m` | int | episodes | GPU-Treiberfehler (30 Min.) |
| `ec_timeouts_30m` | int | events | EC-Timeouts (30 Min.) |
| `critical_battery_30m` | int | events | Falsche Akku-Warnungen |
| `unclean_shutdown_30m` | int | events | Ungewöhnliche Abschaltungen (30 Min.) |
| `throttlestop` | bool | — | Läuft ThrottleStop? |
| `ac_online` | bool | — | Am Netzteil? |
| `battery_v` | number | V | Akkuspannung |
| `monitor_running` | bool | — | Überwachung aktiv? |
| `cpu_temp_source` | string | — | Temperaturquelle: DTS oder ACPI |
| `pawnio` | string | — | PawnIO-Treiber (present/missing) |
| `game` | string | — | Erkanntes Spiel |
| `session_minutes` | number | min | Sitzungsdauer |
| `in_session` | bool | — | Sitzung aktiv? |
| `recording` | bool | — | Aufzeichnung aktiv? |
| `sys_power_w` | number | W | Systemleistung (geschätzt) |
| `sys_power_est` | bool | — | Ist das eine Schätzung? |
| `sys_power_source` | string | — | Quelle: measured / calibrated / estimate |
| `time` | string | — | Zeitpunkt der Messung |

## Schnellprüfungen

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | Arbeit pausieren, Last senken oder Treiber prüfen. |
| `gpu_temp_c >= 80` | Last senken oder pausieren. |
| `throttlestop == false` | Das CPU-Limit kann 200 W sein – die Temperaturen steigen. |

> Feldnamen bleiben absichtlich englisch: Sie sind eine stabile Schnittstelle.
