# release.ps1 - build LaserLayer, run the self-tests, and package release\ + a zip.
#   powershell -ExecutionPolicy Bypass -File release.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root
$version = '1.5.1'

& (Join-Path $root 'build.bat') test
if ($LASTEXITCODE -ne 0) { throw 'Build or self-tests failed - nothing released.' }

$rel = Join-Path $root 'release'
$pkg = Join-Path $rel "LaserLayer-$version"
if (Test-Path $pkg) { Remove-Item -Recurse -Force $pkg }
New-Item -ItemType Directory -Force $pkg | Out-Null

Copy-Item bin\LaserLayer.exe $pkg
Copy-Item release\TUTORIAL.txt $pkg
Copy-Item release\RELEASE_NOTES.md $pkg

$zip = Join-Path $rel "LaserLayer-$version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($pkg, $zip)

$hash = (Get-FileHash -Algorithm SHA256 (Join-Path $pkg 'LaserLayer.exe')).Hash
Write-Host ''
Write-Host "Released LaserLayer $version"
Write-Host "  folder: $pkg"
Write-Host "  zip:    $zip"
Write-Host "  LaserLayer.exe SHA-256: $hash"
