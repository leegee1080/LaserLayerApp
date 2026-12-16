# buildpart.ps1 - isolated build for parallel work.
#   powershell -ExecutionPolicy Bypass -File buildpart.ps1 -Part A        (A, B, C, D, L or ALL)
#   add -Shots to also write UI screenshots (bin_<Part>\shots)
# Builds the owner's real files + frozen stubs (.stubs\) for everyone else's files, into bin_<Part>\,
# then runs the self-tests on _exampleinputs\original.jpg. ALL builds every real file.
param(
    [Parameter(Mandatory = $true)][ValidateSet('A', 'B', 'C', 'D', 'L', 'CORE', 'ALL')][string]$Part,
    [switch]$Shots
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$owners = @{
    'A' = @('src\PngWriter.cs', 'src\ImageOps.cs', 'tests\TestImaging.cs')
    'B' = @('src\Regions.cs', 'src\Morphology.cs', 'tests\TestRegions.cs')
    'C' = @('src\Settings.cs', 'src\Exporter.cs', 'tests\TestSettings.cs')
    'D' = @('src\UI\', 'tests\TestUi.cs')
    'L' = @('src\Pipeline.cs', 'src\LayerBuilder.cs', 'src\LayerOverlay.cs', 'src\StackPreview.cs', 'src\Program.cs',
            'src\Contours.cs', 'src\SheetBuilder.cs', 'src\EngraveEffects.cs', 'src\ProjectFile.cs', 'src\ToneSegmenter.cs', 'src\ColorSegmenter.cs', 'src\ImageOps.cs', 'src\PngWriter.cs', 'src\Regions.cs', 'src\Morphology.cs',
            'tests\TestLayers.cs', 'tests\TestUiFlow.cs', 'tests\TestImaging.cs', 'tests\TestRegions.cs')
}
$shared = @('src\Contracts.cs', 'tests\TestMain.cs')

function Test-Owned([string]$rel) {
    if ($Part -eq 'ALL') { return $true }
    if ($Part -eq 'CORE') { return -not ($rel.StartsWith('src\UI\') -or $rel -eq 'tests\TestUi.cs') }
    if ($shared -contains $rel) { return $true }
    foreach ($o in $owners[$Part]) {
        if ($o.EndsWith('\')) { if ($rel.StartsWith($o)) { return $true } }
        elseif ($rel -eq $o) { return $true }
    }
    return $false
}

$files = New-Object System.Collections.Generic.List[string]
$realFiles = Get-ChildItem -Recurse -File -Filter *.cs -Path src, tests | ForEach-Object { $_.FullName.Substring($root.Length + 1) }
foreach ($rel in $realFiles) {
    if (Test-Owned $rel) { $files.Add($rel) }
    elseif (Test-Path (Join-Path '.stubs' $rel)) { $files.Add((Join-Path '.stubs' $rel)) }
    # else: a new file of another owner that has no stub -> left out
}
# stubs whose real file was deleted/renamed are still needed
Get-ChildItem -Recurse -File -Filter *.cs -Path .stubs | ForEach-Object {
    $rel = $_.FullName.Substring((Join-Path $root '.stubs').Length + 1)
    if (-not ($realFiles -contains $rel) -and -not (Test-Owned $rel)) { $files.Add($_.FullName.Substring($root.Length + 1)) }
}

$out = "bin_$Part"
if (-not (Test-Path $out)) { New-Item -ItemType Directory $out | Out-Null }
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$refs = @('/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:Microsoft.VisualBasic.dll', '/r:System.Xml.dll')
$args = @('/nologo', '/target:exe', '/warn:4', '/main:LaserLayer.Tests.TestMain', "/out:$out\LaserLayerTests.exe") + $refs + $files
& $csc @args
if ($LASTEXITCODE -ne 0) { Write-Host "BUILD FAILED ($Part)"; exit 1 }
if ($Part -eq 'ALL') {
    $appFiles = $files | Where-Object { -not $_.StartsWith('tests\') }
    $args2 = @('/nologo', '/target:winexe', '/optimize+', '/warn:4', "/out:$out\LaserLayer.exe") + $refs + $appFiles
    & $csc @args2
    if ($LASTEXITCODE -ne 0) { Write-Host "BUILD FAILED (ALL app)"; exit 1 }
}
Write-Host "Build OK ($Part): $out"
$testArgs = @((Join-Path $root '_exampleinputs\original.jpg'))
if ($Shots) { $testArgs += '--ui-shots' }
& "$out\LaserLayerTests.exe" @testArgs
exit $LASTEXITCODE
