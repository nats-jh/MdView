param(
 [string]$LegacyExe = 'out/MdView.exe',
 [string]$ReleaseExe = 'out/release-1.0.1/MdView.exe'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$legacyPath = (Resolve-Path -LiteralPath (Join-Path $root $LegacyExe)).Path
$releasePath = (Resolve-Path -LiteralPath (Join-Path $root $ReleaseExe)).Path
$legacyVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($legacyPath).FileVersion
$releaseVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($releasePath).FileVersion
if ([Version]$legacyVersion -ge [Version]$releaseVersion) { throw '실제 구버전 exe를 지정해야 합니다.' }
$static = [Reflection.BindingFlags]'Static,NonPublic'
$instance = [Reflection.BindingFlags]'Instance,NonPublic'
$token = [Threading.CancellationToken]::None
$oldAssembly = [Reflection.Assembly]::LoadFile($legacyPath)
$oldUpdater = $oldAssembly.GetType('MdView.Updater',$true)
$release = $oldUpdater.GetMethod('Check',$static).Invoke($null,[object[]]@($token))
if ($null -eq $release) { throw '구버전 업데이트 코드가 새 릴리스를 찾지 못했습니다.' }
$version = $release.GetType().GetField('Version',$instance).GetValue($release)
$expectedHash = $release.GetType().GetField('Hash',$instance).GetValue($release)
$download = $oldUpdater.GetMethod('Download',$static).Invoke($null,[object[]]@($release,$token))
$downloadHash = (Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToLowerInvariant()
$localHash = (Get-FileHash -LiteralPath $releasePath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($downloadHash -ne $expectedHash -or $downloadHash -ne $localHash) { throw '공개 배포 파일과 로컬 검증 파일의 SHA256이 다릅니다.' }
$newAssembly = [Reflection.Assembly]::LoadFile($releasePath)
$newUpdater = $newAssembly.GetType('MdView.Updater',$true)
$current = $newUpdater.GetMethod('Check',$static).Invoke($null,[object[]]@($token))
if ($null -ne $current) { throw '최신 버전이 다시 업데이트 대상으로 반환되었습니다.' }
[PSCustomObject]@{
 LegacyVersion = $legacyVersion
 PublishedVersion = $version
 DownloadBytes = (Get-Item -LiteralPath $download).Length
 HashMatched = $true
 CurrentVersionReportsLatest = $true
} | ConvertTo-Json -Compress
