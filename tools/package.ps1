$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path $PSScriptRoot -Parent
$outputDirectory = if ($args.Length -gt 0) { $args[0] } else { 'out' }
$out = Join-Path $root $outputDirectory
$exe = Join-Path $out 'MdView.exe'
if ((Get-Item -LiteralPath $exe).Length -gt 512000) { throw '실행 파일이 목표 크기 500KB를 넘었습니다.' }
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
$releaseVersion = [Version]$version
$archivePath = Join-Path $out ("MdView-{0}.{1}.{2}.zip" -f $releaseVersion.Major,$releaseVersion.Minor,$releaseVersion.Build)
$stream = [IO.File]::Open($archivePath,[IO.FileMode]::Create)
$zip = New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create)
try {
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$exe,'MdView.exe') | Out-Null
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root '사용법.txt'),'사용법.txt') | Out-Null
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $root 'examples\예시.md'),'예시.md') | Out-Null
} finally { $zip.Dispose();$stream.Dispose() }
$hash = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $out 'MdView.exe.sha256'),"$hash  MdView.exe`r`n",[Text.Encoding]::ASCII)
Write-Host "배포 ZIP: $archivePath"
