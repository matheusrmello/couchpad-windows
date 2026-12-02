<#
.SYNOPSIS
Builds, hashes and optionally publishes a CouchPad release.

.PARAMETER Gh
Path to gh.exe. Defaults to "gh" (PATH); use an absolute path when GitHub CLI
is installed outside PATH.

.DESCRIPTION
The script refuses to build from a dirty worktree, with a version different
from Directory.Build.props, or with an existing tag. -Publish additionally
requires -Channel, an authenticated gh, and the main branch. Use -DryRun to
validate the inputs and print the steps without building, tagging, pushing or
publishing.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidatePattern('^\d+\.\d+\.\d+$')] [string] $Version,
    [Parameter(Mandatory)] [string] $Dotnet,
    [Parameter(Mandatory)] [string] $Iscc,
    [ValidateSet('prerelease', 'stable')] [string] $Channel,
    [string] $Gh = 'gh',
    [switch] $NoBuild,
    [switch] $Publish,
    [switch] $DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$git = (Get-Command git -ErrorAction Stop).Source

function Resolve-Tool([string] $Path, [string] $Label) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "$Label not found: $Path"
    }
    return (Resolve-Path -LiteralPath $Path).Path
}

function Resolve-Gh([string] $Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) {
        return (Resolve-Path -LiteralPath $Path).Path
    }
    $command = Get-Command $Path -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }
    throw "gh not found: $Path. Pass -Gh with the gh.exe path or add it to PATH."
}

function Get-PropsVersion {
    $propsPath = Join-Path $root 'Directory.Build.props'
    if (!(Test-Path -LiteralPath $propsPath -PathType Leaf)) {
        throw "Directory.Build.props not found: $propsPath"
    }
    [xml] $props = Get-Content -Raw -LiteralPath $propsPath
    $value = @(
        $props.Project.PropertyGroup |
            ForEach-Object { $_.Version } |
            Where-Object { $_ } |
            Select-Object -First 1
    )
    if ($value.Count -eq 0) {
        throw 'Directory.Build.props has no Version.'
    }
    return [string] $value[0]
}

