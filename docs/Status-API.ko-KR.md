# GameCrashDiag · 상태 API(`-Status`)

명령 한 번에 JSON 한 줄을 출력합니다. 전체 문서: [Status-API.en.md](Status-API.en.md).

```powershell
D:\Program Files\GameCrashDiag7\GameCrashDiag7.exe -Status
```

- 필드 이름은 변경·삭제되지 않고 추가만 됩니다.
- 해석 전에 `schema == 1` 을 확인하세요.
- 숫자는 숫자형, 불리언은 `true/false` 입니다.

## 필드

| field | type | unit | meaning |
|---|---|---|---|
| `schema` | int | — | 구조 버전(1) |
| `api` | string | — | API 버전(1.0) |
| `gpu_name` | string | — | GPU 모델 |
| `gpu_temp_c` | number | °C | GPU 코어 온도 |
| `gpu_power_w` | number | W | GPU 전력 |
| `gpu_util_pct` | number | % | GPU 사용률 |
| `vram_used_mb` | number | MB | 사용 중인 VRAM |
| `vram_total_mb` | number | MB | VRAM 총량 |
| `power_limit_w` | number | W | GPU 전력 상한 |
| `cpu_temp_c` | number | °C | CPU 온도(DTS 또는 ACPI) |
| `cpu_mhz` | int | MHz | CPU 클럭 |
| `cpu_util_pct` | number | % | CPU 사용률 |
| `ram_used_pct` | number | % | 메모리 사용률 |
| `gpu_faults_30m` | int | events | 최근 30분 GPU 오류 |
| `ec_timeouts_30m` | int | events | 최근 30분 EC 타임아웃 |
| `critical_battery_30m` | int | events | 최근 30분 잘못된 배터리 경고 |
| `unclean_shutdown_30m` | int | events | 최근 30분 비정상 종료 |
| `throttlestop` | bool | — | ThrottleStop 실행 여부 |
| `ac_online` | bool | — | 전원 연결 |
| `battery_v` | number | V | 배터리 전압 |
| `monitor_running` | bool | — | 모니터링 실행 여부 |
| `cpu_temp_source` | string | — | 온도 출처 DTS / ACPI |
| `pawnio` | string | — | PawnIO 드라이버 |
| `game` | string | — | 감지된 게임 |
| `session_minutes` | number | min | 세션 시간 |
| `in_session` | bool | — | 세션 중 여부 |
| `recording` | bool | — | 기록 중 여부 |
| `sys_power_w` | number | W | 시스템 전력(추정) |
| `sys_power_est` | bool | — | 추정값 여부 |
| `sys_power_source` | string | — | 출처 measured / calibrated / estimate |
| `time` | string | — | 샘플 시각 |

## 빠른 점검

| condition | action |
|---|---|
| `gpu_faults_30m > 0` | 작업을 멈추고 부하를 낮추거나 드라이버를 확인하세요. |
| `gpu_temp_c >= 80` | 부하를 낮추거나 중지하세요. |
| `throttlestop == false` | CPU 전력 상한이 200W일 수 있어 온도가 올라갑니다. |

> 필드 이름은 고정 인터페이스라 영어 그대로 둡니다.
