using namespace System.Drawing
using namespace System.Drawing.Drawing2D
Add-Type -AssemblyName System.Drawing
$sizes = @(16, 20, 24, 32, 48, 64, 128, 256)
$file = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot '..\build\AudioHub.ico')))
try {
    $file.Write([int16]0)
    $file.Write([int16]1)
    $file.Write([int16]$sizes.Count)
    $data = [IO.MemoryStream]::new()
    $rect = [Rectangle]::new(0,0,48,48)
    $gradient = [LinearGradientBrush]::new($rect, [Color]::FromArgb(115,102,240), [Color]::FromArgb(65,52,181), [single]45)
    $shape = [GraphicsPath]::new()
    $shape.AddArc(0,0,26,26,180,90)
    $shape.AddArc(22,0,26,26,270,90)
    $shape.AddArc(22,22,26,26,0,90)
    $shape.AddArc(0,22,26,26,90,90)
    $shape.CloseFigure()
    $pen = [Pen]::new([Color]::White, [single]3.8)
    $pen.StartCap = $pen.EndCap = [LineCap]::Round
    foreach ($n in $sizes) {
        $bmp = [Bitmap]::new($n,$n)
        $canvas = [Graphics]::FromImage($bmp)
        $canvas.SmoothingMode = [SmoothingMode]::AntiAlias
        $canvas.ScaleTransform($n/48.0, $n/48.0)
        $canvas.FillPath($gradient, $shape)
        $x = 10
        foreach ($h in 4,9,14,7,4) {
            $canvas.DrawLine($pen,$x,(24-$h),$x,(24+$h))
            $x += 7
        }
        $png = [IO.MemoryStream]::new()
        $bmp.Save($png, [Imaging.ImageFormat]::Png)
        $file.Write([byte]($n%256))
        $file.Write([byte]($n%256))
        $file.Write([int16]0)
        $file.Write([int16]1)
        $file.Write([int16]32)
        $file.Write([int32]$png.Length)
        $file.Write([int32](6 + 16*$sizes.Count + $data.Length))
        $png.WriteTo($data)
        $png.Dispose()
        $canvas.Dispose()
        $bmp.Dispose()
    }
    $file.Write($data.ToArray())
    $data.Dispose()
    $pen.Dispose()
    $shape.Dispose()
    $gradient.Dispose()
} finally { $file.Dispose() }
