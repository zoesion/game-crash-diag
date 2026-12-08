# GameCrashDiag · API de estado (`-Status`)

Un comando, una línea JSON en stdout. Versión completa: [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

## Compatibilidad

- Los nombres de campo no cambian ni se eliminan; solo se añaden.
- Comprueba `schema == 1` antes de analizar.
- Los números son numéricos y los booleanos `true/false`.

## Campos

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | Versión de estructura (1) |
| `api` | string | — | Versión de API (1.0) |
| `gpu_name` | string | — | Modelo de GPU |
| `gpu_temp_c` | number | °C | Temperatura del núcleo GPU |
| `gpu_power_w` | number | W | Consumo de GPU |
| `gpu_util_pct` | number | % | Uso de GPU |
| `vram_used_mb` | number | MB | VRAM usada |
| `vram_total_mb` | number | MB | VRAM total |
| `power_limit_w` | number | W | Límite de potencia GPU |
| `cpu_temp_c` | number | °C | Temperatura de CPU (DTS o ACPI) |
| `cpu_mhz` | int | MHz | Frecuencia de CPU |
| `cpu_util_pct` | number | % | Uso de CPU |
| `ram_used_pct` | number | % | Memoria usada |
| `gpu_faults_30m` | int | events | Errores del controlador GPU (30 min) |
| `ec_timeouts_30m` | int | events | Timeouts de EC (30 min) |
| `critical_battery_30m` | int | events | Falsos avisos de batería crítica |
| `unclean_shutdown_30m` | int | events | Apagados anómalos (30 min) |
| `throttlestop` | bool | — | ¿ThrottleStop en ejecución? |
| `ac_online` | bool | — | ¿Conectado a la red? |
| `battery_v` | number | V | Voltaje de batería |
| `monitor_running` | bool | — | ¿Monitorización activa? |
| `cpu_temp_source` | string | — | Origen de la temperatura: DTS o ACPI |
| `pawnio` | string | — | Controlador PawnIO (present/missing) |
| `game` | string | — | Juego detectado |
| `session_minutes` | number | min | Duración de la sesión |
| `in_session` | bool | — | ¿Sesión activa? |
| `recording` | bool | — | ¿Grabando? |
| `sys_power_w` | number | W | Potencia del sistema (estimada) |
| `sys_power_est` | bool | — | ¿Es una estimación? |
| `sys_power_source` | string | — | Origen: measured / calibrated / estimate |
| `time` | string | — | Hora de la muestra |

## Comprobaciones rápidas

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | Pausa el trabajo, baja la carga o revisa el controlador. |
| `gpu_temp_c >= 80` | Baja la carga o pausa. |
| `throttlestop == false` | El límite de CPU puede ser 200 W: subirán las temperaturas. |

> Los nombres de campo se dejan en inglés a propósito: son estables y no se traducen.
