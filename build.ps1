[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$Package,
    [switch]$Preview
)

$ErrorActionPreference = 'Stop'

function Find-RoslynCompiler {
    $locator = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path -LiteralPath $locator) {
        $found = & $locator -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\Current\Bin\Roslyn\csc.exe' |
            Select-Object -First 1
        if ($found) { return $found }
    }
    foreach ($root in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        $found = Get-Item "$root\Microsoft Visual Studio\2022\*\MSBuild\Current\Bin\Roslyn\csc.exe" -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    throw 'Install the C# compiler from Visual Studio 2022 or Visual Studio Build Tools.'
}

function New-AudioHubPackage {
    $binary = Join-Path $PSScriptRoot 'build\AudioHub.exe'
    $archive = Join-Path $PSScriptRoot 'build\AudioHub.zip'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $stream = [IO.File]::Create($archive)
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            $entry = $zip.CreateEntry('AudioHub.exe')
            $entry.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $dest = $entry.Open()
            try {
                $bytes = [IO.File]::ReadAllBytes($binary)
                $dest.Write($bytes, 0, $bytes.Length)
            } finally { $dest.Dispose() }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }

    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        if ($zip.Entries.Count -ne 1 -or $zip.Entries[0].FullName -cne 'AudioHub.exe') {
            throw 'Unexpected ZIP contents.'
        }
        $source = $zip.Entries[0].Open()
        try { $hash = (Get-FileHash -InputStream $source -Algorithm SHA256).Hash }
        finally { $source.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash) { throw 'ZIP verification failed.' }
        Write-Output "Verified build\AudioHub.zip. Executable SHA-256 $hash"
    } finally { $zip.Dispose() }
}

Push-Location -LiteralPath $PSScriptRoot
try {
    $compiler = Find-RoslynCompiler
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $gac = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL'
    $metadata = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata" -Directory |
        Where-Object { $_.Name -like '10.0.*' -and [version]$_.Name -ge [version]'10.0.19041.0' } |
        Sort-Object { [version]$_.Name } | Select-Object -First 1
    if (!$metadata) { throw 'Install Windows SDK 10.0.19041 or later.' }

    $refs = @('System','System.Core','System.Xaml','System.Xml','System.Drawing','System.Windows.Forms','System.Management',
        'System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.ServiceProcess',
        'WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') |
        ForEach-Object { "$fx\$_.dll" }
    $refs += @('System.Runtime','System.Collections','System.Threading.Tasks','System.Runtime.InteropServices') |
        ForEach-Object { (Get-Item "$gac\$_\*\$_.dll" | Select-Object -First 1).FullName }
    $refs += Join-Path $metadata.FullName 'Windows.winmd'
    $flags = @('/nologo','/noconfig','/codepage:65001','/langversion:latest','/platform:x64',
        '/optimize+','/debug-','/deterministic+',"/pathmap:$PSScriptRoot=.")
    $flags += $refs | ForEach-Object { "/reference:$_" }
    $sources = @(Get-ChildItem -LiteralPath src -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
    New-Item -ItemType Directory -Path build -Force | Out-Null
    & .\src\Icon.ps1
    $flags += Get-ChildItem -LiteralPath src -Filter '*.xaml' | Sort-Object Name |
        ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $flags += @('/win32manifest:src\app.manifest','/win32icon:build\AudioHub.ico')
    & $compiler @flags /target:winexe /out:build\AudioHub.exe /main:AudioHub.Program @sources
    if ($LASTEXITCODE) { throw 'AudioHub compilation failed.' }
    Write-Output 'Built build\AudioHub.exe'

    if ($Test -or $Preview) {
        & $compiler @flags /target:exe /out:build\Tests.exe /main:AudioHub.Tests @sources tests\Tests.cs
        if ($LASTEXITCODE) { throw 'Test compilation failed.' }
        $options = @()
        if ($Preview) { $options += '--preview' }
        & .\build\Tests.exe @options
        if ($LASTEXITCODE) { throw 'Tests failed.' }
    }
    if ($Package) { New-AudioHubPackage }
} finally { Pop-Location }
