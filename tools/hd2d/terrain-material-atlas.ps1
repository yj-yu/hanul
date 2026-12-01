param(
    [Parameter(Mandatory)] [string] $Source,
    [Parameter(Mandatory)] [string] $OutputPath,
    [ValidateRange(1, 16)] [int] $Grid = 4,
    [ValidateRange(32, 1024)] [int] $CellSize = 128
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$cell = $CellSize
$band = 11
$sourceImage = [Drawing.Bitmap]::new((Resolve-Path -LiteralPath $Source).Path)
$output = [Drawing.Bitmap]::new($grid * $cell, $grid * $cell, [Drawing.Imaging.PixelFormat]::Format24bppRgb)
$destination = [Drawing.Graphics]::FromImage($output)

function Mix-Pixel([Drawing.Color] $a, [Drawing.Color] $b, [double] $weight) {
    return [Drawing.Color]::FromArgb(
        [int][Math]::Round($a.R + ($b.R - $a.R) * $weight),
        [int][Math]::Round($a.G + ($b.G - $a.G) * $weight),
        [int][Math]::Round($a.B + ($b.B - $a.B) * $weight))
}

try {
    for ($row = 0; $row -lt $grid; $row++) {
        for ($column = 0; $column -lt $grid; $column++) {
            $patch = [Drawing.Bitmap]::new($cell, $cell)
            try {
                $left = [int][Math]::Round($column * $sourceImage.Width / $grid)
                $right = [int][Math]::Round(($column + 1) * $sourceImage.Width / $grid)
                $top = [int][Math]::Round($row * $sourceImage.Height / $grid)
                $bottom = [int][Math]::Round(($row + 1) * $sourceImage.Height / $grid)
                $pad = [int][Math]::Floor([Math]::Min($right - $left, $bottom - $top) * 0.047)
                $crop = [Drawing.Rectangle]::new($left + $pad, $top + $pad, $right - $left - 2 * $pad, $bottom - $top - 2 * $pad)
                $surface = [Drawing.Graphics]::FromImage($patch)
                try {
                    $surface.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                    $surface.DrawImage($sourceImage, [Drawing.Rectangle]::new(0, 0, $cell, $cell), $crop, [Drawing.GraphicsUnit]::Pixel)
                } finally {
                    $surface.Dispose()
                }

                # Crossfade mirrored strips at each pair of edges without borrowing from a neighboring material.
                for ($distance = 0; $distance -lt $band; $distance++) {
                    $t = $distance / ($band - 1.0)
                    $weight = 0.5 * (1.0 - $t * $t * (3.0 - 2.0 * $t))
                    $opposite = $cell - $distance - 1
                    for ($along = 0; $along -lt $cell; $along++) {
                        $a = $patch.GetPixel($distance, $along)
                        $b = $patch.GetPixel($opposite, $along)
                        $patch.SetPixel($distance, $along, (Mix-Pixel $a $b $weight))
                        $patch.SetPixel($opposite, $along, (Mix-Pixel $b $a $weight))
                    }
                }
                for ($distance = 0; $distance -lt $band; $distance++) {
                    $t = $distance / ($band - 1.0)
                    $weight = 0.5 * (1.0 - $t * $t * (3.0 - 2.0 * $t))
                    $opposite = $cell - $distance - 1
                    for ($along = 0; $along -lt $cell; $along++) {
                        $a = $patch.GetPixel($along, $distance)
                        $b = $patch.GetPixel($along, $opposite)
                        $patch.SetPixel($along, $distance, (Mix-Pixel $a $b $weight))
                        $patch.SetPixel($along, $opposite, (Mix-Pixel $b $a $weight))
                    }
                }

                $destination.DrawImageUnscaled($patch, $cell * $column, $cell * $row)
            } finally {
                $patch.Dispose()
            }
        }
    }

    $target = [IO.Path]::GetFullPath($OutputPath)
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object MimeType -eq 'image/jpeg'
    $settings = [Drawing.Imaging.EncoderParameters]::new(1)
    try {
        $settings.Param[0] = [Drawing.Imaging.EncoderParameter]::new([Drawing.Imaging.Encoder]::Quality, [long]92)
        $output.Save($target, $codec, $settings)
    } finally {
        $settings.Dispose()
    }
} finally {
    $destination.Dispose()
    $output.Dispose()
    $sourceImage.Dispose()
}
