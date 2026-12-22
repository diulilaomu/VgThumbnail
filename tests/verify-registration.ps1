#Requires -Version 7.2
# Run after building, from an ordinary Windows account. No administrator changes.
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $sources = (Get-ChildItem -Path manager -File -Filter *.cs).FullName
    & $compiler /nologo /platform:x64 /codepage:65001 /utf8output /warnaserror+ /target:exe /main:RegistrationTests /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:target\RegistrationTests.exe tests\RegistrationTests.cs @sources
    if ($LASTEXITCODE) { throw 'Test compilation failed' }
    & ./target/RegistrationTests.exe (Resolve-Path target/release/vg_thumbnail.dll).Path
    if ($LASTEXITCODE) { throw 'Registration tests failed' }

    $mt = Get-ChildItem -Path (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\*\x64\mt.exe') |
          Sort-Object FullName | Select-Object -Last 1
    if (!$mt) { throw 'mt.exe not found. Install the Windows SDK to verify PE manifests.' }
    foreach ($entry in @(@('dist\VgThumbnail-Setup.exe','requireAdministrator'), @('target\VgThumbnail.exe','asInvoker'))) {
        & $mt.FullName -nologo "-inputresource:$($entry[0]);#1" "-out:target\check-$($entry[1]).manifest"
        if ($LASTEXITCODE) { throw 'Could not read executable manifest' }
        $xml = [xml](Get-Content -LiteralPath "target/check-$($entry[1]).manifest" -Raw)
        if ($xml.assembly.trustInfo.security.requestedPrivileges.requestedExecutionLevel.level -ne $entry[1]) {
            throw "Wrong privilege level for $($entry[0])"
        }
    }
    'PASS: administrator setup and unelevated manager manifests.'
} finally { Pop-Location }
