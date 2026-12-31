[CmdletBinding()]
param(
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$appVersionPath = Join-Path $root 'AppVersion.cs'
$projectPath = Join-Path $root 'SingAlong.Mobile.csproj'
$manifestPath = Join-Path $root 'Package.appxmanifest'

$appVersionText = [IO.File]::ReadAllText($appVersionPath)
$currentMatch = [regex]::Match($appVersionText, 'Current\s*=\s*"(?<version>\d+\.\d+\.\d+)"')
$buildMatch = [regex]::Match($appVersionText, 'Build\s*=\s*(?<build>\d+)')
if (-not $currentMatch.Success -or -not $buildMatch.Success) {
    throw '找不到 AppVersion.cs 的 Current 或 Build。'
}

$current = [Version]::Parse($currentMatch.Groups['version'].Value)
$next = if ([string]::IsNullOrWhiteSpace($Version)) {
    [Version]::new($current.Major, $current.Minor, $current.Build + 1)
} else {
    [Version]::Parse($Version)
}
if ($next -le $current) {
    throw "新版本 $next 必須大於目前版本 $current。"
}

$nextText = "$($next.Major).$($next.Minor).$($next.Build)"
$nextBuild = [int]$buildMatch.Groups['build'].Value + 1

$appVersionText = [regex]::Replace($appVersionText, '(Current\s*=\s*")\d+\.\d+\.\d+("\s*;)', "`${1}$nextText`${2}", 1)
$appVersionText = [regex]::Replace($appVersionText, '(Build\s*=\s*)\d+', "`${1}$nextBuild", 1)
[IO.File]::WriteAllText($appVersionPath, $appVersionText, [Text.UTF8Encoding]::new($false))

$projectText = [IO.File]::ReadAllText($projectPath)
$projectText = [regex]::Replace($projectText, '(<ApplicationDisplayVersion>)\d+\.\d+\.\d+(</ApplicationDisplayVersion>)', "`${1}$nextText`${2}", 1)
$projectText = [regex]::Replace($projectText, '(<ApplicationVersion>)\d+(</ApplicationVersion>)', "`${1}$nextBuild`${2}", 1)
[IO.File]::WriteAllText($projectPath, $projectText, [Text.UTF8Encoding]::new($false))

$manifestText = [IO.File]::ReadAllText($manifestPath)
$manifestText = [regex]::Replace($manifestText, '(<Identity\b[^>]*\bVersion=")\d+\.\d+\.\d+\.\d+("[^>]*>)', "`${1}$nextText.0`${2}", 1)
[IO.File]::WriteAllText($manifestPath, $manifestText, [Text.UTF8Encoding]::new($false))

Write-Output "版本已由 $current 更新為 $nextText；Build $nextBuild。"
