# Run after restoring the publish process's environment. Never add local links to the ZIP.
[CmdletBinding()]
param(
    [string]$DesktopDirectory = [Environment]::GetFolderPath('DesktopDirectory'),
    [string[]]$SearchDirectory = @(
        [Environment]::GetFolderPath('Programs'),
        (Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'Microsoft\Internet Explorer\Quick Launch')
    )
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $project 'artifacts\publish'
$exeName = 'TranSnow Casement.exe'
$name = '雪窗译'
$description = 'TranSnow Casement • Windows Release'
if (!$DesktopDirectory -or !(Test-Path -LiteralPath $DesktopDirectory -PathType Container)) {
    throw "Windows desktop unavailable: $DesktopDirectory"
}
# Numeric ordering handles v1.0.10 after v1.0.9, and ignores unfinished directories.
$release = Get-ChildItem -LiteralPath $publish -Directory |
    Where-Object {
        $_.Name -match '^v\d+\.\d+\.\d+$' -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -and
        (Test-Path -LiteralPath (Join-Path $_.FullName $exeName) -PathType Leaf)
    } | Sort-Object { [version]$_.Name.Substring(1) } -Descending | Select-Object -First 1
if (!$release) { throw "No published $exeName in $publish" }
$exe = Get-Item -LiteralPath (Join-Path $release.FullName $exeName)
if ($exe.Length -eq 0 -or ($exe.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    $exe.VersionInfo.FileVersion -notmatch ('^' + [regex]::Escape($release.Name.Substring(1)) + '(\.0)?$')) {
    throw "Unexpected executable or file version: $($exe.FullName)"
}

$shell = New-Object -ComObject WScript.Shell
$ownedTarget = '^' + [regex]::Escape($project) +
    '\\(?:artifacts\\publish\\v\d+\.\d+\.\d+|dist\\v\d+\.\d+\.\d+\\win-(?:x64|x86|arm64))\\' +
    [regex]::Escape($exeName) + '$'
$required = @((Join-Path $publish "$name.lnk"), (Join-Path $DesktopDirectory "$name.lnk"))
$paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($path in $required) { [void]$paths.Add($path) }

# Find renamed copies by the target, never by a similar filename. Skip linked directories.
function Find-ReleaseLinks([string]$Directory, [bool]$Recursive) {
    if (!$Directory -or !(Test-Path -LiteralPath $Directory -PathType Container)) { return }
    foreach ($entry in Get-ChildItem -LiteralPath $Directory -Force -ErrorAction SilentlyContinue) {
        if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        if ($entry.PSIsContainer) {
            if ($Recursive) { Find-ReleaseLinks $entry.FullName $true }
        } elseif ($entry.Extension -eq '.lnk') { [void]$paths.Add($entry.FullName) }
    }
}
Find-ReleaseLinks $project $false
Find-ReleaseLinks $publish $false
foreach ($dir in (@($DesktopDirectory) + $SearchDirectory)) { Find-ReleaseLinks $dir $true }
$extra = Join-Path $project 'artifacts\快捷方式路径.txt'
if (Test-Path -LiteralPath $extra -PathType Leaf) {
    foreach ($line in Get-Content -LiteralPath $extra -Encoding UTF8) {
        $path = $line.Trim()
        if ($path -match '^[A-Za-z]:\\.+\.lnk$' -and (Test-Path -LiteralPath $path -PathType Leaf)) {
            [void]$paths.Add([IO.Path]::GetFullPath($path))
        }
    }
}

function Sync-ReleaseLink([string]$Path) {
    $exists = Test-Path -LiteralPath $Path
    if (!$exists -and $Path -notin $required) { return }
    if ($exists -and ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Refusing to replace a filesystem link: $Path"
    }
    $link = $shell.CreateShortcut($Path)
    if ($exists -and $link.TargetPath -notmatch $ownedTarget) {
        if ($Path -in $required) { throw "Name already belongs to a different target: $Path" }
        return
    }
    # A custom working directory, icon, label, arguments and hotkey belong to the user.
    $work = $link.WorkingDirectory
    if (!$work -or $work.TrimEnd('\') -eq (Split-Path -Parent $link.TargetPath)) {
        $work = $release.FullName
    }
    $icon = $link.IconLocation
    if (!$icon -or $icon -eq ',0' -or (($icon -replace ',\s*-?\d+$','').Trim('"') -match $ownedTarget)) {
        $icon = $exe.FullName + ',0'
    }
    if (!$exists -or $link.TargetPath -ne $exe.FullName -or $link.WorkingDirectory -ne $work -or $link.IconLocation -ne $icon) {
        if (!$exists) { $link.Description = $description }
        $link.TargetPath = $exe.FullName
        $link.WorkingDirectory = $work
        $link.IconLocation = $icon
        $link.Save()
    }
    $saved = $shell.CreateShortcut($Path)
    if ($saved.TargetPath -ne $exe.FullName -or $saved.WorkingDirectory -ne $work -or $saved.IconLocation -ne $icon) {
        throw "Shortcut verification failed: $Path"
    }
    Write-Host "$Path -> $($exe.FullName)"
}

$failures = @()
foreach ($path in $paths) {
    try { Sync-ReleaseLink $path }
    catch {
        Write-Warning "$path - $($_.Exception.Message)"
        $failures += $path
    }
}
if ($failures.Count) { throw "Shortcut update incomplete. Check warnings, then run scripts\update-shortcuts.ps1 again." }
