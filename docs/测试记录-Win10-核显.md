# Windows 10 核显主机测试记录（2026-12-24）

> 本记录对应 2026-12-24 的 alpha 测试；这些修复已随正式版 v8.2.0/v8.2.1 发布。

## 测试机

| 项目 | 值 |
|---|---|
| 系统 | Windows 10 专业版 19045 x64 |
| CPU | Intel Core i3-4170（2 核 4 线程） |
| 内存 | 8 GB |
| 显卡 | Intel HD Graphics 4400（仅核显，无 NVIDIA） |
| 显卡驱动 | 20.19.15.4531 |
| 原状态 | 已装过旧版便携版 GameCrashDiag；无 PawnIO；无 nvidia-smi |

## 发现的问题（alpha1）

1. **核显模式下主程序不断重启 NVML 子进程**（旧版 v7 代码）：
   `nvml helper stale ... killing and restarting` 每 8 秒一次，`-Status` 无输出。
2. **新装/便携版没有提权助手计划任务**：CPU 温度一直退回 ACPI；助手任务此前只存在于旧机器上，安装器没有创建。
3. **核显模式没有接入 `/api`、`-Status`**：主界面和 CSV 能读到 LHM 的核显占用/显存，但网页与状态接口始终显示 `sample_source=recovering`、GPU 全 0。
4. **安装器只按“服务存在”判断 PawnIO**：卸载不完整/驱动待删除时会跳过安装，但 CPU 传感器仍不可用。
5. 旧版 `cpu_temp_source` 只按采样文件是否新鲜判断，助手无法读温度时也会显示 DTS。

## 修复与验证（alpha2）

- `GpuMode` 检测为 `igpu`；主程序不再启动 NVML 子进程；启动时不再发 `rgc`。
- 主界面标题：`GPU · 核显（LHM 读取）`。
- `/api` 实测：
  ```json
  {"sample_source":"igpu","gpu_mode":"igpu","gpu_name":"Intel(R) HD Graphics 4400",
   "gpu_util_pct":1,"vram_used_mb":111,"vram_total_mb":2048,
   "cpu_temp_source":"DTS","cpu_temp_c":46,"cpu_power_w":7.8,"pawnio":"present"}
  ```
- CPU 温度：
  - 未装 PawnIO：ACPI 约 **29.9°C**（不准，且变化很小）
  - 用随包 `PawnIO_setup.exe -install -silent`（2.2.0，退出码 0）后：DTS 约 **45–48°C**，CPU 功耗约 **7–9 W**
- 安装器 `install7.ps1 -Silent -InstallDir ... -PawnIO -Autostart` 验证：
  - 创建 `GameCrashDiag7-GpuHelper`（管理员、登录启动、掉线后每 5 分钟重试）
  - PawnIO 已运行则跳过；不存在/未运行则调用随包官方安装器
  - 安装后提权助手启动，CPU 采样正常（DTS 46°C）
- 硬件限制：该机 LHM 对 Intel HD 4400 **没有 GPU 温度传感器**，只提供
  `D3D Shared Memory Used/Total` 与 D3D Load；因此 GPU 温度/功耗/频率为 0，界面显示 `--`。
  显存与占用（例如 111 / 2048 MB、1%）仍可读。这是驱动/传感器限制，不是程序漏读。
- 版本比较：`8.2.0-alpha2 > alpha1`、`8.2.0 > 8.2.0-alpha2`、`v6.02 > v6.0` 均验证通过。
- 截图/界面验证：`-TestMainShot` 可生成界面，标题显示 `GPU · 核显（LHM 读取）`。

## 未完全验证

- 安装器的 UAC 弹窗与向导勾选流程（远程会话已提权，未出现在图形桌面点选）。
- 在**完全无 PawnIO 的干净机器**上从零自动安装的完整流程：本机测试时用官方安装器直接安装成功；
  卸载 PawnIO 后服务残留为待删除状态，需重建/重启，安装器已改为服务未运行就执行修复。
- 新核显（Iris Xe / AMD Radeon）的 GPU 温度传感器是否可用未测；取决于 LibreHardwareMonitor 对该型号的支持。
## 局域网网站测试（手机打不开 9876）

- 主机网络配置：**Public**；此前 Windows 自动生成了针对旧版 GameCrashDiag7.exe 的
  `TCP Query User{...}` 入站 **Block** 规则。
- 现象：控制台本机 `127.0.0.1:9876/health` 正常，但从另一台内网电脑访问 `192.168.10.122:9876` 失败。
- 运行 `open-web-ports.ps1` 后：删掉旧的 Query User 阻止/允许规则，新建
  `GameCrashDiag7-Web (9876-9877)` 入站 Allow TCP（Profile Any）；从另一台内网电脑访问 `:9876/health` 返回 **200**。
- 安装器会在安装时自动执行该脚本；便携版需手动运行附带的 `open-web-ports.cmd`。


## 网页 GPU 显示（12-24 下午）

- 网页原来只显示 GPU 温度/功耗/频率/显存，没有 GPU 占用；老 HD 4400 没有温度/功耗/频率传感器时，页面看起来“没有 GPU 数据”。
- v8.2.2 起网页显示：显卡型号、GPU 占用、温度/功耗/频率（不可用时为 `--`）、显存占用，并标注核显限制。
- 用 Edge WebGL 动画做负载实测：`gpu_util_pct` 从 0 升到 8~14%，显存 60→102MB；同时 `gpu_temp_c` 始终为 0（该机无传感器）。
