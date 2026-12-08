# GameCrashDiag · Durum API'si (`-Status`)

Tek komut, tek satır JSON. Tam sürüm: [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- Alan adları değişmez ve silinmez, yalnızca eklenir.
- Ayrıştırmadan önce `schema == 1` kontrol edin.
- Sayılar sayısal, mantıksal değerler `true/false` olarak gelir.

## Alanlar

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | Yapı sürümü (1) |
| `api` | string | — | API sürümü (1.0) |
| `gpu_name` | string | — | GPU modeli |
| `gpu_temp_c` | number | °C | GPU çekirdek sıcaklığı |
| `gpu_power_w` | number | W | GPU gücü |
| `gpu_util_pct` | number | % | GPU kullanımı |
| `vram_used_mb` | number | MB | Kullanılan VRAM |
| `vram_total_mb` | number | MB | Toplam VRAM |
| `power_limit_w` | number | W | GPU güç limiti |
| `cpu_temp_c` | number | °C | CPU sıcaklığı (DTS veya ACPI) |
| `cpu_mhz` | int | MHz | CPU hızı |
| `cpu_util_pct` | number | % | CPU kullanımı |
| `ram_used_pct` | number | % | Kullanılan RAM |
| `gpu_faults_30m` | int | episodes | Son 30 dk GPU sürücü hataları |
| `ec_timeouts_30m` | int | events | Son 30 dk EC zaman aşımları |
| `critical_battery_30m` | int | events | Son 30 dk hatalı pil uyarıları |
| `unclean_shutdown_30m` | int | events | Son 30 dk anormal kapanmalar |
| `throttlestop` | bool | — | ThrottleStop çalışıyor mu |
| `ac_online` | bool | — | Prize takılı mı |
| `battery_v` | number | V | Pil voltajı |
| `monitor_running` | bool | — | İzleme çalışıyor mu |
| `cpu_temp_source` | string | — | Sıcaklık kaynağı: DTS / ACPI |
| `pawnio` | string | — | PawnIO sürücüsü (present/missing) |
| `game` | string | — | Algılanan oyun |
| `session_minutes` | number | min | Oturum süresi |
| `in_session` | bool | — | Oturum açık mı |
| `recording` | bool | — | Kayıt sürüyor mu |
| `sys_power_w` | number | W | Sistem gücü (tahmini) |
| `sys_power_est` | bool | — | Tahmini mi |
| `sys_power_source` | string | — | Kaynak: measured / calibrated / estimate |
| `time` | string | — | Örnekleme zamanı |

## Hızlı kontroller

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | İşi duraklat, yükü azalt veya sürücüyü kontrol et. |
| `gpu_temp_c >= 80` | Yükü azalt veya duraklat. |
| `throttlestop == false` | CPU limiti 200 W olabilir; sıcaklıklar artar. |

> Alan adları sabit arayüz olduğu için İngilizce bırakılmıştır.
