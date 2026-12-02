<#
.SYNOPSIS
Builds, hashes and optionally publishes a CouchPad release.

.PARAMETER Gh
Path to gh.exe. Defaults to "gh" (PATH); use an absolute path when GitHub CLI
is installed outside PATH.

.DESCRIPTION
The script refuses to build when tracked files are modified, when any untracked
path other than docs/openbot-team.md exists, with a version different from
Directory.Build.props, or with an existing tag.

-Publish additionally requires -Channel, an authenticated gh, the main branch
fast-forwarded to origin/main, and no existing release. The script pushes main,
creates and pushes the annotated tag, then creates the GitHub release. If the
release fails after the tag push, it deletes the remote and local tag; a failed
tag cleanup is reported as an error with the manual commands. Use -DryRun to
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
    # Only the user's untracked docs/openbot-team.md is allowed. Any tracked
    # change or any other untracked path blocks the release.
    $status = @(& $git -C $root status --porcelain --untracked-files=normal)
    if ($LASTEXITCODE -ne 0) {
        throw 'git status failed.'
    }
    $blocking = @($status | Where-Object { $_ -ne '?? docs/openbot-team.md' })
    if ($blocking.Count -gt 0) {
        throw "Release blocked by worktree changes; only untracked docs/openbot-team.md is allowed:`n$($blocking -join "`n")"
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
    # Windows PowerShell 5.1 promotes native stderr to a terminating error under
    # ErrorActionPreference=Stop; probe with Continue and trust only the exit code.
    $previousEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $GhPath auth status *> $null
    $authExit = $LASTEXITCODE
    $ErrorActionPreference = $previousEap
    if ($authExit -ne 0) {
        throw "gh is not authenticated at $GhPath. Run gh auth login before publishing."
    }
    $branch = (& $git -C $root rev-parse --abbrev-ref HEAD).Trim()
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not read the current git branch.'
    }
    if ($branch -ne 'main') {
        throw "Publish must run on main; current branch is $branch."
    }

    & $git -C $root fetch origin
    if ($LASTEXITCODE -ne 0) {
        throw 'git fetch origin failed.'
    }
    $localMain = (& $git -C $root rev-parse main).Trim()
    $remoteMain = (& $git -C $root rev-parse origin/main).Trim()
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not compare main with origin/main.'
    }
    if ($localMain -ne $remoteMain) {
        throw "main is not synchronized with origin/main ($localMain vs $remoteMain)."
    }

    $remoteTag = @(& $git -C $root ls-remote --tags origin "refs/tags/v$Version")
    if ($LASTEXITCODE -ne 0) {
        throw 'Could not query remote tags.'
    }
    if ($remoteTag.Count -gt 0) {
        throw "Remote tag v$Version already exists."
    }

    if (!(Test-Path -LiteralPath (Join-Path $root "docs\release-notes-$Version.md") -PathType Leaf)) {
        throw "Release notes not found: docs\release-notes-$Version.md"
    }

    $previousEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $GhPath release view "v$Version" *> $null
    $releaseExists = $LASTEXITCODE -eq 0
    $ErrorActionPreference = $previousEap
    if ($releaseExists) {
        throw "Release v$Version already exists."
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
        Write-Host "Would push main, create and push annotated tag v$Version, then run gh release create with docs\release-notes-$Version.md."
        Write-Host "If gh release create fails, would delete the remote and local tag v$Version."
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
    $tag = "v$Version"
    $tagCreated = $false
    $tagPushed = $false

    try {
        # Push main first so the tag never points to an unpublished commit.
        & $git -C $root push origin main
        if ($LASTEXITCODE -ne 0) {
            throw 'Could not push main.'
        }

        Assert-TagAbsent
        & $git -C $root tag -a $tag -m "CouchPad $Version"
        if ($LASTEXITCODE -ne 0) {
            throw "Could not create tag $tag."
        }
        $tagCreated = $true

        & $git -C $root push origin $tag
        if ($LASTEXITCODE -ne 0) {
            throw "Could not push tag $tag."
        }
        $tagPushed = $true

        $notes = Join-Path $root "docs\release-notes-$Version.md"
        $releaseArgs = @(
            'release', 'create', $tag,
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
        $previousEap = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        & $ghPath @releaseArgs
        $ghExit = $LASTEXITCODE
        $ErrorActionPreference = $previousEap
        if ($ghExit -ne 0) {
            throw "gh release create failed for $tag."
        }
        Write-Host "Published $tag ($Channel)."
    }
    catch {
        $releaseError = $_
        $cleanupErrors = @()
        if ($tagPushed) {
            & $git -C $root push origin ":refs/tags/$tag" *> $null
            if ($LASTEXITCODE -ne 0) {
                $cleanupErrors += "git push origin :refs/tags/$tag"
            }
        }
        if ($tagCreated) {
            & $git -C $root tag -d $tag *> $null
            if ($LASTEXITCODE -ne 0) {
                $cleanupErrors += "git tag -d $tag"
            }
        }
        if ($cleanupErrors.Count -gt 0) {
            $manual = $cleanupErrors -join '; '
            throw "Release $tag failed and tag cleanup also failed. Original error: $($releaseError.Exception.Message). Run manually: $manual"
        }
        throw $releaseError
    }
}

[pscustomobject]@{
    Version = $Version
    Installer = $result.Installer
    Bytes = $result.Bytes
    SHA256 = $result.SHA256
    ShaFile = $result.ShaFile
    Published = [bool] $Publish
}
