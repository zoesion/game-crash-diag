param(
    [string]$Root = 'D:\AI_Work\game-crash-diag',
    [string]$OutDir = 'D:\Program Files\GameCrashDiag'
)
$ErrorActionPreference = 'Stop'
$root = $Root
$src = Join-Path $root 'src'
$outDir = $OutDir
$stageDir = Join-Path $root 'build'
# 优先用 Roslyn（C# 7.3）；找不到就回退到系统自带的 C# 5 编译器
$roslyn = Join-Path $root 'tools\roslyn\csc.exe'
$csc = if (Test-Path $roslyn) { $roslyn } else { Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe' }
$langVersion = if (Test-Path $roslyn) { '7.3' } else { '5' }
if (-not (Test-Path $csc)) { throw 'csc.exe not found' }
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }

$files = (Get-ChildItem $src -Filter '*.cs' | ForEach-Object { '"' + $_.FullName + '"' }) -join ' '
$argLine = @(
    '/nologo',
    ('/langversion:' + $langVersion),
    '/codepage:65001',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    ('/out:' + (Join-Path $stageDir 'GameCrashDiag.exe')),
    ('/win32icon:' + (Join-Path $root 'app.ico')),
    ('/win32manifest:"' + (Join-Path $root 'src\app.manifest') + '"'),
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Management.dll',
      ('/reference:"' + (Join-Path $root 'thirdparty\lhm\LibreHardwareMonitorLib.dll') + '"'),
      ('/reference:"' + (Join-Path $root 'thirdparty\lhm\HidSharp.dll') + '"'),
    $files
) -join ' '

$outFile = Join-Path $env:TEMP 'csc.out'
$errFile = Join-Path $env:TEMP 'csc.err'
if (-not (Test-Path $stageDir)) { New-Item -ItemType Directory -Force -Path $stageDir | Out-Null }
$proc = Start-Process -FilePath $csc -ArgumentList $argLine -WorkingDirectory $stageDir -NoNewWindow -Wait -PassThru -RedirectStandardOutput $outFile -RedirectStandardError $errFile
$stdout = Get-Content $outFile -ErrorAction SilentlyContinue
$stderr = Get-Content $errFile -ErrorAction SilentlyContinue
if ($stdout) { $stdout | Where-Object { $_ -notmatch '^\s*$' } | Select-Object -First 20 | ForEach-Object { '  ' + $_ } }
if ($stderr) { $stderr | Where-Object { $_ -notmatch '^\s*$' } | Select-Object -First 20 | ForEach-Object { '  ' + $_ } }
Write-Output ('exit code: ' + $proc.ExitCode)

$stageExe = Join-Path $stageDir 'GameCrashDiag.exe'
if ((Test-Path $stageExe) -and $proc.ExitCode -eq 0) {
    $exe = Join-Path $outDir 'GameCrashDiag.exe'
    try {
        Copy-Item $stageExe $exe -Force
        Write-Output ('built: ' + $exe + '  ' + [math]::Round((Get-Item $exe).Length / 1KB, 1) + ' KB')
    } catch {
        Write-Output ('compiled, but copy failed (app running?): ' + $_.Exception.Message)
    }
} else {
    Write-Output 'FAILED: no exe'
}
