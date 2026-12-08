# GameCrashDiag · API de status (`-Status`)

Um comando, uma linha JSON na saída. Versão completa: [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

## Compatibilidade

- Nomes de campo nunca mudam nem são removidos; apenas acrescentados.
- Verifique `schema == 1` antes de interpretar.
- Números são numéricos e booleanos são `true/false`.

## Campos

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | Versão da estrutura (1) |
| `api` | string | — | Versão da API (1.0) |
| `gpu_name` | string | — | Modelo da GPU |
| `gpu_temp_c` | number | °C | Temperatura do núcleo da GPU |
| `gpu_power_w` | number | W | Consumo da GPU |
| `gpu_util_pct` | number | % | Uso da GPU |
| `vram_used_mb` | number | MB | VRAM em uso |
| `vram_total_mb` | number | MB | VRAM total |
| `power_limit_w` | number | W | Limite de potência da GPU |
| `cpu_temp_c` | number | °C | Temperatura da CPU (DTS ou ACPI) |
| `cpu_mhz` | int | MHz | Frequência da CPU |
| `cpu_util_pct` | number | % | Uso da CPU |
| `ram_used_pct` | number | % | Memória em uso |
| `gpu_faults_30m` | int | events | Erros de driver da GPU (30 min) |
| `ec_timeouts_30m` | int | events | Timeouts de EC (30 min) |
| `critical_battery_30m` | int | events | Falsos avisos de bateria crítica |
| `unclean_shutdown_30m` | int | events | Desligamentos anormais (30 min) |
| `throttlestop` | bool | — | ThrottleStop em execução? |
| `ac_online` | bool | — | Conectado à tomada? |
| `battery_v` | number | V | Tensão da bateria |
| `monitor_running` | bool | — | Monitoração ativa? |
| `cpu_temp_source` | string | — | Origem da temperatura: DTS ou ACPI |
| `pawnio` | string | — | Driver PawnIO (present/missing) |
| `game` | string | — | Jogo detectado |
| `session_minutes` | number | min | Duração da sessão |
| `in_session` | bool | — | Sessão ativa? |
| `recording` | bool | — | Gravando? |
| `sys_power_w` | number | W | Potência do sistema (estimada) |
| `sys_power_est` | bool | — | É uma estimativa? |
| `sys_power_source` | string | — | Origem: measured / calibrated / estimate |
| `time` | string | — | Hora da amostra |

## Verificações rápidas

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | Pause o trabalho, reduza a carga ou revise o driver. |
| `gpu_temp_c >= 80` | Reduza a carga ou pause. |
| `throttlestop == false` | O limite de CPU pode ser 200 W: a temperatura vai subir. |

> Os nomes de campo ficam em inglês de propósito: são estáveis e não são traduzidos.
