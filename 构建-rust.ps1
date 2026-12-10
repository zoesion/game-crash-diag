# 构建 Rust 采集 sidecar，并复制到安装目录。
# 依赖：Rust GNU 工具链 + rust-lld（不需要 MinGW 的 gcc）
$ErrorActionPreference = 'Stop'

$root = 'D:\AI_Work\game-crash-diag'
$rustRoot = 'C:\Program Files\Rust stable GNU 1.100'
$installDir = 'D:\Program Files\GameCrashDiag7'
$proj = Join-Path $root 'src-rust\sensor'

if (-not (Test-Path (Join-Path $rustRoot 'bin\cargo.exe'))) {
    throw "cargo 未找到: $rustRoot\bin\cargo.exe"
}

$env:Path = "$rustRoot\bin;$rustRoot\lib\rustlib\x86_64-pc-windows-gnu\bin;" + $env:Path
$env:CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER = "$rustRoot\lib\rustlib\x86_64-pc-windows-gnu\bin\rust-lld.exe"
$env:RUSTFLAGS = '-C link-self-contained=yes'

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
