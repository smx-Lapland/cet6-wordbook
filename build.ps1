$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$metadata = Join-Path $env:WINDIR 'System32/WinMetadata'
$references = @('System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll','System.Runtime.WindowsRuntime.dll','System.Windows.Forms.dll','System.Drawing.dll','System.IO.Compression.dll') | ForEach-Object { '/r:' + (Join-Path $framework $_) }
$references += @('Windows.Data.winmd','Windows.Storage.winmd','Windows.Foundation.winmd') | ForEach-Object { '/r:' + (Join-Path $metadata $_) }
$output = New-Item -Path (Join-Path $PSScriptRoot 'build') -ItemType Directory -Force
$sources = @('Book.cs','Reader.cs','ReadingSurface.cs','ReaderCheck.cs','Practice.cs')
$resources = @('/resource:library.tsv,Library','/resource:practice.tsv,PracticeCards')
$resources += $sources | ForEach-Object { '/resource:' + $_ + ',Source.' + $_ }
Push-Location (Join-Path $PSScriptRoot 'src')
try {
    $exe = Join-Path $output.FullName '六级离线点读器.exe'
    & (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe ("/out:" + $exe) @references @resources @sources
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
} finally { Pop-Location }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '大学英语六级英汉词汇表（离线点读版）.pdf') -Destination $output.FullName
Write-Output $exe
