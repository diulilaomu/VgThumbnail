#Requires -Version 7.2
# Exercise removal of a real provider without toggling the real .jcd association.
# Only a new temporary test extension in HKCU is used. No elevation is required.
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$test = 'vgthumb' + [guid]::NewGuid().ToString('N').Substring(0,12)
$dir = (New-Item -ItemType Directory -Path (Join-Path $project "verification/$test")).FullName
$shape = Join-Path $dir "test.$test"
$photo = Join-Path $dir 'untouched.png'
Copy-Item -LiteralPath (Join-Path $project 'target/fixtures/sapphire.jcd') -Destination $shape
Copy-Item -LiteralPath (Join-Path $project 'target/demo.png') -Destination $photo
$time = [IO.File]::GetLastWriteTimeUtc($shape)
$hash = (Get-FileHash -LiteralPath $shape).Hash

if (!('VgShellCheck' -as [type])) { Add-Type -Path (Join-Path $project 'manager/ShellCheck.cs') }
if (!('VgTestNotify' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class VgTestNotify {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(uint evt, uint flags, IntPtr a, IntPtr b);
}
'@
}
function Read-VgImageDigest([string]$Path, [int]$Size, [bool]$Cached) {
    $w=0
    $h=0
    $data=[VgShellCheck]::Image($Path,$Size,$Cached,[ref]$w,[ref]$h)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data))
}

$key = "Software\Classes\.$test"
$root = [Microsoft.Win32.Registry]::CurrentUser
$suffix = '\ShellEx\{E357FCCD-A995-4576-B01F-234630154E96}'
if ($null -ne $root.OpenSubKey($key)) { throw 'Unexpected registration collision.' }
$sizes = @(32,96,256,512,768,1024)
try {
    $k=$root.CreateSubKey($key+$suffix)
    try { $k.SetValue('','{68C3F661-0D2F-4713-9BAC-D5B3972A1D81}') } finally { $k.Dispose() }
    [VgTestNotify]::SHChangeNotify(0x08000000,0x1000,0,0)
    $control = Read-VgImageDigest $photo 256 $false
    foreach ($size in $sizes) { Read-VgImageDigest $shape $size $false | Out-Null }
    Read-VgImageDigest $shape 256 $true | Out-Null
} finally {
    $root.DeleteSubKey($key+$suffix,$false)
    $root.DeleteSubKey($key+'\ShellEx',$false)
    $root.DeleteSubKey($key,$false)
    [VgTestNotify]::SHChangeNotify(0x08000000,0x1000,0,0)
}
$session = [VgShellCheck+CacheSession]::new()
try {
    $wasCached = $session.Extract($shape,256,1) -eq 0
    $changed = $session.Discard($shape)
    if ($wasCached -and !$changed) { throw 'Old thumbnail not handled.' }
    if ($session.Discard($shape)) { throw 'A second cleanup should find no entries.' }
    foreach ($size in $sizes) {
        if ($session.Extract($shape,$size,1) -ne [VgShellCheck]::NotCached) { throw "Residual cache at $size." }
    }
    if ((Read-VgImageDigest $photo 256 $true) -ne $control) { throw 'Unrelated cached PNG changed.' }
    if ((Get-FileHash -LiteralPath $shape).Hash -ne $hash -or [IO.File]::GetLastWriteTimeUtc($shape) -ne $time) {
        throw 'Model was modified.'
    }
} finally { $session.Dispose() }
'PASS: stale preview removed at six sizes, repeat cleanup safe, cached PNG and original model unchanged.'
