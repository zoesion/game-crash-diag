param(
    [switch]$Silent,
    [string]$InstallDir = '',
    [switch]$Shortcut,
    [switch]$Autostart,
    [switch]$Launch,
    [switch]$PawnIO
)

$ErrorActionPreference = 'Stop'
$src = Split-Path -Parent $PSCommandPath
if (-not $InstallDir) { $InstallDir = Join-Path $env:LOCALAPPDATA 'Programs\GameCrashDiag' }

# 旧版名称 GameCrashDiag7 → GameCrashDiag 的迁移：先收集旧安装目录
$oldDirs = New-Object System.Collections.Generic.List[string]
function Add-OldDir([string]$p) {
    if (-not $p) { return }
    try {
        if (Test-Path -LiteralPath $p) {
            $full = (Resolve-Path -LiteralPath $p).Path.TrimEnd('\')
            if (-not ($oldDirs -contains $full)) { $oldDirs.Add($full) }
        }
    } catch { }
}
Add-OldDir (Join-Path $env:LOCALAPPDATA 'Programs\GameCrashDiag7')
Add-OldDir (Join-Path $env:ProgramFiles 'GameCrashDiag7')
Add-OldDir (Join-Path ${env:ProgramFiles(x86)} 'GameCrashDiag7')
Add-OldDir 'D:\Program Files\GameCrashDiag7'
try {
    $oldUn = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GameCrashDiag7'
    if (Test-Path $oldUn) {
        $oldLoc = (Get-ItemProperty -Path $oldUn -Name InstallLocation -ErrorAction SilentlyContinue).InstallLocation
        Add-OldDir $oldLoc
    }
} catch { }
Get-Process -Name 'GameCrashDiag7' -ErrorAction SilentlyContinue | ForEach-Object {
    try { Add-OldDir (Split-Path -Parent $_.Path) } catch { }
}

function Log([string]$msg) { if (-not $Silent) { Write-Host $msg } else { Write-Host $msg } }

# 结束正在运行的旧/新实例，否则文件被占用
$running = @(Get-Process -Name 'GameCrashDiag', 'GameCrashDiag7' -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Log "关闭正在运行的 GameCrashDiag..."
    $running | Stop-Process -Force -ErrorAction SilentlyContinue
    for ($i = 0; $i -lt 20; $i++) {
        Start-Sleep -Milliseconds 300
        if (-not (Get-Process -Name 'GameCrashDiag', 'GameCrashDiag7' -ErrorAction SilentlyContinue)) { break }
    }
}

if (-not (Test-Path $InstallDir)) { New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null }
Log "安装到: $InstallDir"

function Copy-WithRetry([string]$from, [string]$to) {
    for ($i = 0; $i -lt 4; $i++) {
        try { Copy-Item $from $to -Recurse -Force -ErrorAction Stop; return } catch {
            if ($i -eq 3) { throw }
            Start-Sleep -Milliseconds 800
        }
    }
}

$files = @('GameCrashDiag.exe', 'uninstall7.ps1', 'README.md', 'LICENSE', 'instance.txt', 'open-web-ports.ps1', 'open-web-ports.cmd')
foreach ($f in $files) {
    $p = Join-Path $src $f
    if (Test-Path $p) { Copy-WithRetry $p $InstallDir }
}
function Merge-Copy([string]$from, [string]$to) {
    if (-not (Test-Path $to)) { New-Item -ItemType Directory -Force -Path $to | Out-Null }
    Get-ChildItem $from -Force | ForEach-Object {
        $target = Join-Path $to $_.Name
        if ($_.PSIsContainer) {
            Merge-Copy $_.FullName $target
        } else {
            Copy-WithRetry $_.FullName $target
        }
    }
}

foreach ($sub in 'thirdparty', 'lang', 'data', 'docs') {
    $p = Join-Path $src $sub
    if (Test-Path $p) { Merge-Copy $p (Join-Path $InstallDir $sub) }
}

# 旧版 GameCrashDiag7 → GameCrashDiag：搬迁用户数据（不覆盖新资源），再清理旧任务/注册表/目录
$migrationFailed = $false
foreach ($oldDir in $oldDirs) {
    try {
        $oldFull = (Resolve-Path -LiteralPath $oldDir).Path.TrimEnd('\')
        $newFull = (Resolve-Path -LiteralPath $InstallDir).Path.TrimEnd('\')
        if ($oldFull -ieq $newFull) { continue }
        $copied = 0
        foreach ($sub in 'data', 'logs', 'reports') {
            $s = Join-Path $oldFull $sub
            if (-not (Test-Path -LiteralPath $s)) { continue }
            Get-ChildItem -LiteralPath $s -Recurse -File -Force -ErrorAction SilentlyContinue | ForEach-Object {
                if ($_.Name -like 'error-codes*') { return }
                if ($_.Name -eq 'running.flag' -or $_.Name -eq 'pause.txt') { return }
                $rel = $_.FullName.Substring($s.Length).TrimStart('\')
                $dst = Join-Path (Join-Path $InstallDir $sub) $rel
                if (Test-Path -LiteralPath $dst) { return }
                $parent = Split-Path -Parent $dst
                if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }
                Copy-Item -LiteralPath $_.FullName -Destination $dst -Force -ErrorAction Stop
                $copied++
            }
        }
        Log "旧版数据已迁移: $oldFull（$copied 个文件）"
    } catch {
        $migrationFailed = $true
        Log "旧版数据迁移失败（$oldDir）: $($_.Exception.Message)"
    }
}

# 移除旧任务 / Run / StartupApproved / 卸载项
try {
    foreach ($tn in 'GameCrashDiag7-Watchdog', 'GameCrashDiag7-GpuHelper') {
        if (Get-ScheduledTask -TaskName $tn -ErrorAction SilentlyContinue) {
            Unregister-ScheduledTask -TaskName $tn -Confirm:$false -ErrorAction SilentlyContinue
            Log "已移除旧计划任务: $tn"
        }
    }
} catch { }
try {
    $rk = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if (Get-ItemProperty -Path $rk -Name 'GameCrashDiag7' -ErrorAction SilentlyContinue) {
        Remove-ItemProperty -Path $rk -Name 'GameCrashDiag7' -ErrorAction SilentlyContinue
        Log "已移除旧自启项 GameCrashDiag7"
    }
} catch { }
try {
    $ap = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run'
    foreach ($n in 'GameCrashDiag7', 'GameCrashDiag') {
        if (Get-ItemProperty -Path $ap -Name $n -ErrorAction SilentlyContinue) {
            Remove-ItemProperty -Path $ap -Name $n -ErrorAction SilentlyContinue
        }
    }
} catch { }
# 旧目录已迁移且未出错时移除，避免机器上继续留着 GameCrashDiag7
if (-not $migrationFailed) {
    foreach ($oldDir in $oldDirs) {
        try {
            $oldFull = (Resolve-Path -LiteralPath $oldDir).Path.TrimEnd('\')
            $newFull = (Resolve-Path -LiteralPath $InstallDir).Path.TrimEnd('\')
            if ($oldFull -ieq $newFull) { continue }
            # 旧版的独立 Rust 显存子进程（gcd-sensor.exe）不是 GameCrashDiag.exe，不会在上面的关闭里被杀；
            # 它会锁住旧目录里的 exe，导致目录删不掉。
            try {
                Get-CimInstance Win32_Process -Filter "Name='gcd-sensor.exe'" -ErrorAction SilentlyContinue | ForEach-Object {
                    if ($_.ExecutablePath -and ($_.ExecutablePath -like ($oldFull + '\*'))) {
                        Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue
                        Log "已关闭旧版显存子进程: $($_.ProcessId)"
                    }
                }
            } catch { }
            if (Test-Path (Join-Path $oldFull 'GameCrashDiag7.exe')) {
                Remove-Item -LiteralPath $oldFull -Recurse -Force -ErrorAction Stop
                Log "已移除旧版目录: $oldFull"
            }
        } catch {
            Log "旧版目录未能删除（已保留）: $oldDir ($($_.Exception.Message))"
        }
    }
}

# 只有旧目录确实不再存在时才删除旧卸载项；否则保留它，下次安装还能找到旧目录
try {
    $legacyStill = $false
    foreach ($d in $oldDirs) {
        if ((Test-Path (Join-Path $d 'GameCrashDiag7.exe')) -or (Test-Path (Join-Path $d 'GameCrashDiag7'))) { $legacyStill = $true }
    }
    if (-not $legacyStill) {
        $oldUn = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GameCrashDiag7'
        if (Test-Path $oldUn) {
            Remove-Item $oldUn -Recurse -Force -ErrorAction SilentlyContinue
            Log "已移除旧卸载项 GameCrashDiag7"
        }
    } else {
        Log "旧版目录仍存在，保留旧卸载项供下次迁移"
    }
} catch { }

# 测试副本的 instance.txt 不能带到正式安装里
$inst = Join-Path $InstallDir 'instance.txt'
if (Test-Path $inst) { Remove-Item $inst -Force -ErrorAction SilentlyContinue }

# 解除网络文件锁定（MOTW 会让 LHM 的 DLL 加载失败）
try {
    Get-ChildItem $InstallDir -Recurse -File -ErrorAction SilentlyContinue | Unblock-File -ErrorAction SilentlyContinue
} catch { }

$exe = Join-Path $InstallDir 'GameCrashDiag.exe'
if (-not (Test-Path $exe)) { throw "安装失败: 找不到 $exe" }

# CPU 温度：没有 PawnIO 时安装随包的官方安装程序（需要管理员权限，UAC 会弹窗）
if ($PawnIO) {
    try {
        $have = Get-CimInstance Win32_SystemDriver -Filter "Name='PawnIO'" -ErrorAction SilentlyContinue
        $needPawn = $true
        if ($have -and $have.State -eq 'Running') {
            $needPawn = $false
            Log "已检测到运行中的 PawnIO，跳过安装"
        } elseif ($have) {
            Log "PawnIO 已存在但当前未运行（可能未加载/待删除），执行安装或修复"
        }
        if ($needPawn) {
            $pSetup = Join-Path $src 'thirdparty\pawnio\PawnIO_setup.exe'
            if (Test-Path $pSetup) {
                Log "安装 PawnIO（提升 CPU 温度精度，需要管理员权限）..."
                try {
                    $proc = Start-Process -FilePath $pSetup -ArgumentList '-install','-silent' -Verb RunAs -Wait -PassThru
                    $code = $proc.ExitCode
                    if ($code -eq 0) { Log "PawnIO 已安装" }
                    elseif ($code -eq 3010) { Log "PawnIO 已安装（需要重启电脑）" }
                    else { Log "PawnIO 安装返回 $code" }
                } catch {
                    Log "PawnIO 安装未完成（可能取消了 UAC 或安装失败）: $($_.Exception.Message)"
                }
            } else {
                Log "未找到 PawnIO_setup.exe，跳过 PawnIO 安装"
            }
        } else {
            Log "已检测到 PawnIO，跳过安装"
        }
    } catch {
        Log "PawnIO 检测/安装失败: $($_.Exception.Message)"
    }
}

$ws = New-Object -ComObject WScript.Shell
$icon = if (Test-Path (Join-Path $InstallDir 'app.ico')) { Join-Path $InstallDir 'app.ico' } else { $exe }

if ($Shortcut) {
    $desktop = [Environment]::GetFolderPath('Desktop')
    $lnk = Join-Path $desktop '游戏崩溃诊断器 v8.lnk'
    $s = $ws.CreateShortcut($lnk)
    $s.TargetPath = $exe
    $s.WorkingDirectory = $InstallDir
    $s.IconLocation = $icon
    $s.Description = '游戏崩溃诊断器 v8（C# 版）'
    $s.Save()
    Log "已创建桌面快捷方式"

    $startDir = Join-Path ([Environment]::GetFolderPath('Programs')) '游戏崩溃诊断器 v8'
    if (-not (Test-Path $startDir)) { New-Item -ItemType Directory -Force -Path $startDir | Out-Null }
    $s2 = $ws.CreateShortcut((Join-Path $startDir '游戏崩溃诊断器 v8.lnk'))
    $s2.TargetPath = $exe
    $s2.WorkingDirectory = $InstallDir
    $s2.IconLocation = $icon
    $s2.Save()
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if ($Autostart) {
    Set-ItemProperty -Path $runKey -Name 'GameCrashDiag' -Value ('"' + $exe + '" -Tray') -Force
    Log "已设置开机自启（进托盘）"

    # 保活：每 5 分钟检查一次，崩溃/被杀后自动拉起（尊重手动退出，每小时最多 3 次）
    try {
        Unregister-ScheduledTask -TaskName 'GameCrashDiag-Watchdog' -Confirm:$false -ErrorAction SilentlyContinue
        $action = New-ScheduledTaskAction -Execute $exe -Argument '-EnsureTray' -WorkingDirectory (Split-Path $exe -Parent)
        # 两个触发器：登录时（延迟 20 秒）+ 每 5 分钟保活
        # 只有定时器的话，注销/重启后要等下一次触发；登录触发器保证一进桌面就起来
        $repeat = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(2) `
            -RepetitionInterval (New-TimeSpan -Minutes 5) -RepetitionDuration (New-TimeSpan -Days 3650)
        $atLogon = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
        $atLogon.Delay = 'PT20S'
        $trigger = @($atLogon, $repeat)
        $settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
            -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 5) -MultipleInstances IgnoreNew
        Register-ScheduledTask -TaskName 'GameCrashDiag-Watchdog' -Action $action -Trigger $trigger `
            -Settings $settings -Description '游戏崩溃诊断器保活：没在跑就拉起' -Force | Out-Null
        Log "已设置崩溃保活（每 5 分钟检查）"
    } catch {
        Log "保活任务创建失败（不影响使用）: $($_.Exception.Message)"
    }
}

# 提权助手（CPU DTS / GPU 控制）：登录时启动，掉线后每 5 分钟重试
try {
    Unregister-ScheduledTask -TaskName 'GameCrashDiag-GpuHelper' -Confirm:$false -ErrorAction SilentlyContinue
    $hAction = New-ScheduledTaskAction -Execute $exe -Argument '-GpuHelper' -WorkingDirectory (Split-Path $exe -Parent)
    $hRepeat = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(2) `
        -RepetitionInterval (New-TimeSpan -Minutes 5) -RepetitionDuration (New-TimeSpan -Days 3650)
    $hLogon = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
    $hLogon.Delay = 'PT15S'
    $hSettings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
        -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Days 0) -MultipleInstances IgnoreNew
    $hPrincipal = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest
    Register-ScheduledTask -TaskName 'GameCrashDiag-GpuHelper' -Action $hAction `
        -Trigger @($hLogon, $hRepeat) -Settings $hSettings -Principal $hPrincipal `
        -Description '游戏崩溃诊断器提权助手：CPU DTS 温度 / 显卡控制' -Force | Out-Null
    Log "已创建提权助手计划任务（管理员，登录启动）"
} catch {
    Log "提权助手任务创建失败（不影响使用）: $($_.Exception.Message)"
}

# 打开 Windows 防火墙的 9876/9877（局域网手机看监控）
try {
    $fw = Join-Path $InstallDir 'open-web-ports.ps1'
    if (Test-Path $fw) {
        # 路径可能带空格（Program Files），必须整体用引号包成一个参数串
        $fwArgs = '-NoProfile -ExecutionPolicy Bypass -File "' + $fw + '" -Quiet'
        $fp = Start-Process -FilePath 'powershell.exe' -ArgumentList $fwArgs -Wait -PassThru -WindowStyle Hidden
        if ($fp.ExitCode -eq 0) { Log "已开放 Windows 防火墙 TCP 9876/9877" }
        else { Log "网页端口防火墙规则未设置（退出码 $($fp.ExitCode)）；可稍后运行安装目录的 open-web-ports.cmd" }
    } else {
        Log "未找到 open-web-ports.ps1，跳过防火墙设置"
    }
} catch {
    Log "防火墙设置失败: $($_.Exception.Message)"
}

# 卸载信息（设置 → 应用 里能看到）
try {
    $uninst = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GameCrashDiag'
    if (-not (Test-Path $uninst)) { New-Item -Path $uninst -Force | Out-Null }
    Set-ItemProperty -Path $uninst -Name 'DisplayName' -Value '游戏崩溃诊断器 v8' -Force
    Set-ItemProperty -Path $uninst -Name 'DisplayVersion' -Value '8.2.4' -Force
    Set-ItemProperty -Path $uninst -Name 'InstallLocation' -Value $InstallDir -Force
    Set-ItemProperty -Path $uninst -Name 'DisplayIcon' -Value $exe -Force
    $uninstCmd = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $InstallDir 'uninstall7.ps1') + '"'
    Set-ItemProperty -Path $uninst -Name 'UninstallString' -Value $uninstCmd -Force
    Set-ItemProperty -Path $uninst -Name 'NoModify' -Value 1 -PropertyType DWord -Force
    Set-ItemProperty -Path $uninst -Name 'NoRepair' -Value 1 -PropertyType DWord -Force
} catch { }

if ($Launch) {
    Start-Process -FilePath $exe -WorkingDirectory $InstallDir
    Log "已启动程序"
}

Log "安装完成"
exit 0
