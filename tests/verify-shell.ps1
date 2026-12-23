#Requires -Version 7.2
# Run after installation. This script never registers or unregisters a provider.
param([string]$OutputDirectory)
$ErrorActionPreference='Stop'
$project = Split-Path -Parent $PSScriptRoot
if (!$OutputDirectory) {
    $OutputDirectory = Join-Path $project ("verification/" + [guid]::NewGuid().ToString('N'))
}
if (Test-Path -LiteralPath $OutputDirectory) { throw "Choose a new output directory." }
$out = (New-Item -Path $OutputDirectory -ItemType Directory).FullName
Add-Type -AssemblyName System.Drawing
function Confirm-VgPixels([string]$Path) {
    $bitmap = [Drawing.Bitmap]::new($Path)
    try {
        $nonempty = 0
        for ($x=0; $x -lt $bitmap.Width; $x+=3) {
            for ($y=0; $y -lt $bitmap.Height; $y+=3) {
                if ($bitmap.GetPixel($x,$y).A -gt 0) { $nonempty++ }
            }
        }
        if ($nonempty -eq 0 -or $nonempty -ge ($bitmap.Width * $bitmap.Height / 9)) {
            throw "Missing shape or transparency in $Path"
        }
    } finally { $bitmap.Dispose() }
}
foreach ($name in @('sapphire','bands','stones','curve')) {
    $src=Join-Path $project "target/fixtures/$name.jcd"
    $inputCopy=Join-Path $out "测试 $name.jcd"
    Copy-Item -LiteralPath $src -Destination $inputCopy
    $hash=(Get-FileHash -LiteralPath $src).Hash
    $image=Join-Path $out "$name.png"
    & "$PSScriptRoot/shell.ps1" -InputFile $inputCopy -OutputFile $image
    Confirm-VgPixels $image
    if ((Get-FileHash -LiteralPath $inputCopy).Hash -ne $hash) { throw "Model was changed." }
}
$ring=Join-Path $out '测试 sapphire.jcd'
$cached=Join-Path $out 'cache.png'
& "$PSScriptRoot/shell.ps1" -InputFile $ring -OutputFile $cached -CachedOnly
if ((Get-FileHash $cached).Hash -ne (Get-FileHash (Join-Path $out 'sapphire.png')).Hash) { throw "Cache mismatch." }
foreach ($size in @(32,96,512)) {
    $fresh=Join-Path $out "ring-$size.jcd"
    Copy-Item -LiteralPath $ring -Destination $fresh
    $target=Join-Path $out "ring-$size.png"
    & "$PSScriptRoot/shell.ps1" -InputFile $fresh -OutputFile $target -Size $size
    Confirm-VgPixels $target
}
# Replace only the disposable test copy and check that Explorer invalidates the old image.
Start-Sleep -Milliseconds 1100
[IO.File]::WriteAllBytes($ring,[IO.File]::ReadAllBytes((Join-Path $out '测试 bands.jcd')))
$updated=Join-Path $out 'updated.png'
& "$PSScriptRoot/shell.ps1" -InputFile $ring -OutputFile $updated
if ((Get-FileHash $updated).Hash -ne (Get-FileHash (Join-Path $out 'bands.png')).Hash) { throw "Stale thumbnail after model change." }

# Simulate a stale Windows thumbnail with an unchanged modification time.
# Force refresh for just this synthetic JCD, then read the cache alone.
$before = [IO.File]::GetLastWriteTimeUtc($ring)
[IO.File]::WriteAllBytes($ring,[IO.File]::ReadAllBytes((Join-Path $out '测试 stones.jcd')))
[IO.File]::SetLastWriteTimeUtc($ring, $before)
$hash = (Get-FileHash -LiteralPath $ring).Hash
[VgShellCheck]::Refresh($ring)
$refreshed = Join-Path $out 'refreshed.png'
& "$PSScriptRoot/shell.ps1" -InputFile $ring -OutputFile $refreshed -CachedOnly
if ((Get-FileHash $refreshed).Hash -ne (Get-FileHash (Join-Path $out 'stones.png')).Hash) {
    throw 'Force refresh did not update the thumbnail cache.'
}
if ((Get-FileHash $ring).Hash -ne $hash -or [IO.File]::GetLastWriteTimeUtc($ring) -ne $before) {
    throw 'Refresh changed the model or its modification time.'
}

# Simulate the image cached before ghost filtering. A distant, attached gem
# changes the framing. Detach it on the synthetic copy only, leaving the cache
# identity intact, then exercise the very same helper used by the installer.
function Read-VgShellDigest([string]$Path, [int]$Size, [bool]$Cached) {
    $w=0
    $h=0
    $pixels=[VgShellCheck]::Image($Path,$Size,$Cached,[ref]$w,[ref]$h)
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($pixels))
}
$manager=Join-Path $env:ProgramFiles 'VgThumbnail/VgThumbnail.exe'
$clean=Join-Path $out '干净的戒指.jcd'
$ghost=Join-Path $out '游离宝石.JCD'
Copy-Item -LiteralPath (Join-Path $project 'target/fixtures/sapphire.jcd') -Destination $clean
$a=[IO.File]::ReadAllBytes($clean)
$b=[IO.File]::ReadAllBytes((Join-Path $project 'target/fixtures/stones.jcd'))
if ($b[16] -ne 58 -or [BitConverter]::ToUInt32($b,17) -ne 99) { throw 'Expected gem fixture.' }
# Byte 157 is the name length. Translation X is word 12 of the gem matrix.
$matrix=161+[BitConverter]::ToUInt32($b,157)
[BitConverter]::GetBytes([float]65.0).CopyTo($b,$matrix+48)
[byte[]]$copy=$a[0..($a.Length-2)] + $b[16..($matrix+67)] + @(35)
[IO.File]::WriteAllBytes($ghost,$copy)
$sizes=32,96,256,512,768,1024
foreach ($size in $sizes) { Read-VgShellDigest $ghost $size $false | Out-Null }
$old=Read-VgShellDigest $ghost 256 $true
$time=[IO.File]::GetLastWriteTimeUtc($ghost)
# The high word of the first gem's packed state is its signed layer.
$copy[$a.Length-1+7]=255
$copy[$a.Length-1+8]=255
[IO.File]::WriteAllBytes($ghost,$copy)
[IO.File]::SetLastWriteTimeUtc($ghost,$time)
$hash=(Get-FileHash -LiteralPath $ghost).Hash
foreach ($path in $clean,$ghost) {
    & $manager --refill $path | Out-Null
    if ($LASTEXITCODE) { throw "Rebuild failed with exit code $LASTEXITCODE." }
}
if ((Read-VgShellDigest $ghost 256 $true) -eq $old) { throw 'Old framing still visible.' }
foreach ($size in $sizes) {
    if ((Read-VgShellDigest $ghost $size $true) -ne (Read-VgShellDigest $clean $size $true)) {
        throw "Detached gem changed the cached image at size $size."
    }
}
if ((Get-FileHash -LiteralPath $ghost).Hash -ne $hash -or [IO.File]::GetLastWriteTimeUtc($ghost) -ne $time) {
    throw 'Rebuild changed the model or its modification time.'
}
'PASS: the rebuilt thumbnail matches the clean ring at six cache request sizes.'
