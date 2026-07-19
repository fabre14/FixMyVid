$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Drawing

$baseDir = Split-Path -Path $MyInvocation.MyCommand.Path -Parent
$iconPath = Join-Path -Path $baseDir -ChildPath "VideoFixer.ico"

$bitmap = New-Object System.Drawing.Bitmap 64, 64
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$graphics.Clear([System.Drawing.Color]::Transparent)

function New-RoundedRectanglePath {
    param(
        [int]$X,
        [int]$Y,
        [int]$Width,
        [int]$Height,
        [int]$Radius
    )

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $diameter = $Radius * 2
    $path.AddArc($X, $Y, $diameter, $diameter, 180, 90)
    $path.AddArc($X + $Width - $diameter, $Y, $diameter, $diameter, 270, 90)
    $path.AddArc($X + $Width - $diameter, $Y + $Height - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc($X, $Y + $Height - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

$bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.Rectangle 0, 0, 64, 64),
    [System.Drawing.Color]::FromArgb(14, 116, 144),
    [System.Drawing.Color]::FromArgb(15, 23, 42),
    45
)
$graphics.FillEllipse($bgBrush, 3, 3, 58, 58)

$screenBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(226, 232, 240))
$screenPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(8, 47, 73), 3)
$screenPath = New-RoundedRectanglePath -X 14 -Y 17 -Width 36 -Height 25 -Radius 5
$graphics.FillPath($screenBrush, $screenPath)
$graphics.DrawPath($screenPen, $screenPath)

$playBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(14, 116, 144))
$play = New-Object System.Drawing.Drawing2D.GraphicsPath
$play.AddPolygon(@(
    (New-Object System.Drawing.Point 28, 24),
    (New-Object System.Drawing.Point 28, 35),
    (New-Object System.Drawing.Point 38, 30)
))
$graphics.FillPath($playBrush, $play)

$checkPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(34, 197, 94), 6)
$checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
$checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
$graphics.DrawLines($checkPen, @(
    (New-Object System.Drawing.Point 20, 46),
    (New-Object System.Drawing.Point 29, 54),
    (New-Object System.Drawing.Point 47, 39)
))

$handle = $bitmap.GetHicon()
$icon = [System.Drawing.Icon]::FromHandle($handle)
$stream = [System.IO.File]::Create($iconPath)
try {
    $icon.Save($stream)
}
finally {
    $stream.Dispose()
    $icon.Dispose()
    $graphics.Dispose()
    $bitmap.Dispose()
}

Write-Host "Icono creado: $iconPath" -ForegroundColor Green
