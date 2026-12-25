# Build the release packages for the machine it runs on (docs/systems/releases.md).
# Usage: tools/package.ps1 [-Version <n>] [-OutDir <folder>]
#
#   Windows: HBHT-beta-<n>-windows.msi and HBHT-beta-<n>-windows-portable.zip
#   Linux:   HBHT-beta-<n>-linux-x86_64.tar.gz
#
# "beta <n>" is the release's name, from tools/release-name.ps1, which the game shows on its title menu.
#
# macOS isn't packaged (docs/systems/releases.md#macos).
#
# It fetches the pinned Godot into .tools/ (tools/godot-pin.ps1), builds HBHT's own export
# template from the pinned source on first use (tools/godot-template.ps1), exports the Godot
# project, src/HBHT, with it, puts hbht-editor and hbht-cli beside it and writes the packages into
# out/packages/ (gitignored). -Version is the release number,
# which the release workflow passes; a local build without one is 0. The working tree is
# left as it was: the version written into project.godot and the files the export needs
# beside the project are put back or removed afterwards.
#
# PowerShell 7 on Windows or Linux. The workflow, .github/workflows/release.yml,
# runs this same script on each runner.
[CmdletBinding()]
param(
    [ValidateRange(0, 255)] # an MSI's major version is at most 255
    [int]$Version = 0,
    [string]$OutDir,
    # Export with Godot's stock release template, as downloaded, rather than HBHT's own
    # (which needs a C++ toolchain to build the first time).
    [switch]$StockTemplate,
    # Export with this template rather than building HBHT's own.
    [string]$Template
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

. (Join-Path $PSScriptRoot 'godot-pin.ps1')
. (Join-Path $PSScriptRoot 'godot-template.ps1')
. (Join-Path $PSScriptRoot 'release-name.ps1')
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if (-not $OutDir) { $OutDir = Join-Path $repo 'out/packages' }
$OutDir = [IO.Path]::GetFullPath($OutDir)
$platform = Get-HostPlatform
$name = Get-ReleaseFileStem $Version
# A local build without a number is a development build, which the game shows as such and never updates.
$releaseName = if ($Version -gt 0) { Get-ReleaseName $Version } else { 'dev' }
$work = Join-Path $OutDir "work-$platform"
if ($platform -eq 'macos') { throw "macOS isn't packaged: docs/systems/releases.md#macos says why and how to bring it back" }

# The program: the Godot project and the executable (and PCK) name. hbht-editor beside it starts
# it as the editor (docs/systems/releases.md#one-program).
$app = @{ Project = 'HBHT'; Exe = 'hbht' }

function Invoke-Native([string]$exe, [string[]]$arguments) {
    & $exe @arguments
    if ($LASTEXITCODE -ne 0) { throw "$exe $($arguments -join ' ') exited with $LASTEXITCODE" }
}

function Copy-IfChanged([string]$from, [string]$to) {
    if ((Test-Path -LiteralPath $to) -and
        (Get-FileHash -LiteralPath $from).Hash -eq (Get-FileHash -LiteralPath $to).Hash) { return }
    Copy-Item -LiteralPath $from -Destination $to -Force
}

function Reset-Folder([string]$path) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
    New-Item -ItemType Directory -Force $path | Out-Null
}

