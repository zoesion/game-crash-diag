# 版本号建议：按"改动了多少"给下一次发版一个参考，而不是拍脑袋。
#
# 规则（与 docs\发布流程.md 一致）：
#   用户能感知的行为变化                    -> MINOR +1（v7.86.3 -> v7.87.0）
#   其余（修 bug、文案、翻译、边缘情况）    -> PATCH +1（v7.86.0 -> v7.86.1）
#
# 用法：
#   powershell -File tools\版本建议.ps1
#   powershell -File tools\版本建议.ps1 -Base v7.85.1

param(
    [string]$Base = "",
    [int]$MinorLines = 1500,
    [int]$MinorCommits = 8
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    if (-not $Base) {
        # 取最新的版本 tag 作为基准
        $tags = git tag --list "v*" --sort=-v:refname
        if (-not $tags) { throw "没有找到版本 tag" }
        $Base = ($tags | Select-Object -First 1).Trim()
    }

    $range = "$Base..HEAD"
    $commits = [int](git rev-list --count $range)
    $short = git diff --shortstat $range
    $insert = 0; $delete = 0
    if ($short -match '(\d+) insertions?') { $insert = [int]$Matches[1] }
    if ($short -match '(\d+) deletions?')  { $delete = [int]$Matches[1] }
    $lines = $insert + $delete

    # 解析基准版本：v7.85.1 -> 7,85,1；v7.85 -> 7,85,0
    $v = $Base.TrimStart('v','V')
    $parts = $v.Split('.')
    $major = [int]$parts[0]
    $minor = [int]$parts[1]
    if ($parts.Length -ge 3) { $patch = [int]$parts[2] } else { $patch = 0 }

    $reason = @()
    $bumpMinor = $false
    if ($lines -ge $MinorLines) { $bumpMinor = $true; $reason += "改动 $lines 行 ≥ $MinorLines" }
    if ($commits -ge $MinorCommits) { $bumpMinor = $true; $reason += "提交 $commits 个 ≥ $MinorCommits" }
    if ($patch -ge 9) { $bumpMinor = $true; $reason += "补丁号已到 $patch" }

    if ($bumpMinor) {
        $next = "v{0}.{1:00}.0" -f $major, ($minor + 1)
        $kind = "小版本"
    } else {
        $next = "v{0}.{1:00}.{2}" -f $major, $minor, ($patch + 1)
        $kind = "补丁"
    }

    Write-Host ""
    Write-Host "  基准版本 : $Base" -ForegroundColor Cyan
    Write-Host "  提交数量 : $commits"
    Write-Host "  改动行数 : +$insert / -$delete  (合计 $lines)"
    if ($reason.Count -gt 0) { Write-Host "  触发原因 : $($reason -join '；')" -ForegroundColor Yellow }
    Write-Host ""
    Write-Host "  建议版本 : $next  ($kind)" -ForegroundColor Green
    Write-Host ""
    Write-Host "  提醒：用户能感知的功能变化仍然应该走小版本，别只看行数。"
    Write-Host ""
}
finally {
    Pop-Location
}
