
param([switch]$Quiet)

$ErrorActionPreference = 'Stop'

function Test-Admin {
    try {
        $id = [Security.Principal.WindowsIdentity]::GetCurrent()
        $p = New-Object Security.Principal.WindowsPrincipal($id)
        return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    } catch { return $false }
}

if (-not (Test-Admin)) {
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + $PSCommandPath + '"'))
    if ($Quiet) { $a += '-Quiet' }
    try {
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList $a -Verb RunAs -Wait -PassThru
        exit $p.ExitCode
    } catch {
        if (-not $Quiet) { Write-Host ('未获得管理员权限，未修改防火墙：' + $_.Exception.Message) }
        exit 1
    }
}

try {
    # 清掉本程序以前留下的规则，以及用户在弹窗里点“阻止”后 Windows 自动生成的 Block 规则
    $candidates = Get-NetFirewallRule -ErrorAction SilentlyContinue | Where-Object {
        $_.Direction -eq 'Inbound' -and (
            $_.Name -like 'GameCrashDiag7*' -or $_.DisplayName -like 'GameCrashDiag*' -or
            $_.DisplayName -like 'TCP Query User*' -or $_.DisplayName -like 'UDP Query User*')
    }
    foreach ($r in $candidates) {
        $ours = ($r.Name -like 'GameCrashDiag7*') -or ($r.DisplayName -like 'GameCrashDiag*')
        if (-not $ours) {
            try {
                $app = $r | Get-NetFirewallApplicationFilter -ErrorAction SilentlyContinue
                if ($app -and $app.Program -and ($app.Program -match 'GameCrashDiag7\.exe$')) { $ours = $true }
            } catch { }
        }
        if ($ours) { Remove-NetFirewallRule -Name $r.Name -ErrorAction SilentlyContinue }
    }
    Remove-NetFirewallRule -Name 'GameCrashDiag7-Web' -ErrorAction SilentlyContinue
    New-NetFirewallRule -Name 'GameCrashDiag7-Web' -DisplayName 'GameCrashDiag7-Web (9876-9877)' `
        -Direction Inbound -Action Allow -Protocol TCP -LocalPort 9876,9877 -Profile Any -Enabled True `
        -Description 'GameCrashDiag LAN web dashboard (9876/9877)' | Out-Null
    if (-not $Quiet) {
        Write-Host '已开放 Windows 防火墙 TCP 9876 / 9877（所有网络配置）。'
        Write-Host '手机与电脑在同一局域网时，可打开 http://<电脑IP>:9876/'
    }
    exit 0
} catch {
    if (-not $Quiet) { Write-Host ('设置防火墙失败：' + $_.Exception.Message) }
    exit 1
}
