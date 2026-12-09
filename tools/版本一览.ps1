# 版本一览：把最近的 tag、日期和一句话说明列出来，方便回查。
#
# 用法：
#   powershell -File tools\版本一览.ps1
#   powershell -File tools\版本一览.ps1 -Count 15

param(
    [int]$Count = 12
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    $tags = git tag --list "v*" --sort=-v:refname | Select-Object -First $Count
    if (-not $tags) { throw "没有找到版本 tag" }

    Write-Host ""
    Write-Host ("  {0,-12} {1,-12} {2}" -f "版本", "日期", "说明") -ForegroundColor Cyan
    Write-Host ("  " + ("-" * 78))

    foreach ($t in $tags) {
        $date = (git log -1 --format=%ad --date=short $t).Trim()
        # tag 的注解优先，其次用提交标题
        $subject = (git tag -l --format='%(contents:subject)' $t).Trim()
        if (-not $subject) { $subject = (git log -1 --format=%s $t).Trim() }
        $subject = $subject -replace '^v[0-9.]+\s*[-–]\s*', ''
        if ($subject.Length -gt 52) { $subject = $subject.Substring(0, 52) + "…" }
        Write-Host ("  {0,-12} {1,-12} {2}" -f $t, $date, $subject)
    }
    Write-Host ""
    Write-Host "  规则：修错 PATCH+1，新功能 MINOR+1（补丁归零），数据格式变更 MAJOR+1"
    Write-Host ""
}
finally {
    Pop-Location
}
