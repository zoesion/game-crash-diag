# GameCrashDiag

**Downclock, power-cap, LAN monitoring and crash forensics for Windows games that die with `DXGI_ERROR_DEVICE_HUNG`.**

[![Latest release](https://img.shields.io/github/v/release/zoesion/game-crash-diag?label=release)](https://github.com/zoesion/game-crash-diag/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-2b7)](https://github.com/zoesion/game-crash-diag/releases/latest)
[![License](https://img.shields.io/github/license/zoesion/game-crash-diag)](LICENSE)
[![Language](https://img.shields.io/badge/UI-11%20languages-56d6b2)](docs/本地化备忘录.md)

![Main window](docs/main.png)

**[⬇ Download the latest build (Windows 10/11 x64)](https://github.com/zoesion/game-crash-diag/releases/latest)**　·　
[中文 README](README.md)　·　[Safety](#safety)　·　[FAQ](#faq)　·　[Screenshots](#screenshots)

> **MIT, open source** · no game injection · no game memory access · no game file changes · data stays on your machine

## What it does

| | Feature | Detail |
|---|---|---|
| **1** | **Fix, not just watch** | Hard cap on the GPU clock through the official `nvidia-smi` helper, plus a CPU package power limit (PL1/PL2 with a **1-second time window**, which is what makes the limit actually bite). Applied per game, reverted when you quit. |
| **2** | **LAN dashboard** | Open `http://<pc-ip>:8765/` on a phone or tablet while the game stays fullscreen. Read-only, no account. |
| **3** | **Crash forensics** | 0.5-second sampling; after a crash it writes a report with the last telemetry, system events, GPU fault counts, thermal resistance and ranked suggestions. Reads `.mdmp` dumps too. |

**Field test (same laptop, Battlefield 6):**

| | Before | After |
|---|---|---|
| Survival | crashed within 20–30 min | **79 minutes, 0 crashes** |
| GPU faults | 33 × `nvlddmkm` id 13 | **0** |
| CPU temperature | 95–100 °C | **77–84 °C** (same 55/75 W) |

Full investigation: [docs/诊断结论-BF6闪退.md](docs/诊断结论-BF6闪退.md) (Chinese).

## How the recommendations work

Every finished session appends one row to `data\profile.csv` (GPU cap, PL1/PL2, temperatures, faults, crash flag, minutes).
The GPU suggestion is a survival ladder — the highest cap whose sessions never crashed and ran at least 30 minutes in
total. The CPU suggestion reads the last session's temperature distribution (average, 95th percentile, share above 90 °C)
and moves one step up, holds, or one step down. Sample counts are always shown, nothing is guessed below 100 samples, and
everything stays local.

## Safety

| It **does** | It **does not** |
|---|---|
| Cap the GPU clock through NVIDIA's own `nvidia-smi` | ❌ inject into games, hook DLLs, read game memory |
| Write CPU PL1/PL2 by briefly launching a locally installed ThrottleStop (then closing it) | ❌ modify game files or touch anti-cheat |
| Read sensors: NVML (GPU), `GetSystemTimes` / perf counters (CPU), battery (system power calibration) | ❌ upload anything, no cloud account |
| Write local logs, crash reports and CSV samples under `data\` and `logs\` | ❌ install drivers or kernel modules |

- **Elevated helper**: only the helper runs as admin (MSR writes, `nvidia-smi`, EC reads). The UI runs as a normal user.
- **Open source**: client is MIT, audit it line by line ([LICENSE](LICENSE)).
- **Antivirus false positives**: the program kills the ThrottleStop process, writes a Run key and starts an elevated
  helper — heuristics dislike that. Verify the SHA-256 from the release page, whitelist the folder, or build from source.
- **Anti-cheat**: it never reads or writes game processes. If you are cautious, start with monitoring only and leave the
  limits disabled.

## Install

1. Download `GameCrashDiag7-vX.Y.Z-setup.exe` from [Releases](https://github.com/zoesion/game-crash-diag/releases/latest).
2. Run it (Windows may show SmartScreen; see the FAQ).
3. Start the game — the window switches to game mode automatically.

Requirements: Windows 10/11 x64, .NET Framework 4.8, an NVIDIA GPU for the clock cap (monitoring and reports also work
on other GPUs, with fewer sensors).

## FAQ

**SmartScreen / antivirus warning on install?**
No code signature (personal project) and the app performs sensitive operations (killing a process, writing autostart,
starting an elevated helper). Check the SHA-256, whitelist the folder, or compile from source (`构建v7.ps1`).

**Why does it need administrator rights?**
Only the helper: MSR 0x610 (PL1/PL2), `nvidia-smi -lgc`, EC temperature reads. Monitoring and reports run unelevated.

**Which games are supported?**
Any game running fullscreen (or borderless fullscreen) is recorded, grouped per process under `logs\<game>\`.
Clock/power limits apply only to the game list, which is auto-detected and editable.

**Does it upload data?**
No. Everything is under `data\` and `logs\`; no account, no cloud calls (an optional update check can be turned off).

**The LAN page does not open?**
Check that phone and PC are on the same network, use the port shown in the app (default 8765, it walks forward if the
port is busy), and allow the app on Private networks when the firewall prompts.

**Does it cost FPS?**
Monitoring costs roughly 1–4 % of one core. Clock/power limits do cost FPS — that is the trade you make for stability,
and both can be switched off at any time.

## Screenshots

![Crash report](docs/diagnosis.png)

**Crash report** — last 40 telemetry rows, the surrounding event log, thermal resistance and ranked advice.

![Web dashboard](docs/web.png)

**LAN dashboard** — read-only page for a phone or tablet.

![English UI](docs/main.en.png)

**English UI** — same window with the language set to English.

## Case studies

- Battlefield 6 `DXGI_ERROR_DEVICE_HUNG` investigation and mitigation: [docs/诊断结论-BF6闪退.md](docs/诊断结论-BF6闪退.md)
- 107-minute field test on driver 610.88 (0 crashes, 0 TDR): [docs/测试记录-BF6-610.88.md](docs/测试记录-BF6-610.88.md)

## Status API

Read-only JSON for external pipelines: [docs/Status-API.en.md](docs/Status-API.en.md) · [中文](docs/Status-API.md)

## License

**Open core.** The client is MIT (use, modify, redistribute, including commercially; keep the copyright notice).
A future cloud analysis service would stay closed. `GameCrashDiag` name and logo are reserved; MIT does not grant the
right to publish modified builds under that name.

## Keywords

game crash diagnostics, DXGI_ERROR_DEVICE_HUNG, 0x887A0006, 0x887A0005, TDR, nvlddmkm, GPU downclock, GPU clock cap,
nvidia-smi -lgc, CPU power limit, PL1 PL2, MSR 0x610, undervolt, power wall, thermal throttling, temperature monitor,
LAN dashboard, hardware diagnostics, crash report, gaming laptop cooling, Windows gaming tool
