param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$expected = '0B5F0418EB1E686190C5D33BB54C400B1F9ED58813B5E34AA5E573A5197302B5'
if ((Get-FileHash -LiteralPath $Source -Algorithm SHA256).Hash -ne $expected) {
    throw 'Source must be the recorded Poly Haven Rock 01 1K diffuse JPG.'
}

Add-Type -AssemblyName System.Drawing.Common
$original = [Drawing.Bitmap]::new((Resolve-Path -LiteralPath $Source).Path)
$size = 48
$pixel = [Drawing.Bitmap]::new($size, $size)
$painter = [Drawing.Graphics]::FromImage($pixel)
try {
    $painter.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $painter.DrawImage($original, 0, 0, $size, $size)
    $tones = @(48, 88, 128, 168, 208)
    for ($y = 0; $y -lt $size; $y++) {
        for ($x = 0; $x -lt $size; $x++) {
            $sample = $pixel.GetPixel($x, $y)
            $luma = 0.2126 * $sample.R + 0.7152 * $sample.G + 0.0722 * $sample.B
            $step = [Math]::Clamp([int][Math]::Floor(($luma - 55) / 27), 0, $tones.Count - 1)
            $tone = $tones[$step]
            $pixel.SetPixel($x, $y, [Drawing.Color]::FromArgb($tone, $tone, $tone))
        }
    }
    $pixel.Save($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath), [Drawing.Imaging.ImageFormat]::Png)
}
finally {
    $painter.Dispose()
    $pixel.Dispose()
    $original.Dispose()
}
