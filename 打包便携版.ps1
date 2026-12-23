# 打包便携版：解压到任意目录，双击 GameCrashDiag7.exe 即可，数据写在同目录的 data\ 和 logs\。
# 用法：powershell -File 打包便携版.ps1
$ErrorActionPreference = 'Stop'
$root = 'D:\AI_Work\game-crash-diag'
$install = 'D:\Program Files\GameCrashDiag7'
$dist = Join-Path $root 'dist'
$stage = Join-Path $env:TEMP 'gcd-portable'

# 版本号：从 MainForm.cs 的 AppVersion 读
$src = Get-Content (Join-Path $root 'src\MainForm.cs') -Raw -Encoding UTF8
$m = [regex]::Match($src, 'AppVersion\s*=\s*"([^"]+)"')
if (-not $m.Success) { throw 'cannot read AppVersion' }
$ver = $m.Groups[1].Value

New-Item -ItemType Directory -Force -Path $dist | Out-Null
Remove-Item $stage -Recurse -Force -EA 0
New-Item -ItemType Directory -Force -Path $stage | Out-Null

$exe = Join-Path $root 'build\GameCrashDiag7.exe'
if (-not (Test-Path $exe)) { $exe = Join-Path $install 'GameCrashDiag7.exe' }
Copy-Item $exe $stage -Force

$sensor = Join-Path $install 'gcd-sensor.exe'
if (Test-Path $sensor) { Copy-Item $sensor $stage -Force }
else {
    $sensor2 = Join-Path $root 'build\gcd-sensor.exe'
    if (Test-Path $sensor2) { Copy-Item $sensor2 $stage -Force }
}

foreach ($f in 'app.ico', 'README.md', 'README.en.md', 'LICENSE', 'open-web-ports.ps1', 'open-web-ports.cmd') {
    $p = Join-Path $root $f
    if (Test-Path $p) { Copy-Item $p $stage -Force }
}

# 语言文件
$langDst = Join-Path $stage 'lang'
New-Item -ItemType Directory -Force -Path $langDst | Out-Null
Get-ChildItem (Join-Path $root 'lang') -Filter '*.txt' -File | Copy-Item -Destination $langDst -Force
Get-ChildItem (Join-Path $root 'lang') -Filter '*.ini' -File | Copy-Item -Destination $langDst -Force -EA 0

# 第三方 DLL
if (Test-Path (Join-Path $install 'thirdparty')) {
    Copy-Item (Join-Path $install 'thirdparty') (Join-Path $stage 'thirdparty') -Recurse -Force
}

# 错误码表（只带 txt，不带用户数据）
$dataDst = Join-Path $stage 'data'
New-Item -ItemType Directory -Force -Path $dataDst | Out-Null
if (Test-Path (Join-Path $install 'data')) {
    Get-ChildItem (Join-Path $install 'data') -Filter 'error-codes*.txt' -File | Copy-Item -Destination $dataDst -Force
}

# 说明文件
$note = @"
GameCrashDiag 便携版 $ver

用法：
1. 把整个文件夹解压到任意位置（不要放在 Program Files 里，否则写不了数据）
2. 双击 GameCrashDiag7.exe
3. 数据保存在本文件夹的 data\ 和 logs\，删除文件夹即完全卸载

说明：
- 与安装版的区别：不写注册表、不建计划任务、不开机自启（提权助手需手动触发一次）
- 显卡锁频/CPU 功耗限制需要管理员权限，首次使用会请求提权
- 端口/语言等设置都在 data\ 里，可随文件夹一起备份
"@
$note | Set-Content (Join-Path $stage '便携版说明.txt') -Encoding UTF8

$zip = Join-Path $dist ("GameCrashDiag7-" + $ver + "-portable.zip")
Remove-Item $zip -Force -EA 0
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force -EA 0

Write-Output ("portable: " + $zip + "  " + [math]::Round((Get-Item $zip).Length / 1KB, 1) + " KB")


