# 构建 Rust 采集 sidecar，并复制到安装目录。
#
# 链接器优先级：
#   1. MinGW 的 gcc（winget 装的 WinLibs，或 PATH 里已有）
#   2. 没有 gcc 时退回 Rust 自带的 rust-lld + self-contained
$ErrorActionPreference = 'Stop'

$root = 'D:\AI_Work\game-crash-diag'
$rustRoot = 'C:\Program Files\Rust stable GNU 1.100'
$installDir = 'D:\Program Files\GameCrashDiag'
$proj = Join-Path $root 'src-rust\sensor'

if (-not (Test-Path (Join-Path $rustRoot 'bin\cargo.exe'))) {
    throw "cargo 未找到: $rustRoot\bin\cargo.exe"
}

# 找 MinGW
$gccDir = ''
$wingetRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
if (Test-Path $wingetRoot) {
    $libs = Get-ChildItem $wingetRoot -Directory -Filter 'BrechtSanders.WinLibs*' -ErrorAction SilentlyContinue |
            Select-Object -First 1
    if ($libs) {
        $candidate = Join-Path $libs.FullName 'mingw64\bin'
        if (Test-Path (Join-Path $candidate 'gcc.exe')) { $gccDir = $candidate }
    }
}
if (-not $gccDir) {
    $g = Get-Command gcc.exe -ErrorAction SilentlyContinue
    if ($g) { $gccDir = Split-Path $g.Source -Parent }
}

if ($gccDir) {
    $env:Path = "$gccDir;$rustRoot\bin;" + $env:Path
    Remove-Item Env:CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER -ErrorAction SilentlyContinue
    Remove-Item Env:RUSTFLAGS -ErrorAction SilentlyContinue
    Write-Output ("linker: gcc (" + $gccDir + ")")
} else {
    $env:Path = "$rustRoot\bin;$rustRoot\lib\rustlib\x86_64-pc-windows-gnu\bin;" + $env:Path
    $env:CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER = "$rustRoot\lib\rustlib\x86_64-pc-windows-gnu\bin\rust-lld.exe"
    $env:RUSTFLAGS = '-C link-self-contained=yes'
    Write-Output 'linker: rust-lld (no MinGW found)'
}

Push-Location $proj
try {
    & "$rustRoot\bin\cargo.exe" build --release
    if ($LASTEXITCODE -ne 0) { throw "cargo build 失败: $LASTEXITCODE" }
}
finally {
    Pop-Location
}

$exe = Join-Path $proj 'target\release\gcd-sensor.exe'
if (-not (Test-Path $exe)) { throw 'gcd-sensor.exe 没有生成' }

if (Test-Path $installDir) {
    Copy-Item $exe (Join-Path $installDir 'gcd-sensor.exe') -Force
    Write-Output ('built: ' + (Join-Path $installDir 'gcd-sensor.exe') + '  ' + [math]::Round((Get-Item $exe).Length / 1KB, 1) + ' KB')
} else {
    Write-Output ('built: ' + $exe + '  ' + [math]::Round((Get-Item $exe).Length / 1KB, 1) + ' KB')
}