# Exports one project with its preset, with the version and the files the export
# needs put in place for the run and taken away after.
function Export-App($app, [string]$preset, [string]$target) {
    $dir = Join-Path $repo "src/$($app.Project)"
    $projectFile = Join-Path $dir 'project.godot'
    $original = [IO.File]::ReadAllBytes($projectFile)
    $presetsFile = Join-Path $dir 'export_presets.cfg'
    $originalPresets = [IO.File]::ReadAllBytes($presetsFile)
    $created = @()
    try {
        # The icons the presets name. The PNG is committed (it's the project's icon);
        # the .ico and .icns are only needed here, and are gitignored.
        $branding = Join-Path $repo 'assets/branding'
        Copy-IfChanged (Join-Path $branding 'logo.png') (Join-Path $dir 'icon.png')
        foreach ($icon in @(@('hbht.ico', 'icon.ico'), @('hbht.icns', 'icon.icns'))) {
            $to = Join-Path $dir $icon[1]
            if (-not (Test-Path -LiteralPath $to)) { $created += $to }
            Copy-Item -LiteralPath (Join-Path $branding $icon[0]) -Destination $to -Force
        }
        # Godot's .NET export insists on <assembly>.sln beside the project, though it
        # publishes the .csproj; the repository's solution is HBHT.slnx at the root.
        $sln = Join-Path $dir "$($app.Project).sln"
        if (-not (Test-Path -LiteralPath $sln)) {
            $created += $sln
            Invoke-Native dotnet @('new', 'sln', '--format', 'sln', '-n', $app.Project, '-o', $dir)
            Invoke-Native dotnet @('sln', $sln, 'add', (Join-Path $dir "$($app.Project).csproj"))
        }
        # The version: Godot gives it to the Windows file and product versions. Beside it, the release's name, which the
        # title menu shows and Godot leaves alone (application/config/release).
        $text = [Text.Encoding]::UTF8.GetString($original)
        if ($text -notmatch '(?m)^config/version="[^"]*"' -or $text -notmatch '(?m)^config/release="[^"]*"') {
            throw "$projectFile has no config/version or config/release line"
        }
        $versioned = [regex]::Replace($text, '(?m)^config/version="[^"]*"', "config/version=`"$Version`"")
        $versioned = [regex]::Replace($versioned, '(?m)^config/release="[^"]*"', "config/release=`"$releaseName`"")
        [IO.File]::WriteAllText($projectFile, $versioned)
        # The template, which the preset names for the run (custom_template/release).
        if ($script:template) {
            $presets = [IO.File]::ReadAllText($presetsFile)
            [IO.File]::WriteAllText($presetsFile, (Set-PresetTemplate $presets $preset $script:template))
        }

        $logs = Join-Path $work 'logs'
        New-Item -ItemType Directory -Force $logs | Out-Null
        # A fresh checkout has no .godot/ cache: import first, or the export sees no resources.
        Invoke-Godot $script:godot $dir @('--import') (Join-Path $logs "$($app.Exe)-import.log")
        New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
        Invoke-Godot $script:godot $dir @('--export-release', $preset, $target) (Join-Path $logs "$($app.Exe)-export.log")
    } finally {
        [IO.File]::WriteAllBytes($projectFile, $original)
        [IO.File]::WriteAllBytes($presetsFile, $originalPresets)
        foreach ($file in $created) { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
    }
}

function Assert-Exists([string[]]$paths) {
    foreach ($path in $paths) {
        if (-not (Test-Path -LiteralPath $path)) { throw "The export is missing $path" }
    }
}

# Fails if the export uses a Godot class HBHT's template lacks, which the bind check that
# built it listed (tools/godot-template.ps1). Godot's stock template has them all.
function Assert-TemplateClasses([string]$dataFolder) {
    if (-not $script:template) { return }
    if (-not (Test-Path -LiteralPath (Get-GodotMissingClassesPath $script:template))) {
        Write-Warning "No list of the classes $script:template lacks beside it; not checking the export's use of them"
        return
    }
    Assert-GodotClassesInTemplate $dataFolder $script:template
}

# The MIT license as the RTF the installer's license page shows.
function ConvertTo-Rtf([string]$text) {
    $body = New-Object Text.StringBuilder
    foreach ($ch in $text.Replace("`r`n", "`n").ToCharArray()) {
        switch ($ch) {
            '\' { [void]$body.Append('\\') }
            '{' { [void]$body.Append('\{') }
            '}' { [void]$body.Append('\}') }
            "`n" { [void]$body.Append("\par`n") }
            default {
                if ([int]$ch -lt 128) { [void]$body.Append($ch) }
                else { [void]$body.Append("\u$([int]$ch)?") }
            }
        }
    }
    return "{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\fs18`n$body}"
}

function New-WindowsPackages {
    $stage = Join-Path $work 'HBHT'
    Reset-Folder $stage
    Export-App $app 'Windows Desktop' (Join-Path $stage "$($app.Exe).exe")
    Assert-Exists @(
        (Join-Path $stage "$($app.Exe).exe"),
        (Join-Path $stage "$($app.Exe).pck"),
        (Join-Path $stage "data_$($app.Project)_windows_x86_64"))
    Assert-TemplateClasses (Join-Path $stage "data_$($app.Project)_windows_x86_64")
    Publish-EditorLauncher $stage
    Move-CommandLine $stage "data_$($app.Project)_windows_x86_64"
    Copy-Item (Join-Path $repo 'LICENSE'), (Join-Path $repo 'README.md'), (Join-Path $repo 'THIRD-PARTY-NOTICES.txt') $stage

    # The portable zip: the same folder with portable.txt, which keeps the data beside it.
    $zip = Join-Path $OutDir "$name-windows-portable.zip"
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
    $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $writer = New-Object IO.StreamWriter($archive.CreateEntry('portable.txt').Open())
        $writer.Write("This file makes HBHT portable: while it is here, HBHT keeps its data (the imported game, saves and settings) in the data folder beside it instead of %LOCALAPPDATA%\HBHT.`r`n")
        $writer.Dispose()
    } finally {
        $archive.Dispose()
    }
    Write-Host "Wrote $zip"

    # The MSI, with WiX from the repository's tool manifest (dotnet-tools.json).
    $wixDir = Join-Path $repo '.tools/wix'
    New-Item -ItemType Directory -Force $wixDir | Out-Null
    $rtf = Join-Path $work 'License.rtf'
    [IO.File]::WriteAllText($rtf, (ConvertTo-Rtf (Get-Content -Raw (Join-Path $repo 'LICENSE'))), [Text.Encoding]::ASCII)
    $msi = Join-Path $OutDir "$name-windows.msi"
    Push-Location $repo
    try { Invoke-Native dotnet @('tool', 'restore') } finally { Pop-Location }
    # wix keeps extensions in .wix/ under the folder it runs in: .tools/wix here.
    Push-Location $wixDir
    try {
        $wixVersion = (& dotnet wix --version).Split('+')[0]
        Invoke-Native dotnet @('wix', 'extension', 'add', "WixToolset.UI.wixext/$wixVersion")
        Invoke-Native dotnet @('wix', 'build', (Join-Path $repo 'packaging/windows/HBHT.wxs'),
            '-arch', 'x64', '-ext', 'WixToolset.UI.wixext',
            '-d', "Version=$Version.0.0",
            '-d', "AppDir=$stage",
            '-d', "LicenseRtf=$rtf",
            '-d', "Icon=$(Join-Path $repo 'assets/branding/hbht.ico')",
            '-intermediatefolder', (Join-Path $work 'wixobj'),
            '-pdb', (Join-Path $work 'HBHT.wixpdb'),
            '-o', $msi)
    } finally { Pop-Location }
    Write-Host "Wrote $msi"
}

# hbht-editor.exe, which starts hbht.exe as the editor: a small program published ahead of time, so
# it needs no .NET of its own, with the editor's name and the release's number in its version
# resource. The ahead-of-time compiler links with Visual Studio's C++ tools, which it finds with
# vswhere, which isn't on the path by default.
function Publish-EditorLauncher([string]$stage) {
    $installer = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    if ((Test-Path -LiteralPath (Join-Path $installer 'vswhere.exe')) -and $env:PATH -notlike "*$installer*") {
        $env:PATH = "$installer;$env:PATH"
    }
    $out = Join-Path $work 'launcher'
    Invoke-Native dotnet @('publish', (Join-Path $repo 'src/HBHT.EditorLauncher'), '-c', 'Release', '-r', 'win-x64',
        "-p:Version=$Version.0.0", '-o', $out)
    Copy-Item -LiteralPath (Join-Path $out 'hbht-editor.exe') -Destination $stage
}

# hbht-cli, the command line, beside the game (docs/systems/releases.md#the-command-line). The export has it in the data folder, where its
# assembly runs on the program's own .NET runtime, with the small program that .NET makes to start it. That program holds the path of the
# assembly it starts, from its own folder, in 1,024 bytes kept for it: with the data folder put before it, it starts from beside hbht.
function Move-CommandLine([string]$stage, [string]$dataFolder) {
    $name = if ($platform -eq 'windows') { 'hbht-cli.exe' } else { 'hbht-cli' }
    $inside = Join-Path $stage "$dataFolder/$name"
    Assert-Exists @($inside, (Join-Path $stage "$dataFolder/hbht-cli.dll"), (Join-Path $stage "$dataFolder/hbht-cli.runtimeconfig.json"))
    $bytes = [IO.File]::ReadAllBytes($inside)
    # As Latin-1, each byte is a character.
    $at = [Text.Encoding]::Latin1.GetString($bytes).IndexOf("hbht-cli.dll`0", [StringComparison]::Ordinal)
    if ($at -lt 0) { throw "$inside doesn't say which assembly it starts" }
    $separator = if ($platform -eq 'windows') { '\' } else { '/' }
    $path = [Text.Encoding]::UTF8.GetBytes("$dataFolder${separator}hbht-cli.dll")
    if (@($bytes[($at + 12)..($at + $path.Length)] | Where-Object { $_ -ne 0 }).Count -gt 0) { throw "$inside has no room for the path" }
    [Array]::Copy($path, 0, $bytes, $at, $path.Length)
    $beside = Join-Path $stage $name
    [IO.File]::WriteAllBytes($beside, $bytes)
    Remove-Item -LiteralPath $inside
    if ($platform -ne 'windows') { Invoke-Native chmod @('+x', $beside) }
    # It starts, finds its runtime and its assemblies, and has its guide.
    $help = & $beside mod help
    if ($LASTEXITCODE -ne 0 -or -not ($help -match 'Making a mod by command')) { throw "$beside doesn't run" }
}

function New-LinuxPackage {
    $stage = Join-Path $work $name
    Reset-Folder $stage
    Export-App $app 'Linux' (Join-Path $stage $app.Exe)
    Assert-Exists @(
        (Join-Path $stage $app.Exe),
        (Join-Path $stage "$($app.Exe).pck"),
        (Join-Path $stage "data_$($app.Project)_linuxbsd_x86_64"))
    Assert-TemplateClasses (Join-Path $stage "data_$($app.Project)_linuxbsd_x86_64")
    # hbht-editor, which starts hbht as the editor, is a shell script here.
    Copy-Item -LiteralPath (Join-Path $repo 'packaging/linux/hbht-editor') -Destination $stage
    Invoke-Native chmod @('+x', (Join-Path $stage $app.Exe), (Join-Path $stage 'hbht-editor'))
    Move-CommandLine $stage "data_$($app.Project)_linuxbsd_x86_64"
    Copy-Item (Join-Path $repo 'LICENSE'), (Join-Path $repo 'README.md'), (Join-Path $repo 'THIRD-PARTY-NOTICES.txt') $stage
    $tar = Join-Path $OutDir "$name-linux-x86_64.tar.gz"
    Invoke-Native tar @('-czf', $tar, '-C', $work, $name)
    Write-Host "Wrote $tar"
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
Reset-Folder $work
$script:godot = Install-Godot
$templates = Install-GodotTemplates
Write-Host "Godot $GodotVersion at $script:godot, templates in $templates"
$script:template = if ($Template) { (Resolve-Path -LiteralPath $Template).Path }
    elseif (-not $StockTemplate) { Install-GodotTemplate }
Write-Host "Exporting with $(if ($script:template) { $script:template } else { "Godot's stock template" })"

switch ($platform) {
    'windows' { New-WindowsPackages }
    'linux'   { New-LinuxPackage }
}
