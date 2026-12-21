[CmdletBinding()]
param(
    [string]$Sdk = $env:ANDROID_HOME,
    [string]$Jdk = $env:JAVA_HOME,
    [string]$Keystore,
    [string]$KeyAlias = 'audiohub',
    [switch]$Test
)
$ErrorActionPreference = 'Stop'
if (!$Sdk) { $Sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk' }
if (!$Jdk) { $Jdk = Join-Path $env:ProgramFiles 'Android\Android Studio\jbr' }
$tools = Join-Path $Sdk 'build-tools\35.0.0'
$platform = Join-Path $Sdk 'platforms\android-35\android.jar'
$java = Join-Path $Jdk 'bin\java.exe'
$javac = Join-Path $Jdk 'bin\javac.exe'
$jar = Join-Path $Jdk 'bin\jar.exe'
$work = Join-Path $PSScriptRoot ('..\build\android-' + [Guid]::NewGuid().ToString('N'))
$classes = Join-Path $work 'classes'
$apk = Join-Path $PSScriptRoot '..\build\AudioHub-Files.apk'
function Assert-AndroidStep([string]$name) {
    if ($LASTEXITCODE -ne 0) { throw "Android build failed at $name" }
}
New-Item -Path $classes -ItemType Directory -Force | Out-Null
Push-Location -LiteralPath $PSScriptRoot
try {
    & "$tools\aapt2.exe" compile --dir res -o "$work\res.zip"
    Assert-AndroidStep 'resources'
    & "$tools\aapt2.exe" link -o "$work\base.apk" -I $platform --manifest AndroidManifest.xml "$work\res.zip"
    Assert-AndroidStep 'manifest'
    $sources = Get-ChildItem -LiteralPath src -Filter *.java | Sort-Object Name | ForEach-Object FullName
    & $javac -g:none -encoding UTF-8 --release 11 -classpath $platform -d $classes @sources
    Assert-AndroidStep 'Java'
    if ($Test) {
        $tests = Join-Path $work 'tests'
        New-Item -ItemType Directory -Path $tests | Out-Null
        & $javac -encoding UTF-8 --release 11 -d $tests src\FileProtocol.java test\Peer.java
        Assert-AndroidStep 'protocol test compilation'
        & ..\build\Tests.exe --interop $java $tests
        Assert-AndroidStep 'Windows interoperability'
    }
    & $jar cf "$work\classes.jar" -C $classes .
    Assert-AndroidStep 'classes'
    & $java -cp "$tools\lib\d8.jar" com.android.tools.r8.D8 --min-api 26 --lib $platform --output $work "$work\classes.jar"
    Assert-AndroidStep 'DEX'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::Open("$work\base.apk", [IO.Compression.ZipArchiveMode]::Update)
    try { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,"$work\classes.dex","classes.dex") }
    finally { $zip.Dispose() }
    & "$tools\zipalign.exe" -p 4 "$work\base.apk" "$work\unsigned.apk"
    Assert-AndroidStep 'alignment'
    if ($Keystore) {
        if (!$env:AUDIOHUB_STORE_PASSWORD) { throw 'Provide the keystore password in AUDIOHUB_STORE_PASSWORD.' }
        & $java -jar "$tools\lib\apksigner.jar" sign --ks $Keystore --ks-key-alias $KeyAlias --ks-pass env:AUDIOHUB_STORE_PASSWORD --out "$work\signed.apk" "$work\unsigned.apk"
        Assert-AndroidStep 'signing'
        & $java -jar "$tools\lib\apksigner.jar" verify --verbose "$work\signed.apk"
        Assert-AndroidStep 'signature verification'
        Copy-Item -LiteralPath "$work\signed.apk" -Destination $apk -Force
        Write-Output "Built $apk"
    } else {
        Copy-Item -LiteralPath "$work\unsigned.apk" -Destination (Join-Path $PSScriptRoot '..\build\AudioHub-Files-unsigned.apk') -Force
        Write-Output 'Built unsigned Android package. Sign it before installing.'
    }
} finally { Pop-Location }