function Assert-CleanWorktree {
    $status = & $git -C $root status --porcelain --untracked-files=normal
    if ($LASTEXITCODE -ne 0) {
        throw 'git status failed.'
    }
    if (@($status).Count -gt 0) {
        throw "Git worktree is not clean:`n$($status -join "`n")"
    }
}

function Assert-TagAbsent {
    & $git -C $root rev-parse -q --verify "refs/tags/v$Version" *> $null
    if ($LASTEXITCODE -eq 0) {
        throw "Tag v$Version already exists."
    }
}

function Get-Installer {
    $folder = Join-Path $root "artifacts\installer-$Version"
    if (!(Test-Path -LiteralPath $folder -PathType Container)) {
        throw "Installer artifacts not found for ${Version}: $folder"
    }
    $matches = @(
        Get-ChildItem -LiteralPath $folder -Recurse -File -Filter "CouchPad-Setup-$Version-win-x64.exe" |
            Sort-Object LastWriteTime -Descending
    )
    if ($matches.Count -eq 0) {
        throw "Installer not found for $Version under $folder"
    }
    return $matches[0]
}

function Write-ShaFile($Installer) {
    $hash = (Get-FileHash -LiteralPath $Installer.FullName -Algorithm SHA256).Hash
    $shaFile = "$($Installer.FullName).sha256"
    $line = "$hash  $($Installer.Name)`r`n"
    [IO.File]::WriteAllText($shaFile, $line, [Text.Encoding]::ASCII)
    return [pscustomobject]@{
        Installer = $Installer.FullName
        Bytes = $Installer.Length
        SHA256 = $hash
        ShaFile = $shaFile
    }
}

function Assert-PublishInputs([string] $GhPath) {
    if (!$Channel) {
        throw '-Publish requires -Channel prerelease or -Channel stable.'
    }
    & $GhPath auth status *> $null
    if ($LASTEXITCODE -ne 0) {
        throw "gh is not authenticated at $GhPath. Run gh auth login before publishing."
    }
    $branch = (& $git -C $root rev-parse --abbrev-ref HEAD).Trim()
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not read the current git branch.'
    }
    if ($branch -ne 'main') {
        throw "Publish must run on main; current branch is $branch."
    }
    if (!(Test-Path -LiteralPath (Join-Path $root "docs\release-notes-$Version.md") -PathType Leaf)) {
        throw "Release notes not found: docs\release-notes-$Version.md"
    }
}

$dotnet = Resolve-Tool $Dotnet 'dotnet'
$iscc = Resolve-Tool $Iscc 'ISCC'
$propsVersion = Get-PropsVersion

Assert-CleanWorktree
Assert-TagAbsent

if ($propsVersion -ne $Version) {
    if ($DryRun) {
        Write-Host "DryRun: requested $Version differs from Directory.Build.props ($propsVersion); skipping the version-match check."
    }
    else {
        throw "Directory.Build.props is $propsVersion, not $Version."
    }
}

$ghPath = $null
if ($Publish) {
    if (!$Channel) {
        throw '-Publish requires -Channel prerelease or -Channel stable.'
    }
    $ghPath = Resolve-Gh $Gh
    Assert-PublishInputs $ghPath
}

$channelLabel = if ($Channel) { $Channel } else { '(not set)' }
Write-Host "CouchPad release $Version"
Write-Host "Channel: $channelLabel"
Write-Host "Build: $(if ($NoBuild) { 'skipped (-NoBuild)' } else { 'Build-Installer.ps1' })"
Write-Host "Publish: $(if ($Publish) { 'yes' } else { 'no' })"
Write-Host "gh: $(if ($Publish) { $ghPath } else { '(not needed)' })"
Write-Host "DryRun: $(if ($DryRun) { 'yes' } else { 'no' })"

if ($DryRun -and $NoBuild) {
    $existing = Get-Installer
    $existingHash = (Get-FileHash -LiteralPath $existing.FullName -Algorithm SHA256).Hash
    Write-Host "Would use installer: $($existing.FullName) ($($existing.Length) bytes, SHA-256 $existingHash)"
}

if ($DryRun) {
    if (!$NoBuild) {
        Write-Host "Would run: packaging\Build-Installer.ps1 -Dotnet $dotnet -Iscc $iscc -Version $Version -SkipDownloadsCopy"
        Write-Host 'Would find the new installer under artifacts\installer-<version>, write its .sha256, and report bytes/SHA-256.'
    }
    if ($Publish) {
        Write-Host "Would create annotated tag v$Version, push main and the tag, and run gh release create with docs\release-notes-$Version.md."
    }
    Write-Host 'DryRun OK. No build, tag, push or release was executed.'
    return
}

$installer = $null
if ($NoBuild) {
    $installer = Get-Installer
}
else {
    $folder = Join-Path $root "artifacts\installer-$Version"
    $before = @()
    if (Test-Path -LiteralPath $folder -PathType Container) {
        $before = @(Get-ChildItem -LiteralPath $folder -Recurse -File -Filter "CouchPad-Setup-$Version-win-x64.exe" | ForEach-Object FullName)
    }

    & (Join-Path $PSScriptRoot 'Build-Installer.ps1') -Dotnet $dotnet -Iscc $iscc -Version $Version -SkipDownloadsCopy
    if (-not $?) {
        throw 'Build-Installer.ps1 failed.'
    }

    $new = @(
        Get-ChildItem -LiteralPath $folder -Recurse -File -Filter "CouchPad-Setup-$Version-win-x64.exe" |
            Where-Object { $before -notcontains $_.FullName } |
            Sort-Object LastWriteTime -Descending
    )
    if ($new.Count -eq 0) {
        throw "Build finished but the $Version installer was not found under $folder"
    }
    $installer = $new[0]
}

$result = Write-ShaFile $installer
Write-Host "Installer: $($result.Installer)"
Write-Host "Bytes: $($result.Bytes)"
Write-Host "SHA-256: $($result.SHA256)"
Write-Host "SHA-256 file: $($result.ShaFile)"

if ($Publish) {
    Assert-TagAbsent
    & $git -C $root tag -a "v$Version" -m "CouchPad $Version"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not create tag v$Version."
    }
    & $git -C $root push origin main
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not push main.'
    }
    & $git -C $root push origin "v$Version"
    if ($LASTEXITCODE -ne 0) {
        throw "Could not push tag v$Version."
    }

    $notes = Join-Path $root "docs\release-notes-$Version.md"
    $releaseArgs = @(
        'release', 'create', "v$Version",
        $result.Installer, $result.ShaFile,
        '--title', "CouchPad $Version",
        '--notes-file', $notes,
        '--verify-tag'
    )
    if ($Channel -eq 'prerelease') {
        $releaseArgs += '--prerelease'
    }
    else {
        $releaseArgs += '--latest'
    }
    & $ghPath @releaseArgs
    if ($LASTEXITCODE -ne 0) {
        throw "gh release create failed for v$Version."
    }
    Write-Host "Published v$Version ($Channel)."
}

[pscustomobject]@{
    Version = $Version
    Installer = $result.Installer
    Bytes = $result.Bytes
    SHA256 = $result.SHA256
    ShaFile = $result.ShaFile
    Published = [bool] $Publish
}
