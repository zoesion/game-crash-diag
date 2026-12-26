# 上传安装包/便携版到 VirusTotal，并打印结果链接。
# 用法：
#   $env:VIRUSTOTAL_API_KEY = "你的免费 API key"
#   powershell -File tools\virustotal-scan.ps1 -File dist\GameCrashDiag-v7.94.5-setup.exe
# 免费 key：https://www.virustotal.com/gui/my-apikey （注册后可见，限额 4 次/分钟）
param(
    [Parameter(Mandatory = $true)][string]$File
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $File)) { throw "找不到文件: $File" }
if (-not $env:VIRUSTOTAL_API_KEY) { throw '请先设置 $env:VIRUSTOTAL_API_KEY' }

$hash = (Get-FileHash $File -Algorithm SHA256).Hash.ToLower()
Write-Output ("SHA-256: " + $hash)
Write-Output ("VT 链接: https://www.virustotal.com/gui/file/" + $hash)

$sizeMb = [math]::Round((Get-Item $File).Length / 1MB, 2)
if ($sizeMb -gt 32) {
    Write-Output ("文件 {0} MB 超过直接上传上限（32 MB），请用 VT 网页上传后按上面的哈希查看。" -f $sizeMb)
    return
}

$resp = & curl.exe -s -X POST "https://www.virustotal.com/api/v3/files" `
    -H "x-apikey: $($env:VIRUSTOTAL_API_KEY)" `
    -F "file=@$File" 2>&1
try {
    $j = $resp | ConvertFrom-Json
    if ($j.data.id) {
        Write-Output ("已提交，分析 ID: " + $j.data.id)
        Write-Output "等 1~2 分钟后用上面的 VT 链接查看多引擎结果。"
    } else {
        Write-Output ("提交返回: " + $resp)
    }
} catch {
    Write-Output ("解析返回失败: " + $resp)
}
