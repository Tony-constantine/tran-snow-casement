param(
    [string]$Version = "v1.0.0",
    [ValidateSet("win-x64", "win-arm64", "win-x86")]
    [string]$Runtime = "win-x64",
    [string]$RuntimeVersion = "10.0.15",
    [switch]$NoRestore
)

$ErrorActionPreference = "Stop"

$repository = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot "..")).Path
$project = Join-Path $repository "src\TranSnowCasement\TranSnowCasement.csproj"
$versionFolder = $Version.Trim()
if ($versionFolder -notmatch '^v?[0-9]+(?:\.[0-9]+){0,2}$') {
    throw "Version must contain up to three numeric parts, optionally prefixed with v."
}

$numericVersion = $versionFolder.TrimStart("v", "V")
if ($numericVersion -match "^\d+$") {
    $numericVersion = "$numericVersion.0.0"
} elseif ($numericVersion -match "^\d+\.\d+$") {
    $numericVersion = "$numericVersion.0"
}

$dist = [System.IO.Directory]::CreateDirectory((Join-Path $repository "dist"))
if ($dist.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
    throw "The dist directory must be a real directory in the repository."
}

$release = Join-Path $dist.FullName $versionFolder
if (Test-Path -LiteralPath $release) {
    throw "Release path already exists: $release. Choose a new version number."
}

$staging = Join-Path $dist.FullName (".publish-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $staging | Out-Null
$stagedOutput = Join-Path $staging $Runtime
$restoreArguments = @()
if ($NoRestore) {
    $restoreArguments += "--no-restore"
}

try {
    dotnet publish $project `
        -c Release `
        -r $Runtime `
        --self-contained true `
        "-p:RuntimeFrameworkVersion=$RuntimeVersion" `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:Version=$numericVersion `
        -p:FileVersion=$numericVersion `
        -p:AssemblyVersion=$numericVersion `
        -o $stagedOutput @restoreArguments

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE."
    }

    $runtimeDirectory = Get-Item -LiteralPath $stagedOutput
    $stageEntries = @(Get-ChildItem -LiteralPath $staging -Force)
    if ($stageEntries.Count -ne 1 -or ($runtimeDirectory.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
        throw "The staging directory must contain only the requested runtime folder."
    }

    Rename-Item -LiteralPath (Join-Path $stagedOutput "TranSnowCasement.exe") -NewName "TranSnow Casement.exe"
    $pdb = Join-Path $stagedOutput "TranSnowCasement.pdb"
    if (Test-Path -LiteralPath $pdb) {
        Rename-Item -LiteralPath $pdb -NewName "TranSnow Casement.pdb"
    }
    $exe = Get-Item -LiteralPath (Join-Path $stagedOutput "TranSnow Casement.exe")
    $unexpected = Get-ChildItem -LiteralPath $stagedOutput -Force | Where-Object {
        $_.PSIsContainer -or ($_.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -or
        $_.Name -notin @("TranSnow Casement.exe", "TranSnow Casement.pdb")
    }
    if ($exe.Length -eq 0 -or $unexpected) {
        throw "The staged release must contain TranSnow Casement.exe and optionally TranSnow Casement.pdb."
    }

    # Directory.Move also protects against a competing build publishing the same version.
    [System.IO.Directory]::Move($staging, $release)
}
finally {
    if (Test-Path -LiteralPath $staging) {
        $stagedDirectory = Get-Item -LiteralPath $staging -Force
        $resolvedStage = (Resolve-Path -LiteralPath $staging).Path
        if ($resolvedStage -eq $staging -and
            $stagedDirectory.Parent.FullName -eq $dist.FullName -and
            -not ($stagedDirectory.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) {
            Remove-Item -LiteralPath $staging -Recurse -Force
        }
    }
}

Write-Host "Packaged TranSnow Casement $versionFolder for $Runtime -> $release\$Runtime\TranSnow Casement.exe"
