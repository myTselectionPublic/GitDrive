# Regenerate committed Windows icon assets from the small, repo-native SVG master.
# Run: powershell.exe -NoProfile -STA -File scripts/build-icons.ps1
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') {
    throw 'Run this script with powershell.exe -NoProfile -STA -File scripts/build-icons.ps1'
}
Add-Type -AssemblyName PresentationCore, WindowsBase
$assetDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src/GitDrive.Desktop/Assets'))
[xml]$source = [IO.File]::ReadAllText((Join-Path $assetDirectory 'GitDrive.svg'))
$drawing = New-Object Windows.Media.DrawingGroup
$brushes = @{}
$converter = New-Object Windows.Media.BrushConverter

function Get-IconBrush([string]$value) {
    if (!$value -or $value -eq 'none') { return $null }
    if ($value -match '^url\(#(.+)\)$') { return $brushes[$Matches[1]] }
    return $converter.ConvertFromInvariantString($value)
}

# Only the explicitly used SVG primitives are supported; no fonts or external renderer.
foreach ($node in $source.DocumentElement.ChildNodes) {
    switch ($node.LocalName) {
        'title' { }
        'defs' {
            foreach ($gradient in $node.ChildNodes) {
                if ($gradient.LocalName -ne 'linearGradient') { throw 'Unsupported SVG definition.' }
                $brush = New-Object Windows.Media.LinearGradientBrush
                $brush.StartPoint = New-Object Windows.Point ([double]$gradient.x1), ([double]$gradient.y1)
                $brush.EndPoint = New-Object Windows.Point ([double]$gradient.x2), ([double]$gradient.y2)
                foreach ($stop in $gradient.ChildNodes) {
                    $color = [Windows.Media.ColorConverter]::ConvertFromString($stop.GetAttribute('stop-color'))
                    $brush.GradientStops.Add((New-Object Windows.Media.GradientStop $color, ([double]$stop.offset)))
                }
                $brushes[$gradient.id] = $brush
            }
        }
        { $_ -in 'rect', 'path', 'circle' } {
            $geometry = switch ($node.LocalName) {
                'rect' {
                    $rectangle = New-Object Windows.Rect ([double]$node.x), ([double]$node.y), ([double]$node.width), ([double]$node.height)
                    New-Object Windows.Media.RectangleGeometry $rectangle, ([double]$node.rx), ([double]$node.rx)
                }
                'path' { [Windows.Media.Geometry]::Parse($node.d) }
                'circle' {
                    $center = New-Object Windows.Point ([double]$node.cx), ([double]$node.cy)
                    New-Object Windows.Media.EllipseGeometry $center, ([double]$node.r), ([double]$node.r)
                }
            }
            $pen = $null
            if ($node.GetAttribute('stroke')) {
                $pen = New-Object Windows.Media.Pen (Get-IconBrush $node.stroke), ([double]$node.GetAttribute('stroke-width'))
                $pen.StartLineCap = $pen.EndLineCap = [Windows.Media.PenLineCap]::Round
                $pen.LineJoin = [Windows.Media.PenLineJoin]::Round
            }
            $drawing.Children.Add((New-Object Windows.Media.GeometryDrawing (Get-IconBrush $node.fill), $pen, $geometry))
        }
        default { throw "Unsupported SVG primitive: $($node.LocalName)" }
    }
}
$drawing.Freeze()
$frames = foreach ($size in @(16, 20, 24, 32, 48, 64, 128, 256)) {
    $visual = New-Object Windows.Media.DrawingVisual
    $context = $visual.RenderOpen()
    $context.PushTransform((New-Object Windows.Media.ScaleTransform ($size / 64.0), ($size / 64.0)))
    $context.DrawDrawing($drawing)
    $context.Close()
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $memory = New-Object IO.MemoryStream
    try { $encoder.Save($memory); [pscustomobject]@{ Size = $size; Bytes = $memory.ToArray(); Bitmap = $bitmap } }
    finally { $memory.Dispose() }
}

$iconPath = Join-Path $assetDirectory 'GitDrive.ico'
$stream = [IO.File]::Create($iconPath)
$writer = New-Object IO.BinaryWriter $stream
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = if ($frame.Size -eq 256) { 0 } else { $frame.Size }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frame.Bytes.Length); $writer.Write([uint32]$offset)
        $offset += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Bytes) }
} finally { $writer.Dispose() }
[IO.File]::WriteAllBytes((Join-Path $assetDirectory 'GitDrive.png'), ($frames | Where-Object Size -eq 256).Bytes)

# Render exact-size frames on light and dark backgrounds for visual QA.
$previewDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../artifacts/icons'))
[IO.Directory]::CreateDirectory($previewDirectory) | Out-Null
$preview = New-Object Windows.Media.DrawingVisual
$context = $preview.RenderOpen()
$context.DrawRectangle((Get-IconBrush '#F4F7FB'), $null, (New-Object Windows.Rect 0, 0, 560, 180))
$context.DrawRectangle((Get-IconBrush '#142B46'), $null, (New-Object Windows.Rect 0, 180, 560, 180))
foreach ($row in @(0, 1)) {
    $left = 16
    foreach ($frame in ($frames | Where-Object Size -le 128)) {
        $context.DrawImage($frame.Bitmap, (New-Object Windows.Rect $left, ($row * 180 + 16), $frame.Size, $frame.Size))
        $left += $frame.Size + 18
    }
}
$context.Close()
$previewBitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap 560, 360, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
$previewBitmap.Render($preview)
$previewEncoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
$previewEncoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($previewBitmap))
$previewStream = [IO.File]::Create((Join-Path $previewDirectory 'icon-preview.png'))
try { $previewEncoder.Save($previewStream) } finally { $previewStream.Dispose() }
Write-Output "Generated $iconPath with $($frames.Count) sizes (16-256 px), PNG and a light/dark preview."
