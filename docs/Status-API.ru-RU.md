# GameCrashDiag · API состояния (`-Status`)

Одна команда — одна строка JSON в stdout. Полная версия: [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

## Совместимость

- Имена полей не меняются и не удаляются, только добавляются.
- Проверяйте `schema == 1` перед разбором.
- Все числа — числового типа, логические — `true/false`.

## Поля

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | Версия структуры (1) |
| `api` | string | — | Версия API (1.0) |
| `gpu_name` | string | — | Модель GPU |
| `gpu_temp_c` | number | °C | Температура ядра GPU |
| `gpu_power_w` | number | W | Потребление GPU |
| `gpu_util_pct` | number | % | Загрузка GPU |
| `vram_used_mb` | number | MB | Использовано видеопамяти |
| `vram_total_mb` | number | MB | Объём видеопамяти |
| `power_limit_w` | number | W | Лимит мощности GPU |
| `cpu_temp_c` | number | °C | Температура CPU (DTS или ACPI) |
| `cpu_mhz` | int | MHz | Частота CPU |
| `cpu_util_pct` | number | % | Загрузка CPU |
| `ram_used_pct` | number | % | Занятая ОЗУ |
| `gpu_faults_30m` | int | events | Ошибки драйвера GPU за 30 мин |
| `ec_timeouts_30m` | int | events | Таймауты EC за 30 мин |
| `critical_battery_30m` | int | events | Ложные «критические» батареи |
| `unclean_shutdown_30m` | int | events | Нештатные выключения за 30 мин |
| `throttlestop` | bool | — | Запущен ли ThrottleStop |
| `ac_online` | bool | — | Подключено ли питание |
| `battery_v` | number | V | Напряжение батареи |
| `monitor_running` | bool | — | Работает ли мониторинг |
| `cpu_temp_source` | string | — | Источник температуры: DTS или ACPI |
| `pawnio` | string | — | Драйвер PawnIO (present/missing) |
| `game` | string | — | Обнаруженная игра |
| `session_minutes` | number | min | Длительность сессии |
| `in_session` | bool | — | Идёт ли сессия |
| `recording` | bool | — | Идёт ли запись |
| `sys_power_w` | number | W | Мощность системы (оценка) |
| `sys_power_est` | bool | — | Оценка ли это значение |
| `sys_power_source` | string | — | Источник: measured / calibrated / estimate |
| `time` | string | — | Время выборки |

## Быстрая проверка

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | Приостановить работу, снизить нагрузку или проверить драйвер. |
| `gpu_temp_c >= 80` | Снизить нагрузку или приостановить. |
| `throttlestop == false` | Предел мощности CPU может быть 200 Вт — температура вырастет. |

> Названия полей оставлены на английском специально: они стабильны и не переводятся.
