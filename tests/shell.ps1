#Requires -Version 7.2
param(
    [Parameter(Mandatory)][string]$InputFile,
    [Parameter(Mandatory)][string]$OutputFile,
    [ValidateRange(16,1024)][int]$Size = 256,
    [switch]$CachedOnly
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $InputFile).Path
if ([IO.Path]::GetExtension($source) -ine '.jcd') { throw 'Expected .jcd' }
if ([IO.Path]::GetExtension($OutputFile) -ine '.png' -or (Test-Path -LiteralPath $OutputFile)) { throw 'Choose a new PNG file.' }
Add-Type -AssemblyName System.Drawing
if (-not ('VgShellCheck' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot '../manager/ShellCheck.cs')
}
$w=0
$h=0
$timer=[Diagnostics.Stopwatch]::StartNew()
$bytes=[VgShellCheck]::Image($source,$Size,[bool]$CachedOnly,[ref]$w,[ref]$h)
$timer.Stop()
$image=[Drawing.Bitmap]::new($w,$h,[Drawing.Imaging.PixelFormat]::Format32bppPArgb)
try {
    $lock=$image.LockBits([Drawing.Rectangle]::new(0,0,$w,$h),[Drawing.Imaging.ImageLockMode]::WriteOnly,$image.PixelFormat)
    try { [Runtime.InteropServices.Marshal]::Copy($bytes,0,$lock.Scan0,$bytes.Length) }
    finally { $image.UnlockBits($lock) }
    $stream=[IO.File]::Open([IO.Path]::GetFullPath($OutputFile),[IO.FileMode]::CreateNew)
    try { $image.Save($stream,[Drawing.Imaging.ImageFormat]::Png) }
    finally { $stream.Dispose() }
} finally { $image.Dispose() }
[PSCustomObject]@{Width=$w;Height=$h;TimeMs=$timer.ElapsedMilliseconds;CachedOnly=[bool]$CachedOnly;File=$OutputFile}
