# GameCrashDiag · API d'état (`-Status`)

Une commande, une ligne JSON sur la sortie standard. Version complète : [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- Les noms de champs ne changent pas et ne disparaissent pas ; ils s'ajoutent seulement.
- Vérifiez `schema == 1` avant d'analyser.
- Les nombres sont numériques, les booléens valent `true/false`.

## Champs

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | Version de structure (1) |
| `api` | string | — | Version d'API (1.0) |
| `gpu_name` | string | — | Modèle de GPU |
| `gpu_temp_c` | number | °C | Température du cœur GPU |
| `gpu_power_w` | number | W | Consommation GPU |
| `gpu_util_pct` | number | % | Occupation GPU |
| `vram_used_mb` | number | MB | VRAM utilisée |
| `vram_total_mb` | number | MB | VRAM totale |
| `power_limit_w` | number | W | Limite de puissance GPU |
| `cpu_temp_c` | number | °C | Température CPU (DTS ou ACPI) |
| `cpu_mhz` | int | MHz | Fréquence CPU |
| `cpu_util_pct` | number | % | Occupation CPU |
| `ram_used_pct` | number | % | Mémoire utilisée |
| `gpu_faults_30m` | int | episodes | Erreurs du pilote GPU (30 min) |
| `ec_timeouts_30m` | int | events | Timeouts EC (30 min) |
| `critical_battery_30m` | int | events | Fausses alertes de batterie critique |
| `unclean_shutdown_30m` | int | events | Extinctions anormales (30 min) |
| `throttlestop` | bool | — | ThrottleStop en cours ? |
| `ac_online` | bool | — | Sur secteur ? |
| `battery_v` | number | V | Tension batterie |
| `monitor_running` | bool | — | Surveillance active ? |
| `cpu_temp_source` | string | — | Source de température : DTS ou ACPI |
| `pawnio` | string | — | Pilote PawnIO (present/missing) |
| `game` | string | — | Jeu détecté |
| `session_minutes` | number | min | Durée de session |
| `in_session` | bool | — | Session en cours ? |
| `recording` | bool | — | Enregistrement en cours ? |
| `sys_power_w` | number | W | Puissance système (estimée) |
| `sys_power_est` | bool | — | Est-ce une estimation ? |
| `sys_power_source` | string | — | Source : measured / calibrated / estimate |
| `time` | string | — | Heure de l'échantillon |

## Vérifications rapides

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | Suspendre le traitement, baisser la charge ou vérifier le pilote. |
| `gpu_temp_c >= 80` | Baisser la charge ou suspendre. |
| `throttlestop == false` | La limite CPU peut être à 200 W : les températures montent. |

> Les noms de champs restent en anglais : ce sont des noms d'interface stables, non traduits.
