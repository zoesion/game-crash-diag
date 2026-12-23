# 17 Battlefield 6 sessions, DXGI_ERROR_DEVICE_HUNG, and the real culprit: VRAM

> A field report from one laptop: MSI GE76, i9-12900HK, RTX 3080 Ti Laptop (16 GB VRAM), 2560×1440.
> Short version: the GPU was not overheating and the clock was capped. Another app was holding the VRAM.

## The symptom

Battlefield 6 (training range) would freeze after 20–70 minutes, then:

```
DXGI_ERROR_DEVICE_HUNG (0x887A0006)
```

Event Viewer showed `nvlddmkm` id 153 (display driver stopped responding and recovered).

The usual fixes were tried: driver swaps (610.88 ↔ 621.14), shader cache clears, no overclock,
lower graphics, frame caps. They helped, but the crash kept coming back.

## Log first, guess later

I wrote a small monitor that samples every 0.5 s:

```
GPU: temperature, power, core clock, memory clock, utilization, VRAM used
CPU: temperature, frequency, load, active cores, package power
System: TDR / GPU reset events, power state
```

After a crash it writes a report with the last 40 samples, the crash dump exception and the
surrounding system events.

I collected 17 sessions. Two are enough to show the pattern:

| Date | Duration | Result | Note |
|---|---|---|---|
| Dec 11, 15:15–18:59 | **227 min** | clean | ComfyUI was not running yet |
| Dec 11, 21:26–22:37 | **72 min** | crashed | ComfyUI started one minute earlier |

Same machine, same settings (GPU capped at 1700 MHz, CPU PL 45/60 W). The only difference was
whether another application was running.

At the crash:

```
GPU temp: avg 57.7 °C, max 60 °C
GPU clock: avg 1678 MHz, max 1695 MHz (cap held)
GPU power: avg 139 W, max 149 W
GPU utilization: dropped to 0 % in the last 30 s
Game VRAM peak: 7,505 MB
CPU max: 95 °C
Exception: 0x887A0006 DXGI_ERROR_DEVICE_HUNG
Module: KERNELBASE.dll+0xC933A
```

**The GPU was cool, the clock never exceeded the cap, and it still hung.**

## What was actually happening

After the crash, Task Manager showed a Python process (ComfyUI) holding **13.4 GB** of VRAM.

The card has 16 GB:

```
ComfyUI (models loaded)  13.4 GB
Battlefield 6             7.5 GB
──────────────────────────────
total                    20.9 GB  >  16 GB
```

WDDM pages the excess into system memory (shared GPU memory). Bandwidth drops from hundreds of
GB/s to tens, and a driver timeout while rebuilding pipelines or loading shaders ends as
`DXGI_ERROR_DEVICE_HUNG`.

The timeline matches:

```
21:25:02  ComfyUI starts
21:26:04  Battlefield 6 starts
22:37:07  graphics settings changed in-game
22:37:18  GPU reset (id 153)
22:37:27  second reset
22:37:37  DXGI_ERROR_DEVICE_HUNG, crash dump written
```

Changing graphics settings was the trigger, but the memory pressure was already there.

## Verification

1. Stop ComfyUI (and its watchdog, which kept restarting it)
2. Confirm VRAM usage is under 2 GB
3. Play the training range for 60+ minutes

Result: no more crashes. Same clock cap, same power limits, only the VRAM was freed.

> Caveat: this is a single machine and a correlation, not a controlled experiment. Other systems
> may have other causes. But "cool GPU, clock below the cap, utilization drops to 0" looks like a
> memory/driver-side failure, not a thermal or overclock one.

## What I would check first

```
1. Was the GPU hot at the crash?        -> cooling / power limit
2. Did the clock exceed your cap?       -> the cap is not being applied
3. Did utilization drop to 0 before it? -> driver/VRAM, not heat
4. Who else was holding VRAM?           -> browser, AI tools, recording, wallpaper engine
5. 16 GB card, game wants 7-8 GB        -> leave headroom
6. Restart the game after graphics changes, don't apply them mid-match
```

The easiest one to miss: close the "unrelated" VRAM-heavy app. In my case it was ComfyUI.

## How I logged it

The tool is **GameCrashDiag**, MIT, no ads, no game injection, no telemetry upload:

- 0.5 s sampling, crash report with the last samples, dump analysis, system events, VRAM top list
- optional GPU clock cap and CPU power limit, per game, reverted on exit
- LAN dashboard for a phone
- source and build workflow: https://github.com/zoesion/game-crash-diag

**Notes:**

- unsigned build, SmartScreen may warn
- some AV engines flag the elevated helper heuristically; see the
  [false-positive guide](https://github.com/zoesion/game-crash-diag/blob/main/docs/杀软误报.md)
- you can build it yourself or use the portable build if you prefer

---

## Posting notes

- Use one subreddit per post; ask the mods first where self-promotion is restricted
- Lead with the data, put the tool at the end
- Suggested title: `[Investigation] 17 BF6 sessions, DXGI_ERROR_DEVICE_HUNG, and the real culprit: VRAM`
- Attach: crash report screenshot, VRAM usage screenshot, the 227 min vs 72 min comparison
