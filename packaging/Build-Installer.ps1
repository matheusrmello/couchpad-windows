param(
    [Parameter(Mandatory)] [string] $Dotnet,
    [Parameter(Mandatory)] [string] $Iscc,
    [string] $Version,
    [switch] $SkipDownloadsCopy
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$Dotnet = (Resolve-Path -LiteralPath $Dotnet).Path
$Iscc = (Resolve-Path -LiteralPath $Iscc).Path
if (!$Version) {
    $Version = ([xml](Get-Content -Raw (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a numeric product version.' }

$work = Join-Path $root "artifacts\installer-$Version"
$build = Join-Path $work ([Guid]::NewGuid().ToString('N'))
$payload = Join-Path $build 'payload'
$rescue = Join-Path $build 'rescue'
$output = Join-Path $build 'output'
foreach ($project in @('App', 'Rescue')) {
    $destination = if ($project -eq 'App') { $payload } else { $rescue }
    & $Dotnet publish (Join-Path $root "src\CouchPad.$project\CouchPad.$project.csproj") -c Release -r win-x64 --self-contained true -o $destination --artifacts-path (Join-Path $build 'build') "-p:Version=$Version" -p:CouchPadInstallerPublish=true
    if ($LASTEXITCODE) { throw "Publish failed for $project." }
}

foreach ($suffix in @('exe','dll','deps.json','runtimeconfig.json')) {
    Copy-Item -LiteralPath (Join-Path $rescue "CouchPad.Rescue.$suffix") -Destination $payload
}
# The App drops its notifications ProjectReference when CouchPadInstallerPublish=true,
# so publish the helper explicitly into the payload. The App resolves it at
# notifications\CouchPad.Notifications.Windows.exe relative to its base directory.
$notifications = Join-Path $payload 'notifications'
& $Dotnet publish (Join-Path $root 'src\CouchPad.Notifications.Windows\CouchPad.Notifications.Windows.csproj') -c Release -r win-x64 --self-contained true -o $notifications --artifacts-path (Join-Path $build 'build') "-p:Version=$Version"
if ($LASTEXITCODE) { throw 'Publish failed for Notifications.' }
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $payload
foreach ($file in @('CouchPad.exe','coreclr.dll','hostfxr.dll','Localization\Strings.en.json','Localization\Strings.pt-BR.json')) {
    if (!(Test-Path -LiteralPath (Join-Path $payload $file) -PathType Leaf)) { throw "Missing payload file: $file" }
}
foreach ($file in @('CouchPad.Notifications.Windows.exe','couchpad.ico')) {
    if (!(Test-Path -LiteralPath (Join-Path $notifications $file) -PathType Leaf)) { throw "Missing notifications payload file: notifications\$file" }
}
# The installer payload ships no debug symbols: remove managed and native PDBs
# (including notifications\) and fail if any survive.
Get-ChildItem -LiteralPath $payload -Recurse -File -Filter '*.pdb' | Remove-Item -Force
$stalePdbs = @(Get-ChildItem -LiteralPath $payload -Recurse -File -Filter '*.pdb')
if ($stalePdbs.Count) { throw "Debug symbols were found in the payload: $($stalePdbs[0].FullName)" }
$preflight = Join-Path $build 'preflight'
& $Dotnet publish (Join-Path $root 'src\CouchPad.Rescue\CouchPad.Rescue.csproj') -c Release -r win-x64 --self-contained true -o $preflight --artifacts-path (Join-Path $build 'build') "-p:Version=$Version" -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
if ($LASTEXITCODE) { throw 'Publish failed for installer preflight.' }
Rename-Item -LiteralPath (Join-Path $preflight 'CouchPad.Rescue.exe') -NewName 'CouchPad.InstallCheck.exe'
& $Iscc "/DPayload=$payload" "/DOutput=$output" "/DVersion=$Version" "/DPreflight=$(Join-Path $preflight 'CouchPad.InstallCheck.exe')" (Join-Path $PSScriptRoot 'CouchPad.iss')
if ($LASTEXITCODE) { throw 'Inno Setup compilation failed.' }
$setup = Join-Path $output "CouchPad-Setup-$Version-win-x64.exe"
Get-FileHash -LiteralPath $setup -Algorithm SHA256
if (!$SkipDownloadsCopy) {
    & (Join-Path $PSScriptRoot 'Copy-InstallerToDownloads.ps1') -Installer $setup
}
