param([string]$BuildDirectory = (Join-Path $PSScriptRoot '..\artifacts\.work'))

$buildRoot = [IO.Directory]::CreateDirectory([IO.Path]::GetFullPath($BuildDirectory)).FullName
$env:TEMP = [IO.Directory]::CreateDirectory((Join-Path $buildRoot '临时')).FullName
$env:TMP = $env:TEMP
$env:DOTNET_CLI_HOME = Join-Path $buildRoot 'dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:NUGET_PACKAGES = Join-Path $buildRoot 'NuGet依赖'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $buildRoot 'NuGet缓存'
$env:ArtifactsPath = Join-Path $buildRoot '产物'
$env:APPDATA = Join-Path $buildRoot '应用数据'
$env:LOCALAPPDATA = Join-Path $buildRoot '本机应用数据'
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = Join-Path $buildRoot '解包缓存'
$env:MSBUILDDISABLENODEREUSE = '1'
