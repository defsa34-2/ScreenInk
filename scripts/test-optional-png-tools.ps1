$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing,System.IO.Compression,System.IO.Compression.FileSystem,System.Windows.Forms
$release = (Resolve-Path 'source/bin/Release').Path
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $release 'ScreenInk.exe'))
$flags = [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Instance
$static = [Reflection.BindingFlags]::NonPublic -bor [Reflection.BindingFlags]::Static
$optimization = $assembly.GetType('ScreenInk.PngOptimization',$true)
$tools = $assembly.GetType('ScreenInk.ExternalPngTools',$true)
$dir = Join-Path $env:RUNNER_TEMP ('screenink-optional-' + [Guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory $dir)
$oxi = Join-Path $release 'oxipng.exe'
$backup = Join-Path $dir 'oxipng.exe'
$quant = Join-Path $release 'pngquant.exe'
if (Test-Path -LiteralPath $quant) { throw 'The real pngquant must not be staged with ScreenInk.' }
$inputPath = Join-Path $dir 'original.png'
$bitmap = [Drawing.Bitmap]::new(96,96)
try {
  $random = [Random]::new(42)
  for ($y=0; $y -lt 96; $y++) {
    for ($x=0; $x -lt 96; $x++) {
      $bitmap.SetPixel($x,$y,[Drawing.Color]::FromArgb(255,$random.Next(256),$random.Next(256),$random.Next(256)))
    }
  }
  $bitmap.Save($inputPath,[Drawing.Imaging.ImageFormat]::Png)
} finally { $bitmap.Dispose() }
$original = [IO.File]::ReadAllBytes($inputPath)
function Check-Optimization([int]$level,[int]$colors,[int]$expectedWarnings,[bool]$expectIdentical) {
  $context = [Activator]::CreateInstance($optimization,$flags,$null,[object[]]@($level,$colors),$null)
  $src = [IO.MemoryStream]::new($original)
  $dest = [IO.MemoryStream]::new()
  try {
    $optimization.GetMethod('Copy',$flags).Invoke($context,[object[]]@($src,$dest,[Drawing.Size]::new(96,96)))
    $warnings = $optimization.GetProperty('Warnings',$flags).GetValue($context)
    if ($warnings.Length -ne $expectedWarnings) { throw "Unexpected warning count: $($warnings -join '; ')" }
    if ($expectIdentical -and [Convert]::ToBase64String($dest.ToArray()) -ne [Convert]::ToBase64String($original)) {
      throw 'Missing/failed tools must preserve image bytes.'
    }
    if ($dest.Length -gt $original.Length) { throw 'An optimization must never increase image size.' }
    $dest.Position = 0
    $result = [Drawing.Bitmap]::new($dest)
    try { if ($result.Width -ne 96 -or $result.Height -ne 96) { throw 'Unexpected image dimensions.' } }
    finally { $result.Dispose() }
    if ($colors -ne 0 -and $expectedWarnings -eq 0 -and -not $expectIdentical -and $dest.Length -ge $original.Length) {
      throw 'The simulated indexed output should be smaller.'
    }
  } finally { $src.Dispose(); $dest.Dispose() }
  if ([Convert]::ToBase64String([IO.File]::ReadAllBytes($inputPath)) -ne [Convert]::ToBase64String($original)) {
    throw 'History input was modified.'
  }
}
try {
  # Actual Oxipng only (and optional no-op).
  Check-Optimization 2 0 0 $false
  Check-Optimization 0 0 0 $true
  Move-Item -LiteralPath $oxi -Destination $backup
  # Neither tool, including requests made before the executable was removed.
  Check-Optimization 2 256 2 $true
  # A test-only CLI double; this is NOT pngquant and is never packaged.
  $stubSource = Join-Path $dir 'QuantizationTestDouble.cs'
  @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
class QuantizationTestDouble
{
    public static int Main(string[] args)
    {
        if (args.Length != 6 || args[0] != "--skip-if-larger" || args[1] != "--output" ||
            args[4] != "--" || (args[3] != "256" && args[3] != "128" && args[3] != "64")) return 41;
        using (var source = Image.FromFile(args[5]))
        using (var output = new Bitmap(source.Width, source.Height, PixelFormat.Format8bppIndexed))
            output.Save(args[2], ImageFormat.Png);
        return 0;
    }
}
'@ | Set-Content -LiteralPath $stubSource -Encoding UTF8
  $csc = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
  & $csc /nologo /target:exe /reference:System.Drawing.dll "/out:$quant" $stubSource
  if ($LASTEXITCODE -ne 0) { throw 'Test double failed to compile.' }
  # pngquant only, followed by both tools.
  foreach ($colors in 256,128,64) { Check-Optimization 0 $colors 0 $false }
  Move-Item -LiteralPath $backup -Destination $oxi
  Check-Optimization 4 256 0 $false
  # Both absent/invalid EXEs must degrade without throwing.
  Remove-Item -LiteralPath $quant -Force
  [IO.File]::WriteAllText($quant,'invalid executable')
  Check-Optimization 0 256 1 $true
  Move-Item -LiteralPath $oxi -Destination $backup
  [IO.File]::WriteAllText($oxi,'invalid executable')
  Check-Optimization 2 0 1 $true
} finally {
  if (Test-Path -LiteralPath $quant) { Remove-Item -LiteralPath $quant -Force }
  if (Test-Path -LiteralPath $backup) {
    if (Test-Path -LiteralPath $oxi) { Remove-Item -LiteralPath $oxi -Force }
    Move-Item -LiteralPath $backup -Destination $oxi
  }
  Remove-Item -LiteralPath $dir -Recurse -Force
}
