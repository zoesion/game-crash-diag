#!/usr/bin/env python
# -*- coding: utf-8 -*-
"""gpu_guard.py — 给视觉/视频流水线用的硬件健康检查。

用法一（每次批量前调一次）：
    from gpu_guard import require_healthy
    require_healthy()          # 有 GPU 报错就抛异常，让整批停下来

用法二（拿全部字段自己判断）：
    from gpu_guard import get_status
    s = get_status()
    if s["gpu_faults_30m"] > 0: ...

用法三（命令行）：
    python gpu_guard.py            # 打印当前状态
    python gpu_guard.py --check    # 有异常时退出码 1
    python gpu_guard.py --wait 120 # 等报错清零，最多 120 秒

依赖：GameCrashDiag6.exe 的 -Status 输出（托盘版开着也能用）。
"""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
import time

EXE = r"D:\Program Files\GameCrashDiag6\GameCrashDiag6.exe"

# 判定阈值
MAX_GPU_TEMP = 80.0        # °C，超过就认为太热
MAX_VRAM_MB = 15000.0      # 留 1.3 GB 余量
EXPECTED_POWER_LIMIT = 150.0


class GpuGuardError(RuntimeError):
    """硬件状态不适合继续跑。"""


def get_status(exe: str = EXE, timeout: float = 15.0) -> dict:
    """调用 -Status，返回解析后的字典。失败抛 GpuGuardError。"""
    try:
        raw = subprocess.check_output(
            [exe, "-Status"],
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=timeout,
        )
    except FileNotFoundError:
        raise GpuGuardError(f"找不到 {exe}")
    except subprocess.TimeoutExpired:
        raise GpuGuardError(f"-Status 超过 {timeout} 秒没有返回")

    line = ""
    for ln in raw.splitlines():
        ln = ln.strip()
        if ln.startswith("{"):
            line = ln
            break
    if not line:
        raise GpuGuardError(f"-Status 没有输出 JSON：{raw[:200]!r}")

    try:
        return json.loads(line)
    except json.JSONDecodeError as exc:
        raise GpuGuardError(f"JSON 解析失败：{exc}；原始内容：{line[:200]!r}")


def problems(s: dict, check_power_limit: bool = True) -> list[str]:
    """把状态里所有异常翻译成人能看懂的句子。"""
    out = []

    faults = int(s.get("gpu_faults_30m", 0))
    if faults > 0:
        out.append(f"显卡驱动报错 {faults} 条（30 分钟内）")

    if s.get("unclean_shutdown_30m", 0):
        out.append("30 分钟内有过非正常关机")

    if s.get("ec_timeouts_30m", 0):
        out.append(f"EC 通信超时 {s['ec_timeouts_30m']} 次（建议 EC 复位）")

    if s.get("critical_battery_30m", 0):
        out.append("30 分钟内出现过临界电量误报")

    temp = float(s.get("gpu_temp_c", 0) or 0)
    if temp >= MAX_GPU_TEMP:
        out.append(f"GPU 温度 {temp:.0f}°C，超过 {MAX_GPU_TEMP:.0f}°C")

    vram = float(s.get("vram_used_mb", 0) or 0)
    if vram >= MAX_VRAM_MB:
        out.append(f"显存 {vram:.0f} MB / {s.get('vram_total_mb', 0):.0f} MB，余量不足")

    if check_power_limit:
        limit = float(s.get("power_limit_w", 0) or 0)
        if limit > 0 and abs(limit - EXPECTED_POWER_LIMIT) > 1:
            out.append(
                f"功耗限制 {limit:.0f}W（应为 {EXPECTED_POWER_LIMIT:.0f}W）"
                "—— 检查 MSI Center 是否切到了游戏模式"
            )

    if not s.get("throttlestop", True):
        out.append("ThrottleStop 没有运行（CPU 功耗墙可能是 200W）")

    if not s.get("monitor_running", True):
        out.append("GameCrashDiag6 监控没在运行")

    return out


def require_healthy(check_power_limit: bool = True, exe: str = EXE) -> dict:
    """有异常就抛 GpuGuardError；没有则返回状态字典。"""
    s = get_status(exe)
    bad = problems(s, check_power_limit=check_power_limit)
    if bad:
        raise GpuGuardError("；".join(bad))
    return s


def wait_until_clean(timeout: float = 180.0, interval: float = 5.0, exe: str = EXE) -> dict:
    """等 GPU 报错清零（比如刚跑完一批，等驱动缓一缓）。"""
    deadline = time.time() + timeout
    last = None
    while time.time() < deadline:
        s = get_status(exe)
        faults = int(s.get("gpu_faults_30m", 0))
        if faults == 0:
            return s
        last = s
        time.sleep(interval)
    raise GpuGuardError(f"等了 {timeout:.0f} 秒，显卡报错仍有 {int(last.get('gpu_faults_30m', 0))} 条")


def format_status(s: dict) -> str:
    """一行摘要，方便打日志。"""
    return (
        f"GPU {s.get('gpu_temp_c', 0):.0f}°C / {s.get('gpu_power_w', 0):.0f}W / "
        f"{s.get('gpu_util_pct', 0):.0f}% | 显存 {s.get('vram_used_mb', 0):.0f}/"
        f"{s.get('vram_total_mb', 0):.0f} MB | 功耗限制 {s.get('power_limit_w', 0):.0f}W | "
        f"报错 {s.get('gpu_faults_30m', 0)} 条"
    )


def _force_utf8() -> None:
    """Windows 控制台默认 cp936，中文会乱码；统一成 UTF-8。"""
    for stream in (sys.stdout, sys.stderr):
        try:
            stream.reconfigure(encoding="utf-8", errors="replace")
        except Exception:
            pass


def main() -> int:
    _force_utf8()
    ap = argparse.ArgumentParser(description="GPU 健康检查（读 GameCrashDiag6.exe -Status）")
    ap.add_argument("--check", action="store_true", help="有异常时退出码 1")
    ap.add_argument("--wait", type=float, default=0, help="等待报错清零，单位秒")
    ap.add_argument("--no-power-limit-check", action="store_true", help="不检查功耗限制")
    ap.add_argument("--json", action="store_true", help="输出原始 JSON")
    args = ap.parse_args()

    try:
        if args.wait > 0:
            s = wait_until_clean(args.wait)
        else:
            s = get_status()
    except GpuGuardError as exc:
        print(f"[gpu_guard] 失败：{exc}", file=sys.stderr)
        return 2

    if args.json:
        print(json.dumps(s, ensure_ascii=False))
    else:
        print(format_status(s))

    bad = problems(s, check_power_limit=not args.no_power_limit_check)
    if bad:
        for line in bad:
            print(f"[gpu_guard] 异常：{line}", file=sys.stderr)
        return 1 if args.check else 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
