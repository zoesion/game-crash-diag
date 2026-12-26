# 游戏崩溃诊断器 · GameCrashDiag

**降频、降功耗、局域网实时监控、崩溃诊断 —— 专治 `DXGI_ERROR_DEVICE_HUNG` 这类 DX 闪退。**

[![Latest release](https://img.shields.io/github/v/release/zoesion/game-crash-diag?label=release)](https://github.com/zoesion/game-crash-diag/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11%20x64-2b7)](https://github.com/zoesion/game-crash-diag/releases/latest)
[![License](https://img.shields.io/github/license/zoesion/game-crash-diag)](LICENSE)
[![Language](https://img.shields.io/badge/UI-11%20languages-56d6b2)](docs/本地化备忘录.md)

![主界面：游戏记录中](docs/main.png)

**[⬇ 下载最新版（Windows 10/11 x64）](https://github.com/zoesion/game-crash-diag/releases/latest)**　·　
[English README](README.en.md)　·　[安全说明](#安全说明--safety)　·　[常见问题](#常见问题--faq)　·　[截图](#截图--screenshots)

> **开源 MIT** · 不注入游戏 · 不读游戏内存 · 不改游戏文件 · 数据只留在本机

## 它做三件事

| | 能力 | 说明 |
|---|---|---|
| **1** | **降频 / 降功耗**（治疗） | 给显卡芯片频率上硬上限；限制 CPU 封装功耗（PL1/PL2 + **1 秒时间窗**）。按游戏生效，退出自动还原 |
| **2** | **局域网实时监控** | 手机/平板浏览器打开 `http://<电脑IP>:9876/`，游戏全屏时不用切窗口就能看温度功耗曲线 |
| **3** | **崩溃诊断** | 每 0.5 秒采样，崩溃后生成报告：现场遥测、系统事件、显卡报错、热阻趋势、可执行建议 |

**实测效果**（同一台机器，战地 6）：

| | 干预前 | 干预后 |
|---|---|---|
| 存活时长 | 20~30 分钟必崩 | **79 分钟 0 崩溃** |
| 显卡报错 | 33 次 `nvlddmkm` id 13 | **0 条** |
| CPU 温度 | 95~100°C | **77~84°C**（同一套 55/75） |

完整排查与数据：[docs/诊断结论-BF6闪退.md](docs/诊断结论-BF6闪退.md)

## 安全说明 · Safety

很多"游戏优化工具"会被杀毒软件盯上，所以这里把边界写清楚：

| 它**做**什么 | 它**不**做什么 |
|---|---|
| 通过 NVIDIA 官方 `nvidia-smi` 给显卡设频率上限 | ❌ 不注入游戏进程、不挂 DLL、不改游戏内存 |
| 借本机已安装的 ThrottleStop 写 CPU 的 PL1/PL2 寄存器（写完立刻关闭它） | ❌ 不修改游戏文件、不碰反作弊 |
| 读取传感器：NVML（NVIDIA 显卡）、LibreHardwareMonitor（核显/非 NVIDIA 显卡）、`GetSystemTimes` / 性能计数器（CPU）、电池（整机功耗校准） | ❌ 不上传任何数据，没有云端账号 |
| 在 `data\` 和 `logs\` 下写本地日志、崩溃报告、采样 CSV | ❌ 不常驻内核模块 |

- **关于 PawnIO**：v8.2 起安装包/便携包内置官方签名的 [PawnIO](https://pawnio.eu/) 安装程序（GPLv2，详情见 `docs\第三方组件.md`）。
  只有当系统不存在 PawnIO 且用户勾选/确认时，才会请求管理员权限静默安装；它只用于读取 CPU 的 DTS 温度。
  系统里已有 PawnIO（例如飞智空间站自带）时自动跳过，不覆盖。

- **提权助手**：只有它需要管理员权限（写 MSR / 调 `nvidia-smi` / 读 EC），主程序以普通权限运行。
- **开源**：客户端 MIT，源码可逐行核对（[LICENSE](LICENSE)）。
- **杀软误报**：程序会"结束 ThrottleStop 进程、写注册表自启、启动提权助手"，这些行为容易被启发式规则误判。
  如果被拦，请把安装目录加入白名单，或用源码自行编译（`构建v7.ps1`）。
- **反作弊**：不读写游戏进程，不与游戏通信；但任何后台工具都可能被厂商保守处理，介意者请先只开监控、不开启限制。

## 推荐值：用得越多越准

装完不会给你一组拍脑袋的数字，而是**用你自己的历史对局推算**。每局结束写一条记录到 `data\profile.csv`：

```
时间, 游戏, GPU上限, PL1, PL2, CPU平均, CPU最高, GPU平均, GPU最高, 报错, 崩溃, 分钟
2026-12-07 02:32,bf6,1700,55,75,81.9,99.0,59.2,62.0,0,0,78.9
```

### GPU 频率上限：存活阶梯

把历史上用过的每个上限分组，统计**局数 / 累计分钟 / 崩溃次数**，取"0 崩溃且累计 ≥30 分钟"的最高一档：

```
1700：5 局 / 320 分钟 / 0 崩   ← 推荐
1800：1 局 / 18 分钟  / 0 崩   （时长不够，不算数）
1900：2 局 / 40 分钟  / 1 崩   （崩过，排除）
  ↓
还会提示：下个可试档位 1750（暂无数据）
```

### CPU 功耗：温度分布

读最近一局的温度分布，而不是单个峰值（尖刺会误判）：平均、95 分位、超过 90°C 的占比。

| 条件 | 建议 |
|---|---|
| 平均 ≥88°C 或 >90°C 占比 ≥25% | 下调一档（-5/-10W） |
| 平均 ≤82°C 且 95 分位 ≤90°C 且 >90°C 占比 ≤5% | 上调一档（+5/+10W） |
| 其它 | 保持 |

### 为什么"用得越多越可靠"

- 每个结论都带**样本量**：`上一局 55/75W：平均 82°C、95 分位 92°C、超 90°C 占 9%（79 分钟）`
- 采样点不足 100 个时直接说"数据不足"，不给数字
- 局数越多、单局越长，"0 崩溃"这个结论越可信；只有 1 局时它会偏保守
- **按游戏分开统计**：战地和 CS2 的负载不同，混在一起会互相污染
- 全部在本机计算，**不上传任何数据**

### 推荐值怎么用

托盘菜单 → 性能与游戏 → CPU 功耗限制 → **推荐值（按游戏统计）**，勾选后应用；GPU 那边同理，弹窗里能看到依据。

---

## 截图 · Screenshots

![主界面：游戏记录中](docs/main.png)

**主界面** —— GPU / CPU 双曲线，崩溃标记、接续分隔线、显卡报错统计（图为 v7.58 实际界面）。 /
**Main window** — live GPU & CPU curves with crash markers, resume lines and GPU fault counts.

![诊断报告](docs/diagnosis.png)

**诊断报告** —— 崩溃前 40 条遥测、前后 10 分钟系统事件、热阻估算、按优先级排列的建议。 /
**Crash report** — last 40 telemetry rows, the surrounding event log, thermal resistance and ranked advice.

![关于](docs/about.png)

**关于** —— 版本、数据目录、开源组件说明。 /
**About** — version, data folder and third-party notices.

## English

A Windows 10/11 tool for people whose games die with `DXGI_ERROR_DEVICE_HUNG` (`0x887A0006` / `0x887A0005`).

- **Fix, not just watch** — cap the GPU clock through an elevated `nvidia-smi` helper and limit CPU package power by
  writing MSR 0x610 (PL1/PL2 plus a **1-second time window**, which is what makes the limit actually bite).
  Both are applied per game and reverted when you quit.
- **LAN dashboard** — read-only page at `http://<pc-ip>:9876/` (plus `/api` and `/widget.js`) so you can watch
  temperatures on a phone while the game stays fullscreen.
- **Crash forensics** — 0.5-second sampling, then a report with the last samples, system events, GPU fault counts,
  thermal resistance and concrete suggestions.
- **Crash dump analysis** — reads `.mdmp`, names the exception and the module that raised it (no stack walking: no symbols).
- **Mitigation ladder** — after a driver hang the app offers the next step down (GPU clock/power, CPU PL) and applies it
  only when you accept.
- **Open source (MIT)** — the client is MIT; a future cloud service would stay closed (open core). The name and logo are
  reserved.
- **System power** — CPU and GPU are measured; the rest is auto-calibrated from battery discharge, and the figure is
  labelled measured / calibrated / estimated (plus charge watts) so it is never mistaken for a wall-meter reading.

![English main window](docs/main.en.png)

*English UI: same window with the language set to English.*

**Recommendations are computed from your own sessions, not hard-coded.** Each finished session appends one row to
`data\profile.csv` (cap, PL1/PL2, temperatures, faults, crash flag, minutes). The GPU suggestion is a survival ladder -
the highest cap whose sessions never crashed and ran at least 30 minutes in total - and it names the next untested step.
The CPU suggestion reads the latest session's temperature distribution (average, 95th percentile, share above 90 C) and
moves one step up, holds, or moves one step down. Everything shows its sample count, refuses to guess below 100 samples,
is counted per game, and never leaves the machine.

On one MSI GE76 (i9-12900HK + RTX 3080 Ti Laptop) this combination changed "crashes within 20-30 minutes" into
"79 minutes, zero GPU faults, 77-84 °C". Numbers and the full investigation:
[docs/诊断结论-BF6闪退.md](docs/诊断结论-BF6闪退.md).

---

## 为什么做这个

战地6 的 DX 崩溃（`0x887A0006` / `0x887A0005`）最恶心的地方在于：崩完什么都没留下。
系统事件日志只说"驱动出错了"，游戏只给你一个弹窗，**崩溃前那一刻的功耗、频率、温度全部丢失**。

这个工具做的就是补上这段空白：

1. 每 0.5 秒采一次 GPU + CPU 状态，落盘成 CSV
2. 游戏进程消失时，自动判定是崩溃还是正常退出
3. 崩溃则生成报告：崩溃前 40 条遥测 + 前后 10 分钟系统事件 + 应用错误 + 系统配置

---

## 不止看温度：三个开关把 DX 崩溃压下去

很多人以为这只是个温度监控 —— 其实 v7 的重点是**能动手改**。下面是本机（i9-12900HK + RTX 3080 Ti Laptop）
实测出来的组合，把"20~30 分钟必崩"变成"连续 79 分钟 0 报错"：

| 开关 | 做法 | 实测效果 |
|---|---|---|
| **GPU 频率上限** | 提权助手执行 `nvidia-smi -lgc`，游戏结束自动解除 | 削掉菜单/加载阶段 1900+ MHz 的尖峰 |
| **CPU 功耗限制** | 写 MSR 0x610（PL1/PL2 + **1 秒时间窗**） | 同一套 55/75：70W/94°C → **54.5W/77°C** |
| **帧率上限 + DLSS** | 游戏内设置 | GPU 从"贴着 150W 功耗墙"变成 115 帧 / 8.7ms |

为什么"只改功率"没用：主板原厂时间窗约 27 秒，55W 的限制要等半分钟才开始压，实战里一直贴着 75W 跑。
把时间窗改成 1 秒，限制才真正生效。

完整的排查过程、排除项和数据见：[docs/诊断结论-BF6闪退.md](docs/诊断结论-BF6闪退.md)

---

## 网页实时监控（局域网）

游戏全屏时切窗口看数据很烦，所以内置了一个只读网页：

```
手机/平板浏览器打开：  http://<电脑IP>:9876/
JSON 接口：            http://<电脑IP>:9876/api
可嵌入的挂件：          http://<电脑IP>:9876/widget.js
```

- 端口、开关、是否只允许本机访问：托盘菜单 → 查看 → 监控页面设置
- 页面每 0.5 秒刷新一次，显示 CPU/GPU 温度、功耗、频率、占用、显卡报错数、本局时长
- 只读，不接受任何写操作；不需要登录，建议只在家庭局域网内开启

![手机端竖屏](docs/web.png)

![横屏 / 平板布局](docs/web-landscape.png)

*手机浏览器打开 `http://<电脑IP>:9876/`：温度、功耗、整机功率、最近 20 秒曲线（每 0.5 秒刷新）和最近 5 次崩溃。*
*Phone view: temperatures, power, the last 20 s trend (refreshed every 0.5 s) and the five most recent crashes.*

---

## 整机功耗：会自动校准

笔记本没有"电源输入功率"传感器，所以整机功耗是拼出来的，但**尽量用实测**：

```
整机 ≈ CPU 封装（MSR 实测）+ GPU（NVML 实测）+ 其它（自动校准）+ 充电（WMI 实测）
```

**"其它"怎么来**：用电池时，程序把 `电池放电功率 − CPU − GPU` 当作屏幕/内存/硬盘/风扇的开销，取最近 20 个样本的中位数，写进 `data\power-cal.ini`。全程自动，不需要点任何按钮 —— 你只要正常拔电用过一次。

| 状态 | 什么时候出现 | 含义 |
|---|---|---|
| **实测** | 电池模式且读数合理 | 直接读放电功率 |
| **已校准** | 插电，且已学过 | CPU + GPU + 学到的开销 + 充电 |
| **估算** | 还没在电池下用过 | 开销按默认 20W |

- 界面显示如 `整机 ≈ 93W（已校准）+充电 14W`，网页与 `/api` 同步给出 `sys_power_source`
- 校准进度可见：`（实测 · 校准中 3/5）`，接口带 `sys_power_cal_samples`
- **台式机**没有电池，永远停在"估算"；可在 `data\power.ini` 写 `overhead_w=30` 手动指定
- 和插座功率计对比时记住：我们测的是直流侧，墙上读数会高 9~14%（适配器损耗）

---

## 特性

| 能力 | 说明 |
|---|---|
| **GPU 实时监控** | 温度 / 功耗 / 核心频率 / 占用率 / 显存 / 降频原因 |
| **CPU 实时监控** | 温度 / 实际频率 / 占用率 / 活跃核心数 |
| **双走势图** | 上图 GPU（青=温度 蓝=功耗），下图 CPU（青=温度 紫=频率），带颜色图例与最高/最低 |
| **6 小时缓存** | 每张图保留 43,200 个采样点（500ms 采样 ≈ 6 小时），默认显示最近 10 分钟，可拖动回看 |
| **鼠标悬停读数** | 鼠标移到曲线图上出现红色竖线，提示框显示该点的数值与时刻 |
| **自动记录** | 检测到**任意全屏游戏**自动开始（不需要游戏名单），退出自动结算 |
| **日志分流** | 游戏时写 `logs\<游戏名>\`，不打游戏时写 `logs\system\`，互不污染 |
| **崩溃取证** | 自动区分「崩溃」和「正常退出」，只对真崩溃告警 |
| **崩溃转储解析** | 读取 `.mdmp`，指出异常代码、出错模块和偏移，并关联错误码说明 |
| **GPU 降频** | 提权助手写 `nvidia-smi -lgc`，按游戏生效，退出自动解除 |
| **CPU 降功耗** | 写 MSR 0x610（PL1/PL2 + 1 秒时间窗），按游戏生效 |
| **推荐值** | 按本机历史对局推算：GPU 取"0 崩溃的最高档"，CPU 按温度分布建议；样本越多越准 |
| **网页监控** | 局域网 9876 端口（固定端口，被占用时自动顺延并在空闲后切回），手机浏览器看实时曲线（只读） |
| **热阻趋势** | 每局报告附带 `°C/W`，保养前后可对比散热是否退化 |
| **散热体检** | 工具菜单一键跑 60 秒负载，测出热阻并给"正常 / 偏弱 / 明显变差" |
| **整机功耗** | 显示"整机 ≈ xxW"：CPU 与 GPU 为实测，其余用电池放电自动校准；分「实测 / 已校准 / 估算」三态，充电时另计 |
| **低占用** | 窗口最小化到托盘时停止重绘（实测约 2% 单核） |
| **核显模式** | 无 NVIDIA 时自动检测 Intel/AMD 核显，经 LibreHardwareMonitor 读温度/占用/显存；事件查 igfx/amdkmdag |
| **进阶脚本** | 取证包收集、minidump 解析、功耗墙调节、系统修复 |

---

## 环境要求

- Windows 10 / 11
- v7 是编译好的 exe，**不需要安装任何运行库**（PowerShell 5.1 只有 v5 脚本版才需要）
- **NVIDIA 显卡**获完整数据与锁频；只有 Intel / AMD 核显时走核显模式（监控和报告可用，不支持锁频）

---

## 安装

### 方式一：安装程序（推荐）

1. 从 [Releases](https://github.com/zoesion/game-crash-diag/releases) 下载 `GameCrashDiag-v8.2.4-setup.exe`
2. 运行安装程序（会请求管理员权限：用于可选的 PawnIO 和开放网页端口 9876/9877）
3. 安装器默认勾选「安装 PawnIO（更准确的 CPU 温度，需要管理员权限）」；系统已有 PawnIO（如飞智自带）会跳过
4. 安装器会自动添加 Windows 防火墙入站规则，允许 TCP 9876/9877，并清掉之前“阻止”留下的规则
5. 默认安装到当前用户目录，可自行改路径；安装器会创建快捷方式，并可选开机自启

卸载可以在「设置 → 应用」里完成，或运行安装目录的 `uninstall7.ps1`。

### 方式二：便携版

下载 `GameCrashDiag-v8.2.4-portable.zip`，解压到可写目录（不要放 Program Files），
双击 `GameCrashDiag.exe`。便携版不写注册表、不建计划任务；CPU 温度用的 PawnIO 可在
「设置 → CPU 温度不准确？（安装 PawnIO）…」里安装。

**手机/局域网访问网页**：便携版不会自动改防火墙，首次使用请右键「以管理员身份运行」
解压目录里的 `open-web-ports.cmd`（或 `open-web-ports.ps1`），开放 TCP 9876/9877。
如果之前 Windows 弹窗时点过“阻止”，这个脚本会清掉阻止规则再重建允许规则。

### 关于「未知发布者 / 没有数字签名」提示

安装包和主程序目前**没有代码签名**（个人项目），从未知来源下载时 Windows SmartScreen 会提示。
右键文件 → 属性 → 勾「解除锁定」后再运行，或在提示框点「更多信息 → 仍要运行」。
校验值见 Release 说明与 `SHA256SUMS.txt`；被误报的处理见 [docs/杀软误报.md](docs/杀软误报.md)。

---

## 使用

双击桌面上的 **游戏崩溃诊断器**，然后该干嘛干嘛：

- **打游戏时** → 自动切到 `logs\<游戏名>\`（如 `logs\bf6\`），记录对局数据
- **不打游戏时** → 自动记录到 `logs\system\`，当普通电脑监控用
- **游戏崩溃** → 弹出结论卡片，报告写入 `reports\crash-*.txt`
- **正常退出** → 静默生成 `reports\session-*.txt`，不打扰

窗口可以最小化，也可以放副屏。

---

## 界面说明

**八个卡片**：上排 GPU（温度/功耗/核心频率/占用），下排 CPU（温度/频率/占用/活跃核心）。

颜色阈值：

| 指标 | 黄色 | 红色 |
|---|---|---|
| GPU 温度 | ≥ 75°C | ≥ 85°C |
| CPU 温度 | ≥ 85°C | ≥ 95°C |
| CPU 占用 | ≥ 70% | ≥ 90% |

**两张曲线图**的颜色含义直接标在左上角图例里，不用记。

### 曲线上的竖线标记

会话之间、崩溃时会在曲线上画一条竖线，一眼看出"这里出过事"：

| 线 | 颜色 | 含义 |
|---|---|---|
| **崩溃** | 红色实线 | 游戏异常退出，已生成崩溃报告 |
| **宕机** | 橙色实线 | 上次会话异常结束（死机 / 蓝屏 / 断电），下次启动时自动识别 |
| **中断** | 灰色虚线 | 监控中断后又接上（正常关闭、重启电脑等），旁边标注间隔时长 |

同一次会话里崩溃多次，就会看到多条红线；死机之后重新开机会看到橙线。

### 想看更早的数据

内存里常驻最近 **6 小时**，重启后也接得回来。想再往前看：

- **把图往左拖到底**，程序会自动从 `logs\` 里再读 6 小时拼到左边（可以一直往前，上限 24 小时）
- 或者菜单 ☰ → 「载入更早的记录」

拼进来的是历史 CSV 里的真实数据，曲线、图例、悬停读数都会照常工作。

**鼠标移到图上**（任一曲线图）会出现一条**红色竖线**对准鼠标位置，提示框显示该点的读数与时刻：

```
温度 61.9°C   功耗 128W   21:34:06
```

### 指标含义

**性能档（P-State）** —— NVIDIA 的 GPU 性能状态：

| 显示 | 含义 |
|---|---|
| `P0 满速` | 最高性能档，核心全速运行（打游戏时应该一直是这个） |
| `P2` / `P3 降频` | 驱动主动降频（功耗墙、温度墙或驱动策略） |
| `P8 待机` | 空闲档，核心降到最低 |

如果游戏中**不是 P0**，说明驱动已经在限制性能了，要查降频原因。

**降频（Throttle）** —— 当前是否在限制频率：

| 显示 | 含义 |
|---|---|
| `正常` | 没有触发任何限制 |
| `功耗墙` | 撞到 TGP 上限，笔记本游戏时**正常现象** |
| `温度墙` | 温度过高，需要检查散热 |
| `硬件降频` | GPU 已超出安全范围，离崩溃不远了 |

**活跃核心** —— 单核占用率超过 20% 才计为"活跃"，格式 `活跃数/总线程数`。
比如 `5/20` 表示 20 个线程里只有 5 个在真正干活（游戏通常吃不满所有线程）。

**底部信息行**：显存占用 / 内存占用 / GPU 降频原因 / 电源状态。

---

## 数据在哪

```
GameCrashDiag\
├─ logs\
│  ├─ bf6\       游戏对局遥测（bf6-*.csv）
│  └─ system\    日常监控（sys-*.csv）
├─ reports\      崩溃报告 crash-*.txt / 对局记录 session-*.txt
├─ backup\       注册表与超频配置备份
└─ data\history\ 曲线持久化（samples.csv 最近 6 小时 + markers.csv 事件标记）
```

### CSV 字段

表头是中文的，Excel / WPS 直接打开即可：

```
时间, GPU温度(°C), GPU功耗(W), GPU核心频率(MHz), GPU显存频率(MHz),
GPU占用(%), 显存占用(%), 显存已用(MB), 电源状态, 降频原因码,
功耗墙, 硬件降频, 温度墙, 降频说明,
CPU温度(°C), CPU频率(MHz), CPU占用(%), 活跃核心数, 总核心数, 内存占用(%)
```

第一列只写 `时:分:秒`，**日期在文件名里**（`bf6-20261124-031648.csv` 就是 2026-11-24 03:16:48 开始的那一局）。
这样 Excel/WPS 不会因为日期太长把列撑成 `####`。

---

## 崩溃后怎么分析

1. 打开 `reports\crash-*.txt`
2. 看**崩溃前最后 40 条遥测**：功耗有没有突然拉满？频率有没有断崖？温度是否异常？
3. 看**系统事件**里有没有 `nvlddmkm` 的 Event 13 / 153
4. 有 BF6 自己的转储的话，用 `tools\analyze-dump.ps1` 解析：

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\analyze-dump.ps1 `
  -DumpPath "$env:USERPROFILE\Documents\Battlefield 6\CrashDumps\xxx.mdmp" -ShowModules
```

会输出异常代码、出错地址所属模块、以及崩溃时进程里加载了哪些模块（能看出有没有 DLSS、叠加层注入）。

### 判读速查

| 现象 | 含义 |
|---|---|
| 数据一切正常，然后突然没了 | 电压/频率不稳或驱动缺陷，不是散热问题 |
| 崩溃前温度冲到 85°C+ | 散热导致，查硅脂/风扇/积灰 |
| 崩溃前频率掉到 1000MHz 以下 | 硬件降频，供电或温度撑不住 |
| `nvlddmkm` Event 13 `Graphics SM Global Exception` | GPU 流处理器执行出错，硬件级，重点查超频和驱动 |

---

## 进阶脚本（tools\）

| 脚本 | 用途 |
|---|---|
| `collect-forensics.ps1` | 一键抓取证包（事件日志 + WER + 配置 + 转储索引），3 秒出 zip |
| `analyze-dump.ps1` | 不依赖 WinDbg 解析 minidump，提取异常码和模块表 |
| `apply-fixes.ps1` | 关 HAGS、放宽 TDR、重置超频（需 UAC，自动备份） |
| `power-cap.ps1` | 调整 GPU 功耗墙，削平功耗尖峰 |
| `gpu-watch.ps1` / `crash-watch.ps1` | 无界面版的后台记录 / 崩溃抓取 |

> `apply-fixes.ps1` 会改注册表，跑之前自动备份到 `backup\<时间>\`，
> 还原就是 `reg import` 那个 .reg 文件。

---

## 游戏兼容性

**不限于战地6**，任何全屏运行的游戏都能自动识别并记录。

### 怎么判断"正在运行游戏"

用两个通用信号，**不需要游戏名称库**：

1. **全屏窗口** —— 主窗口尺寸 ≥ 屏幕的 88%
2. **排除名单** —— 叠加层（NVIDIA Overlay / Steam / Razer / RTSS）、系统组件、浏览器、终端等一律排除

多个候选时，取**内存占用最大**的那个（游戏动辄几个 GB，叠加层只有几十 MB）。

### 日志按游戏分目录

```
logs\
├─ system\              没有游戏时的电脑监控
├─ Cyberpunk2077\       游戏运行时的记录（文件名用游戏名做前缀）
└─ bf6\                 同上
```

报告标题也会带游戏名，例如「Cyberpunk2077 运行记录（正常退出）」。

### 已知限制

- **无边框窗口化但没铺满屏幕**的游戏识别不到（只占了 80% 屏幕就不达标）
- 带反作弊的游戏进程可能读不到 exe 路径，此时靠"内存占比 + 排除名单"兜底
- 启动器（Steam / EA App）本身不算游戏


### 温度怎么判断（基线对比）

散热好坏不能只看绝对温度，要看**空闲 → 游戏**的涨幅。诊断报告会分别统计
`logs\system\`（空闲）和 `logs\<游戏名>\`（游戏内），算出温升再判断：

| 基线 | 结论 |
|---|---|
| 空闲 CPU ≥ 68°C | 散热本身有问题：清灰、换硅脂、查风道 |
| 空闲正常，游戏峰值 ≥ 95°C 或温升 ≥ 45°C | 散热余量不足：限帧、降画质、垫高机身 |
| 两项都正常 | 散热没问题，不用折腾 |

参考值：CPU 空闲 40~60、游戏内均值 80~88、峰值 <93；GPU 空闲 35~50、游戏内 65~80。

### DirectX 完整性检查与自动修复

诊断会检查 12 个关键组件：

| 核心组件 | 扩展库 |
|---|---|
| d3d12 / d3d12core / d3d11 / d3d10_1 / d3d9 / dxgi / d3dcompiler_47 / XInput1_4 / xaudio2_9 | d3dx9_43 / d3dx10_43 / d3dx11_43 |

缺任何一项，诊断窗口里的**「修复 DirectX」**按钮会：

1. 缺 DX9/10/11 扩展库 → 下载微软官方 DirectX 运行库（约 300KB）静默安装
2. 缺核心 DLL → 调用 `DISM /Online /Cleanup-Image /RestoreHealth` 修复系统映像
3. 修完自动复查，告诉你还差什么

两者都需要管理员权限（会弹 UAC）。不动系统文件以外的东西。

### 错误代码库与解读

诊断报告里有【错误代码解读】一段，会自动从事件日志和崩溃报告里捞出错误码，
再到本地代码库 `data\error-codes.txt` 里查解释：

```
【nvlddmkm-13】NVIDIA 驱动：图形处理器全局异常
    含义：GPU 内部计算单元报错（多次 Warp 错误）
    常见原因：核心频率不稳、显存过热、硬件老化
    建议：关超频；降核心频率/功耗墙；改善散热
```

**内置 25 条常见代码**，覆盖三类：

| 类型 | 例子 |
|---|---|
| DXGI / DirectX | `0x887A0006` DEVICE_HUNG、`0x887A0005` DEVICE_REMOVED、`0x887A0020` DRIVER_INTERNAL_ERROR |
| Windows 异常 / 蓝屏 | `0xC0000005` 访问违例、`0x116` VIDEO_TDR_FAILURE、`0x124` WHEA、`0x101` CLOCK_WATCHDOG |
| 驱动与硬件事件 | nvlddmkm 13/14/153/4101、LiveKernelEvent 141/117、Kernel-Power 41 |

**扩充很简单**：往 `data\error-codes.txt` 追加一行 `代码|名称|含义|原因|建议` 即可，
不用改代码、不用重打包，下次诊断立刻生效。

遇到库里没有的代码，报告会列出来并提示补进去。
## 显卡兼容性

v8.2 会先检测显卡模式：**有 NVIDIA 独显**走 NVML / `nvidia-smi`；**只有 Intel / AMD 核显**时走
LibreHardwareMonitor（核显模式）。两种模式都能监控、记录、生成崩溃报告，但锁频/功耗限制只支持 NVIDIA。

| 硬件 | 状态 | 能读到的数据 |
|---|---|---|
| **NVIDIA 独显** | ✅ 完整 | 温度、功耗、核心/显存频率、占用、显存、降频原因、性能档 P 值；支持锁频 |
| **Intel / AMD 核显（无 NVIDIA）** | ✅ 核显模式 | 占用、显存、可用时温度/频率；数据取决于驱动和 LHM（例如较老的 Intel HD 4400 没有 GPU 温度传感器）；**不支持锁频/功耗限制** |
| **NVIDIA 独显 + 核显（双显卡）** | ✅ 完整 | 按 NVIDIA 模式工作，其他功能不受影响 |
| **Intel CPU** | ✅ | 封装温度、频率、占用、活跃核心（DTS 需要 PawnIO） |
| **AMD CPU** | ⚠️ 视平台 | 通过 LHM / PawnIO 读取；未在 AMD 机器上完整验证 |

### 怎么做到的

```
NVIDIA 独显 → NVML / nvidia-smi（完整数据，支持锁频）
无 NVIDIA    → LibreHardwareMonitor（核显模式；读取温度/占用/频率/显存）
```

NVIDIA 显卡报错事件查 `nvlddmkm`；核显模式查 `igfx`（Intel）或 `amdkmdag`（AMD）。
安装包内置的传感器库在 `thirdparty\lhm\`（LibreHardwareMonitor 0.9.5，MPL-2.0）。

### 回退顺序

```
1. NVIDIA 显卡 → NVML / nvidia-smi（完整数据）
2. 只有核显   → LibreHardwareMonitor（核显模式）
3. 库加载失败 → ACPI/性能计数器兜底，数据会变少
```

### CPU 温度

- 装有 PawnIO 且 LHM 可用：读 **CPU Package DTS**（真实封装温度）
- 没装 PawnIO 时回退 **ACPI 热区**（很多笔记本会恒定显示 95~97°C，只能当参考）
- 安装器会在缺失时自动安装随包的官方 PawnIO；便携版可在设置里一键安装
- 两者都拿不到时显示 `--`，不影响其它功能

### 关于「零依赖」

- 不需要装 .NET 运行时（Windows 10/11 自带 4.x）
- 不需要装 Python / Node
- CPU 温度所需的 PawnIO 由安装器/设置一键安装（官方签名安装程序，GPLv2）；已有则不重复安装
- 传感器库随程序分发，不联网下载

程序本身是 **纯 C# 编译的单个 exe**：界面、图表、传感器读取都在同一个进程里，不再需要 PowerShell 宿主，启动更快、内存更省。旧版 v5 的 PowerShell 脚本仍保留在仓库里。

### 崩溃诊断不受显卡品牌影响

以下功能在所有机器上**完全一样**：

- 崩溃判定（异常退出 + 事件日志 + 崩溃转储）
- 25 条错误码解读（DXGI / 蓝屏 / 驱动事件）
- 结论卡片、崩溃前曲线快照
- 温度基线对比
- DirectX 组件检查与修复
- 中英双语、开机自启、重启接续

### 第三方组件

| 组件 | 版本 | 许可 | 用途 |
|---|---|---|---|
| `LibreHardwareMonitorLib.dll` | 0.9.5 | MPL-2.0 | 读取 CPU 传感器，以及核显模式的 GPU 传感器 |
| `HidSharp.dll` 等 LHM 依赖 | 随 LHM | Apache-2.0 / MIT 等 | LHM 的运行时依赖（见 `thirdparty\lhm\`） |
| `PawnIO_setup.exe`（官方签名安装程序） | 2.2.0 | GPL-2.0-or-later | 读取 CPU MSR / DTS 温度的内核驱动安装器 |

许可证全文见 `thirdparty\lhm\LICENSE.txt` 与 `thirdparty\pawnio\COPYING`；第三方说明见 [docs/第三方组件.md](docs/第三方组件.md)。

---



## 技术路线

v5 是 PowerShell + WinForms 实现；v6 起用 C# 重写，仍然**零依赖**（不要求用户安装运行库）。

| 目标 | 现状 |
|---|---|
| 支持 AMD 显卡传感器 | v5.97 已支持（ADL 接口） |
| 内存占用降到 60 MB 以内 | v6 已完成（约 40 MB） |
| 启动更快（编译为单 exe） | v6 已完成（约 0.3 秒） |
| 可签名分发 | 待办（需要代码签名证书） |
| 真实 CPU 温度 | v7.11 完成（DTS，替代 ACPI） |
| 不止诊断，还能调优 | v7.04 ~ v7.40 逐步完成（锁频 / 功耗限制 / 推荐值） |

v8 的方向是"混合 AI"：本地规则与统计兜底，云端大模型接自建服务，架构待定。

### 进程结构 / Process layout

一个 `GameCrashDiag.exe`，按启动参数分成三种角色：

| 进程 | 启动参数 | 权限 | 职责 |
|---|---|---|---|
| 主程序 | `-Tray` | 普通用户 | 界面、写 CSV、生成报告、网页服务 |
| **NVML 采样子进程** | `-NvmlServer <文件>` | 普通用户 | 每 0.5 秒读 GPU 温度/功耗/频率，写 `data\nvml-sample.txt` |
| **GPU 助手** | `-GpuHelper`（计划任务） | 管理员 | 执行 `nvidia-smi -lgc/-pl`、写 MSR 0x610 |

```
主程序 (-Tray)
  ├─ NVML 子进程 (-NvmlServer)   ← 只读显卡传感器
  └─ GPU 助手（按需，提权）      ← 只在你同意降频/限功耗时启动
```

**为什么把 NVML 调用拆到子进程：** 驱动状态不好时，`nvml.dll` 可能访问违规（`c0000005`）或卡死不返回，这种原生崩溃 `try/catch` 挡不住。放进子进程后，最坏结果是子进程死掉；主程序发现采样文件超过 12 秒没更新就重新拉起它，**界面、CSV、报告都不中断**。

**提权助手同理：** 它只在需要改频率/功耗时启动一次，执行完就退出，不常驻。

*One exe, three roles: the tray app, a non-elevated child process that is the only thing calling into NVML (so a driver crash kills the child, not the recorder), and an elevated helper that runs only when you accept a clock/power change.*

## 更新日志

只记录**功能层面的里程碑**。日常小修在 git 历史和对应 Release 说明里，不单独列。

### v8.2.4（2026-12-27）去掉产品名里的 7，迁移旧版数据
【变更】
- 程序名/进程名：`GameCrashDiag7.exe` → `GameCrashDiag.exe`
- 默认安装目录：`...\Programs\GameCrashDiag`；快捷方式/计划任务/Run 项/防火墙规则/卸载项一并改名
- 安装器自动发现旧的 `GameCrashDiag7` 安装目录（默认路径、注册表卸载项、正在运行的旧进程），迁移 `data` / `logs` / `reports` 后移除旧目录和旧任务
- 保留旧 7 的名字只用于迁移/卸载清理；数据不丢
【修复】
- 继续包含 v8.2.3 的开机自启修复（看门狗按主程序互斥体判断）
【下载】
- `GameCrashDiag-v8.2.4-setup.exe`
- `GameCrashDiag-v8.2.4-portable.zip`

### v8.2.3（2026-12-27）修复开机/崩溃后主程序不自启
【修复】
- 看护任务（`-EnsureTray`）改为用主程序互斥体判断是否已有主程序；以前按进程名判断，会把提权助手（`-GpuHelper`）和 NVML 子进程（`-NvmlServer`）误当成主程序
- 开机顺序：提权助手先起来时，看护任务会认为“程序在跑”而跳过，导致主程序永远不启动；修复后看护任务仍会拉起主程序
- 主程序启动后会重新写回缺失的 Run 自启项（`StartupGuard.Ensure`）
- 解决“开机后只有提权助手、没有托盘主程序”和“主程序崩溃后看护任务不再拉起”的问题
【实测】
- Windows 10/11 机器实测：只保留 `-GpuHelper` 进程、删除 Run 项后手动运行看护任务，修复版能启动主程序并恢复自启项

### v8.2.2（2026-12-24）核显网页显示修正
【修复】
- 网页新增「显卡型号」和「GPU 占用」行；核显模式下温度/功耗/频率不可用时显示 `--`，不再显示 0
- 核显网页标注：`核显模式：该驱动不提供 GPU 温度/功耗/频率；显存与占用仍可用。`
- 实测 Intel HD 4400 在 WebGL 负载下 GPU 占用可到 14%，显存 60→102MB；温度/功耗/频率确实无传感器
- 网页 API 继续输出 `gpu_mode=igpu`、`gpu_name`、`gpu_util_pct`、`vram_*`

### v8.2.1（2026-12-24）局域网网页端口自动放行
【修复】
- 安装版自动在 Windows 防火墙放行 TCP 9876/9877（所有网络配置），并清理本程序之前被“阻止”的自动规则
- 安装包/便携版附带 `open-web-ports.ps1` / `open-web-ports.cmd`，便携版可一键以管理员运行
- 安装向导改为请求管理员权限，避免安装 PawnIO/防火墙时多次弹 UAC（主程序仍以普通权限运行）
- 解决 Windows 网络配置为“公用网络”且之前点过“阻止”时，手机打不开 `http://<IP>:9876/` 的问题
【实测】
- Windows 10 主机（网络配置 Public，存在 Windows 自动生成的 Query User 阻止规则）运行脚本后，从另一台内网电脑访问 `:9876/health` 返回 200
- 测试后防火墙规则：`GameCrashDiag-Web (9876-9877)` 入站 Allow TCP，Profile Any

### v8.2.0（2026-12-24）v8 系列首个正式版
【功能】
- 智能分析：证据评分（0–100）、崩溃率 95% 置信区间、下一步建议、崩溃 vs 无崩溃对照；只采用参数完整的对局
- 温度统计升级：GPU/CPU p95、p99、≥90/95°C 秒数写入 `profile.csv`（schema v4）
- 游戏开始/结束/崩溃标记线（`→ bf6`、`← bf6`、`← bf6 崩溃`）
- 显卡模式自动判断：NVIDIA 走 NVML；只有 Intel/AMD 核显时进入核显模式（LHM + igfx/amdkmdag 事件）
- 维护模式：暂停监控并释放 PawnIO，更新飞智/显卡驱动前使用
- 安装包/便携包内置官方 PawnIO 2.2.0 安装程序（GPLv2），缺失时可由安装器或设置一键安装
- CPU 推荐值会自动并入生效名单并启用；修复打开设置后名单变空、保存成全游戏生效
- 网页看门狗修复：不再因自己占着 9876 而顺延到 9877；探活失败需连续两次；固定端口空闲后自动切回
- 安装器修复：正确运行 `install7.ps1`、默认目录 GameCrashDiag、数据只带错误码表

【修复】
- 安装器现在会创建 `GameCrashDiag-GpuHelper` 提权计划任务（此前只有 Watchdog；新装机/便携版会导致 CPU 温度一直停在 ACPI）
- 核显模式的 `/api`、`-Status` 和网页现在读取 `gpu-lhm-sample.txt`，输出 `sample_source=igpu`、显卡名/显存；
  GPU 模式写入 `gpu_mode`，不再尝试启动 NVML 子进程
- 安装器只有在 PawnIO 服务已在运行时才跳过；已存在但未运行（未加载/待删除）时执行官方安装器修复
- `cpu_temp_source` 只在 CPU 温度值有效时标为 DTS；避免驱动异常时误报 DTS
- 更新器正确比较预发布版本：`alpha1 < alpha2 < ... < beta1 < rc1 < 正式版`
- 核显模式标题「GPU · 核显（LHM 读取）」；核显模式跳过启动时的 `rgc` 清锁
【实测】
- Windows 10 19045 / i3-4170 / Intel HD Graphics 4400（仅核显）：检测为 iGPU，不启动 NVML 子进程，GPU 显存/占用可读
- 未装 PawnIO：CPU 温度为 ACPI（约 30°C，不准）；安装随包 PawnIO 2.2.0 后为 DTS（约 45–48°C，功耗 7W 级）
- 老 Intel HD 4400 的 LHM 不提供 GPU 温度传感器，界面显示 `--`（显存/占用仍可用）；这是驱动/传感器限制
- 通过安装脚本验证了提权任务、PawnIO 检测/修复、自动启动；UAC 弹窗路径仍需在无 PawnIO 的全新实机/虚拟机上确认
- 完整记录：[docs/测试记录-Win10-核显.md](docs/测试记录-Win10-核显.md)

【其它】
- 9 种界面语言同步；机器可读字段（CSV 表头等）保持英文


### v7.94.5（2026-12-11）支持栏细节与可恢复的隐藏
- 支持栏加分隔线、加高、文本上移；9 种语言的措辞统一改成更礼貌的说法
- 「隐藏」后可以从 设置 → 显示支持栏 重新打开（修复隐藏后无法恢复）
- 版本/数据目录、ThrottleStop 状态、采样源三行整体上移，距分隔线 1px

### v7.94.4（2026-12-11）设置菜单里的支持栏开关
- 菜单 → 设置 → ☑ 显示支持栏（默认勾选）
- 取消勾选即隐藏，重新勾选立刻恢复，不需要改 ini

### v7.94.2（2026-12-11）支持栏位置与对齐微调
- 支持栏改为透明背景 + 内缩 8px，不再是贴边的一条深色带
- 版本/数据目录、ThrottleStop 状态、采样源三行统一到同一排，间距一致

### v7.94.0（2026-12-11）底部支持栏（点击捐赠 / 可换成自己的网站）
- 主窗口底部 18px 窄栏：点击整句弹赞赏码，旁边有「捐赠 / 项目主页 / 隐藏」
- 不做第三方广告、不弹窗、不自动跳转；「隐藏」写入 `data\ui.ini` 后不再出现
- `data\ui.ini` 支持 `support_action=url` + `support_url=...` 改成跳自己的网站，`support_text=` 改文案

### v7.93.1（2026-12-11）CPU 推荐值只弹一次
- 应用按游戏推荐值不再单独弹窗，信息合并到点「确定」时的同一条提示

### v7.93.0（2026-12-10）网页横屏布局
- 宽度 ≥760px 自动两栏：左边指标卡，右边曲线和崩溃列表
- 手机横屏且高度 ≤540px 时压缩行高与曲线高度，一屏看全

### v7.92.0（2026-12-10）自启自愈 + 设置读回 + 崩溃聚类 + 网页增强
- 启动时自动补写注册表自启项，「关于」显示自启与看护任务状态
- 报告新增 PL 读回（MSR 0x610）与 GPU 上限验证（实测峰值对照）
- 崩溃签名聚类：同游戏+同异常码+同模块+同 4KB 偏移，报告写「同类第 N 次」
- 网页曲线窗口可切换 20 秒 / 2 分钟，崩溃列表可点开看完整报告
- 无游戏时采样降到 2 秒，进游戏恢复 0.5 秒

### v7.91.1（2026-12-10）保活任务补登录触发器
- 看护任务原来只有每 5 分钟定时器，注销/重启后可能等下一轮；现在登录即启动（延迟 20 秒）

### v7.91.0（2026-12-10）报告新增「CPU 散热」判断
- 用本局功耗/温度/频率给出四种结论，阈值基于用户自己的 PL1，不绑定机型

### v7.90.5（2026-12-10）曲线数值与表格对齐
- 曲线末点改用卡片当前值，图例直接显示「● GPU 76° ● CPU 87°」

### v7.90.4（2026-12-10）网页自适应刷新 + README 手机截图
- 前台 0.5 秒、后台 5 秒；README 加入手机端截图

### v7.90.3（2026-12-10）网页曲线：20 秒窗口 + 0.5 秒刷新 + 曲线内数值
【改进】
- 窗口从 2 分钟缩到 20 秒（40 点），每次刷新前进 1/40，肉眼能看出走动
- 页面刷新从 2 秒改成 0.5 秒，与采样频率一致，温度和曲线同步
- 曲线末端直接标出当前 GPU/CPU 数值（同色），不用再对照上面的数字

### v7.90.2（2026-12-10）网页曲线：末端圆点 + 手机宽度自适应
【修复】
- 历史曲线窗口从 120 点扩到 240 点（2 分钟 × 0.5 秒），与标签一致
- 每条线的最新点画一个同色圆点，每次刷新能明显看到"走到哪了"
- 窄屏（<520px）改为标签在上、数值在下，数值不再被截断
- 标题标注"每 2 秒刷新"

### v7.90.1（2026-12-10）网页曲线加颜色图例
【修复】
- 历史曲线标题改成带颜色的图例：● GPU 温度（青） ● CPU 温度（紫），不再需要猜哪根线是哪项

### v7.90.0（2026-12-09）网页历史曲线 + 崩溃列表 + 转储模块版本
【功能】
- 网页新增最近 2 分钟 GPU/CPU 温度曲线（canvas 绘制，随 2 秒轮询更新）
- 网页新增"最近 5 次崩溃"列表（时间 + 报告文件名）
- `/api` 新增 `history`（最多 120 点）与 `crashes` 数组
- 崩溃转储解析新增"模块版本"（例如 KERNELBASE.dll 10.0.26100.3775）
【验证】
- 实测 /api history 19 点、crashes 4 条；真实转储解析出模块版本

### v7.89.2（2026-12-09）报告建议段落本地化
【改进】
- 报告的"注意事项 / 建议"整段（约 30 条结论句）已翻译成 9 种语言
- 把两处拼接句改成整句模板（"本局时间很短"、"温度不是原因"），避免语序错乱
- 词条数：ru 380 / es 381 / de·fr·tr 368 / pt·ja·ko·繁 309~310

### v7.89.1（2026-12-09）翻译补全（界面碎片 + 图形设置标签）
【改进】
- 9 种语言各补 ~80 条界面可见文案（对话框标签、转储解析、缓解措施、更新弹窗、网页状态等）
- 报告里的图形设置标签（分辨率/画质/DLSS/帧生成/VSync…）现在跟随语言，日/西实测通过
- 覆盖率：ru/es 约 340 条，其它语言约 270~330 条

### v7.89.0（2026-12-09）应用内更新
【功能】
- 更新弹窗显示「本次更新」摘要（release 正文前 900 字），不再只有版本号
- 应用内下载安装包：校验文件大小（GitHub API 的 size）后启动安装程序
- 启动 1 分钟后后台检查一次，之后每 12 小时一次；只亮徽标，不弹窗打扰

### v7.88.1（2026-12-09）缓解效果可验证 + 数据版本号
【修复/改进】
- 缓解措施记录"本档已连续几局无崩溃"：正常退出 +1、崩溃清零，报告里直接写出来
- 降档后连续两局干净，状态行会提示"本档已连续两局无崩溃"
- 新增 `data\schema.txt`（当前 schema=2）：程序启动时创建/校验，数据由更高版本创建时记警告
- 托盘悬停本来就显示 GPU/CPU 温度（已确认，无需改动）

### v7.88.0（2026-12-09）崩溃后自动降档（从"发现问题"到"解决问题"）
【功能】
- 四档缓解阶梯：L0 1700/不限/45-60W → L1 1650/140W → L2 1600/130W/40-55W → L3 1550/120W/35-50W
- 崩溃后自动建议降一档，用户确认后写入 GPU/CPU 配置，下一局生效
- 工具菜单：手动降一档 / 恢复默认档
- 报告新增「缓解措施」一节，写明当前档位
【判定】
- 只有"当前档位之后发生的崩溃"才会触发降档，避免重复降
- 已到最低档则不再降

### v7.87.0（2026-12-09）崩溃转储解析
【功能】
- 新增 .mdmp 解析：异常代码、异常地址、出错模块+偏移、已加载模块列表
- 崩溃报告自动附带"崩溃转储解析"一节（自动找崩溃时间 ±5 分钟内的转储）
- 数据与报告菜单新增"解析崩溃转储（.mdmp）…"，可手动选文件
【说明】
- 不做栈回溯（没有符号表），但"哪个模块崩的、什么异常"已经足够定位

### v7.86.0（2026-12-09）错误码表 8 语言 + 安装包补语言包
【功能】
- 错误码对照表新增 ru / es / de / fr / pt / tr / ja / ko 八种语言（27 条 × 含义/原因/建议）
- 非中文界面不再显示英文或中文错误码表
【修复】
- 安装包此前只打包 `lang\*.ini`，9 种语言表根本没进安装包 —— 已改为同时打包 `*.txt`
- 关于窗口版本号写死且英文回退是 v7.47 → 改用 AppVersion
【其它】
- 版本号改为 SemVer 整数（v7.86.0），发布门禁写进《发布流程》

### v7.82（2026-12-09）整机功耗自动校准真正生效
- 修复：校准只在游戏内采集 → 移出，桌面也采
- 修复：EC 偶发离谱放电值 → 要求放电 > CPU+GPU+3W
- 中位数替代滑动平均，限幅 8~40W，负载 <12W 丢弃
- 界面显示校准进度 `（实测 · 校准中 3/5）`，接口加 `sys_power_cal_samples` / `sys_power_cal_ready`

### v7.81（2026-12-09）网页版补齐
- 新增 CPU 功耗行、充电功率、整机功耗标签去掉"（估算）"
- 行标签与"实测/已校准/估算"共 11 种语言

### v7.79（2026-12-09）更新弹窗本地化 + 赞赏排版
- 检查更新的结果/失败/新版本提示全部本地化
- 赞赏弹窗说明文字不再被二维码遮住（非中文加高 46px）

### v7.78（2026-12-09）赞赏弹窗 9 语言
### v7.77（2026-12-09）语言菜单排序
- 当前语言置顶打勾，其余按 Steam 占比

### v7.76（2026-12-09）土耳其语 + 语言冻结
- 新增 Türkçe（第 11 种），并冻结语言数量
- 备忘录新增 9.7：新增语言的门槛（Steam 占比 >1% 或有母语维护者）
- 意大利语、阿拉伯语、印地语已评估并放弃（占比低 / RTL 成本高）

### v7.75（2026-12-09）十种界面语言
- 新增 Français / Deutsch，界面语言达到 10 种
- 修正：切换语言时的提示语改用"目标语言"（以前固定中/英）
- 接口文档同步增加 `Status-API.fr-FR.md` / `Status-API.de-DE.md`

### v7.66（2026-12-08）八种界面语言
- 新增 繁體中文 / 日本語 / 한국어 / Português (Brasil)，并补全 Русский / Español
- 第三语言走"英文原文为键"的翻译表，未收录条目回退英文（繁体回退简体）
- 语言菜单：简体中文 / 繁體中文 / 日本語 / 한국어 / Русский / Español / Português / English

### v7.49（2026-12-07）英文界面 100%
- 约 500 处用户可见文案中英双语：主窗口、托盘菜单、全部设置对话框、报告、诊断建议、会话统计、错误码、网页页面
- 构建改用 `-codepage:65001`，不再依赖文件 BOM

### v7.40（2026-12-07）按游戏分别配置 + 推荐值窗口
- 每个游戏可以有自己的 CPU 功耗限制（`game_pl=bf6:55/75`），没配过的走全局值
- 「推荐值」改成窗口：按游戏列出局数、采样点和建议值，勾选后应用
- GPU 推荐改为 `profile.csv` 阶梯统计（最高且 0 崩的档位，并提示下一档）

### v7.37（2026-12-07）PL 时间窗改成 1 秒
- 之前只写功率、时间窗还是主板原值（PL1 ≈27.5 秒），55W 要等半分钟才压，实测一直贴 75W
- 同时写时间窗后：同一套 55/75 从「70W / 94°C」变成「54.5W / 77°C」

### v7.34（2026-12-06）推荐值：按本机数据算
- GPU 上限按历史报告的「0 报错对局峰值」推算
- CPU PL 按实测热阻 `(温度−室温)/功耗` 反解目标温度对应的功耗

### v7.24（2026-12-06）CPU 功耗限制
- 游戏开始写入 MSR 0x610 的 PL1/PL2，退出恢复，不常驻、不自启
- 借用 ThrottleStop 写寄存器，但不需要用户手动操作

### v7.11（2026-12-05）真实 CPU 温度（DTS）
- 用 LibreHardwareMonitor + PawnIO 读 CPU 内部 DTS，替代错误的 ACPI 读数
- 在此之前本机长期显示 96.1°C，实际硅片只有 50~60°C
- 同时提供网页监控接口（`/api`、`/widget.js`）

### v7.04（2026-12-05）不止诊断，还能医治
- 新增显卡频率上限控制（`nvidia-smi -lgc`），游戏结束自动解除
- 从"告诉你为什么崩"扩展到"帮你把问题压下去"

### v6.28（2026-12-04）游戏时清理后台 GPU 占用
- 检测到游戏时暂停/关闭占显存的后台程序，退出后恢复
- 崩溃卡片支持打开报告后自动关闭

### v6.21（2026-12-03）报告读画质设置 + 显卡报错统计
- 报告会读取游戏配置文件里的画质项，建议里用真实频率数字
- 新增 `nvlddmkm` TDR / SM 异常统计

### v6.13（2026-12-03）稳定性加固
- 更新检查在 GitHub API 限流时也能工作
- NVML 崩溃隔离：显卡采样进程独立，挂了不影响主程序

### v6.01（2026-12-02）状态接口 + 显卡报错
- 提供只读状态接口，方便外部程序轮询
- 报告里开始统计显卡报错次数

### v5.97（2026-11-30）最后一版 PowerShell 实现
- 支持 AMD 显卡 / AMD CPU，曲线持久化
- v6 起改为 C# 重写，仍然零依赖


## 下载 / Download

只提供最新版本：[Latest release](https://github.com/zoesion/game-crash-diag/releases/latest)。
用户能感知的改动会发新版本。
历史版本仅保留 tag，不再提供安装包（见 [docs/发布流程.md](docs/发布流程.md)）。

## 案例 / Case study

战地 6 DXGI_ERROR_DEVICE_HUNG 的完整诊断与缓解记录：[docs/诊断结论-BF6闪退.md](docs/诊断结论-BF6闪退.md)

610.88 驱动下的实测记录（107 分钟、0 崩溃、0 TDR，含设置与数字对照）：[docs/测试记录-BF6-610.88.md](docs/测试记录-BF6-610.88.md)

17 局排查实录（显存被占导致 DXGI_ERROR_DEVICE_HUNG）：[中文](docs/文章-战地6崩溃17局数据.md) · [English](docs/article-bf6-17-sessions.md)

Windows 10 核显（Intel HD 4400）实机测试：[docs/测试记录-Win10-核显.md](docs/测试记录-Win10-核显.md)

*A 107-minute field test with driver 610.88 - zero crashes, zero TDRs; settings, numbers and the comparison with 621.14:* [docs/测试记录-BF6-610.88.md](docs/测试记录-BF6-610.88.md)

## 接口 / Status API

只读状态接口（-Status）的字段与约定：[中文](docs/Status-API.md) · [English](docs/Status-API.en.md)

错误码与事件 ID 的官方来源：[docs/错误码参考.md](docs/错误码参考.md)
## 常见问题 · FAQ

**Q：安装时 SmartScreen / 杀毒软件报警？**
A：程序没有代码签名（个人项目），且会执行"结束进程、写自启、启动提权助手"等敏感操作，容易被误判。
校验 SHA-256（Release 页提供）、加入白名单，或用源码编译。
详细步骤（各杀软加白、提交误报、便携版替代）：[docs/杀软误报.md](docs/杀软误报.md)

**Q：为什么需要管理员权限？**
A：只有提权助手需要：写 CPU 的 MSR 0x610（PL1/PL2）、调用 `nvidia-smi -lgc`、读 EC 温度。
监控和报告本身以普通权限运行。

**Q：支持哪些游戏？**
A：任何全屏（或无边框全屏）游戏都能记录，按进程名分目录存 `logs\<游戏>\`。
降频/降功耗只对"游戏名单"里的进程生效，默认自动识别，可在设置里改。

**Q：数据会上传吗？**
A：不会。所有数据在 `data\` 和 `logs\`，没有账号、没有云端请求（更新检查除外，可关）。

**Q：CPU 温度一直显示 95~97°C，不会变？**
A：这是没装 PawnIO 时退回 ACPI 热区的典型表现，只能当参考。打开
「设置 → CPU 温度不准确？（安装 PawnIO）…」，按提示安装随包的官方 PawnIO（需要管理员权限），
重启程序后会自动改用 DTS 真实温度。飞智空间站已装过 PawnIO 的机器不需要重复安装。

**Q：只有核显能用吗？**
A：可以。v8.2 会自动进入核显模式：NVIDIA 相关的锁频/功耗限制不可用，但温度/占用/显存监控、
CSV 记录、崩溃报告和错误码解读仍然可用；核显驱动事件查 `igfx` / `amdkmdag`。

**Q：网页监控打不开？**
A：① 确认手机和电脑在同一局域网；② 看程序里显示的端口（默认 9876，被占用会顺延到 9877，空闲后自动切回）；
③ 安装版会自动开放 9876/9877；便携版运行 `open-web-ports.cmd`；④ 如果 Windows 防火墙弹窗时点过“阻止”，
再运行一次 `open-web-ports.ps1` 会清掉阻断规则。规则对所有网络配置生效（包括“公用网络”），
只开放这两个端口的入站 TCP；若仍打不开，检查路由器是否开启了 AP 隔离。

**Q：卸载后残留什么？**
A：`data\`、`logs\` 是用户数据，卸载程序不会删；自启项和计划任务会在卸载时移除。

**Q：会不会影响游戏帧数？**
A：监控本身约 1~4% 单核占用；降频/功耗限制会降低帧数——那是"用性能换稳定"的取舍，可在设置里随时关闭。

**Q：战地 6 报 `DXGI_ERROR_DEVICE_HUNG` 怎么办？**

A：先看崩溃报告开头的结论/建议（GPU 温度、频率、显存是否正常）。都正常就优先换驱动（DDU 清装官方 WHQL）、
关掉光追做对照；崩溃前改过画质的话，退出游戏清理一次着色器缓存再进。显存接近满时先关掉后台占显存的程序。

**Q：`0x887A0006` 是什么错误？**

A：就是 `DXGI_ERROR_DEVICE_HUNG`：GPU 在默认 2 秒内没有响应渲染指令，系统判定"显卡设备挂死"。
常见原因是驱动缺陷、超频/降压不稳、着色器管线重建失败。完整对照见 [错误码参考](docs/错误码参考.md)。

**Q：着色器缓存要不要清？**

A：只在改过画质/驱动之后清一次，不要每次崩溃都清；反复清只会让每次进游戏重新编译、加载变慢。
菜单：工具 → 清理着色器缓存…。

**Q：这个工具能"修复"游戏吗？**

A：不能。它做的是监控 + 取证 + 给建议，外加可选的锁频/限功耗。崩溃根因通常在驱动、画质设置、
显存占用或硬件稳定性，工具帮你把它们逐一排除。

## 许可 / License

**开源核心 + 闭源服务（Open Core）**

- **客户端代码：MIT** —— 可自由使用、修改、分发，包括商用；只要求保留版权声明（[LICENSE](LICENSE)）
- **将来的云端分析服务：闭源** —— 如果以后加上服务器侧的推荐/LLM 分析，那部分源码不公开，客户端仍保持开源
- **第三方组件** —— LibreHardwareMonitor（MPL-2.0），许可见 `thirdparty/lhm/LICENSE.txt`

**商标**：`GameCrashDiag` 名称与图标归作者所有。MIT 只覆盖源代码，不允许用本项目名称/图标发布修改版。

### 为什么开源

这个程序会读 MSR 寄存器、改注册表、装提权助手、结束进程 —— 这些都是"高权限操作"。**开源是唯一能让用户自己确认"它没干别的"的方式**，比任何承诺都可信。

另外：闭源在 C# 桌面程序上保护不了什么（反编译十分钟），却会挡住愿意信任你的用户。所以选择 MIT，把精力放在解决问题而不是防人。

## 关键词 / Keywords

**中文**：游戏崩溃诊断、DXGI_ERROR_DEVICE_HUNG、0x887A0006、0x887A0005、显卡驱动 TDR、nvlddmkm、游戏闪退、
显卡降频、GPU 锁频、CPU 功耗限制、PL1 PL2、MSR 0x610、降压、功耗墙、温度墙、温度监控、功耗监控、局域网监控、
手机看温度、硬件诊断、崩溃报告、游戏本散热、Windows 游戏工具、推荐值、自动调参、个性化

**English**: game crash diagnostics, DXGI_ERROR_DEVICE_HUNG, 0x887A0006, 0x887A0005, TDR, nvlddmkm, GPU downclock,
GPU clock cap, nvidia-smi -lgc, CPU power limit, PL1 PL2, MSR 0x610, undervolt, power wall, thermal throttling,
temperature monitor, LAN dashboard, hardware diagnostics, crash report, gaming laptop cooling, Windows gaming tool
