[CmdletBinding()]
param(
    [string]$Version,
    [ValidateSet("win-x64","win-arm64","win-x86")]
    [string]$Runtime = "win-x64",
    [string]$RuntimeVersion = "10.0.15",
    [switch]$Offline,
    [switch]$NoRestore
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'src\TranSnowCasement\TranSnowCasement.csproj'
if (!$Version) {
    [xml]$metadata = Get-Content -LiteralPath $project -Raw -Encoding UTF8
    $Version = $metadata.Project.PropertyGroup.Version
}
if ($Version -notmatch '^v?[0-9]+(?:\.[0-9]+){0,2}$') { throw "Invalid version: $Version" }
$numeric = $Version.TrimStart('v','V')
while ($numeric.Split('.').Length -lt 3) { $numeric += '.0' }
$label = "v$numeric"
$artifacts = Join-Path $root 'artifacts'
foreach ($part in @('', 'publish', 'releases', '.work')) {
    $dir = [IO.Directory]::CreateDirectory((Join-Path $artifacts $part))
    if ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Expected a real directory: $dir" }
}
$publish = Join-Path $artifacts "publish\$label"
$archive = Join-Path $artifacts "releases\TranSnowCasement-$label-$Runtime.zip"
foreach ($target in @($publish,$archive,"$archive.sha256")) {
    if (Test-Path -LiteralPath $target) { throw "Release path already exists: $target. Choose a new version." }
}
$work = Join-Path $artifacts '.work'
$job = Join-Path $work ("publish-" + [guid]::NewGuid().ToString('N'))
$output = Join-Path $job 'app'
[void][IO.Directory]::CreateDirectory($output)
$arguments = @('publish',$project,'-c','Release','-r',$Runtime,'--self-contained','true',
    "-p:RuntimeFrameworkVersion=$RuntimeVersion",'-p:PublishSingleFile=true','-p:EnableCompressionInSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',"-p:Version=$numeric","-p:FileVersion=$numeric",
    "-p:AssemblyVersion=$numeric",'-o',$output)
if ($NoRestore) { $arguments += '--no-restore' }
elseif ($Offline) {
    $arguments += @('--source',(Join-Path $work 'NuGet依赖'),'-p:NuGetAudit=false')
    $feed = Join-Path $work '离线还原源'
    if (Test-Path -LiteralPath $feed) { $arguments += @('--source',$feed) }
}
# Restore the caller environment even when the build fails.
$script = Join-Path $PSScriptRoot 'build-local-environment.ps1'
$old = @{}
foreach ($key in 'TEMP','TMP','DOTNET_CLI_HOME','DOTNET_CLI_TELEMETRY_OPTOUT','DOTNET_NOLOGO','NUGET_PACKAGES','NUGET_HTTP_CACHE_PATH','ArtifactsPath','APPDATA','LOCALAPPDATA','DOTNET_BUNDLE_EXTRACT_BASE_DIR','MSBUILDDISABLENODEREUSE') {
    $old[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
}
try {
    . $script
    & dotnet @arguments
    if ($LASTEXITCODE) { throw "dotnet publish failed ($LASTEXITCODE)" }
    $exe = Join-Path $output 'TranSnow Casement.exe'
    Rename-Item -LiteralPath (Join-Path $output 'TranSnowCasement.exe') -NewName 'TranSnow Casement.exe'
    $symbols = Join-Path $output 'TranSnowCasement.pdb'
    if (Test-Path -LiteralPath $symbols) { Rename-Item -LiteralPath $symbols -NewName 'TranSnow Casement.pdb' }
    if ((Get-Item -LiteralPath $exe).Length -eq 0 -or (Get-ChildItem $output -Force | Where-Object { $_.PSIsContainer -or $_.Name -notin @('TranSnow Casement.exe','TranSnow Casement.pdb') })) {
        throw "Unexpected output: $output"
    }
    $licences = [IO.Directory]::CreateDirectory((Join-Path $output 'licenses')).FullName
    Copy-Item -LiteralPath (Join-Path $root 'src\TranSnowCasement\Assets\LICENSE.lucide'),(Join-Path $root 'src\TranSnowCasement\Assets\Providers\LICENSE.lobe-icons') -Destination $licences
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $job 'release.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($output,$zip)
    $check = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        if ($check.GetEntry('TranSnow Casement.exe').Length -ne (Get-Item -LiteralPath $exe).Length) { throw 'Incomplete ZIP' }
    } finally { $check.Dispose() }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath "$zip.sha256" -Encoding ASCII
    [IO.Directory]::Move($output,$publish)
    [IO.File]::Move($zip,$archive)
    [IO.File]::Move("$zip.sha256","$archive.sha256")
    [IO.Directory]::Delete($job, $false)
    Write-Output $publish,$archive
} finally {
    foreach ($key in $old.Keys) { [Environment]::SetEnvironmentVariable($key,$old[$key],'Process') }
}

# Only successful releases reach this point, after APPDATA has been restored.
& (Join-Path $PSScriptRoot 'update-shortcuts.ps1')
