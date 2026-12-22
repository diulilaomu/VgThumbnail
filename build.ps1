#Requires -Version 7.2
param([switch]$Offline, [string]$MakeNSIS = 'makensis.exe', [switch]$ManagerOnly)
$ErrorActionPreference = 'Stop'
$savedFlags = $env:CARGO_ENCODED_RUSTFLAGS
Push-Location $PSScriptRoot
try {
    if (-not [Environment]::Is64BitOperatingSystem) { throw 'Requires Windows x64.' }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $cargoArgs = @('build','--lib','--example','demo','--release','--locked','--target-dir','target')
    if ($Offline) { $cargoArgs += '--offline' }
    # Keep absolute workstation paths out of the shipped DLL and its dependencies.
    $cargoHome = if ($env:CARGO_HOME) { $env:CARGO_HOME } else { Join-Path $HOME '.cargo' }
    $flags = @('-C', 'target-feature=+crt-static', '--remap-path-prefix', "$cargoHome=cargo",
               '--remap-path-prefix', "$PSScriptRoot=.", '--remap-path-prefix', "$HOME=home")
    $env:CARGO_ENCODED_RUSTFLAGS = $flags -join [char]31
    & cargo @cargoArgs
    if ($LASTEXITCODE) {throw 'Rust build failed.'}
    & ./target/release/examples/demo.exe
    if ($LASTEXITCODE) {throw 'Example rendering failed.'}
    & ./manager/resources.ps1
    New-Item -ItemType Directory -Force -Path dist | Out-Null
    $sources = (Get-ChildItem -Path manager -Filter *.cs -File).FullName
    & $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /utf8output /warnaserror+ /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /resource:target\release\vg_thumbnail.dll,handler /resource:target\demo.png,demo /resource:target\fixtures\sapphire.jcd,fixture /resource:target\logo-96.png,logo /win32manifest:manager\app.manifest /win32icon:target\app.ico /out:target\VgThumbnail.exe @sources
    if ($LASTEXITCODE) {throw 'Manager build failed.'}
    if ($ManagerOnly) {
        Get-FileHash -LiteralPath target\VgThumbnail.exe
    } else {
        & $MakeNSIS /INPUTCHARSET UTF8 /V2 'installer\VgThumbnail.nsi'
        if ($LASTEXITCODE) {throw 'Installer build failed.'}
        Get-FileHash -LiteralPath dist\VgThumbnail-Setup.exe
    }
} finally {
    $env:CARGO_ENCODED_RUSTFLAGS = $savedFlags
    Pop-Location
}
