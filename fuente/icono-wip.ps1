# Dibuja WipFolders\wip.ico, el icono de los archivos .wip: una hoja con una casilla marcada y lineas de tareas.
# Uso: pwsh -File fuente\icono-wip.ps1 [-Muestra captura.png]
param([string]$Muestra)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$azul = [Drawing.Color]::FromArgb(43, 102, 221)
$azulClaro = [Drawing.Color]::FromArgb(205, 221, 250)
$gris = [Drawing.Color]::FromArgb(168, 182, 206)

function Get-Redondo($x, $y, $w, $h, $r) {
    $p = [Drawing.Drawing2D.GraphicsPath]::new()
    $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
    $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $p.CloseFigure(); , $p
}

function New-Dibujo([int]$n) {
    $b = [Drawing.Bitmap]::new($n, $n)
    $g = [Drawing.Graphics]::FromImage($b)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.ScaleTransform($n / 256, $n / 256)
    $chico = $n -le 24
    # La hoja, con la esquina doblada.
    $hoja = [Drawing.Drawing2D.GraphicsPath]::new()
    $hoja.AddArc(34, 10, 36, 36, 180, 90); $hoja.AddLine(52, 10, 154, 10); $hoja.AddLine(154, 10, 222, 78); $hoja.AddLine(222, 78, 222, 228)
    $hoja.AddArc(186, 210, 36, 36, 0, 90); $hoja.AddArc(34, 210, 36, 36, 90, 90); $hoja.CloseFigure()
    $g.FillPath([Drawing.Brushes]::White, $hoja)
    $doblez = [Drawing.PointF[]]@([Drawing.PointF]::new(154, 10), [Drawing.PointF]::new(154, 78), [Drawing.PointF]::new(222, 78))
    $g.FillPolygon([Drawing.SolidBrush]::new($azulClaro), $doblez)
    $ancho = if ($chico) { 18 } elseif ($n -le 48) { 12 } else { 8 }
    $l = [Drawing.Pen]::new($azul, $ancho); $l.LineJoin = 'Round'
    $g.DrawPath($l, $hoja)
    if (-not $chico) { $g.DrawLines($l, [Drawing.PointF[]]@([Drawing.PointF]::new(154, 10), [Drawing.PointF]::new(154, 78), [Drawing.PointF]::new(222, 78))) }
    # La casilla marcada (en los tamanos chicos, sola y mas grande).
    if ($chico) { $x = 72; $y = 100; $t = 112 } else { $x = 62; $y = 100; $t = 58 }
    $g.FillPath([Drawing.SolidBrush]::new($azul), (Get-Redondo $x $y $t $t ($t * 0.2)))
    $v = [Drawing.Pen]::new([Drawing.Color]::White, $t * 0.14); $v.StartCap = $v.EndCap = 'Round'; $v.LineJoin = 'Round'
    $g.DrawLines($v, [Drawing.PointF[]]@([Drawing.PointF]::new($x + $t * .24, $y + $t * .52), [Drawing.PointF]::new($x + $t * .43, $y + $t * .70), [Drawing.PointF]::new($x + $t * .77, $y + $t * .31)))
    if (-not $chico) {
        # La tarea siguiente, sin marcar, y las lineas de texto.
        $c = [Drawing.Pen]::new($azul, [Math]::Max(6, 256 / $n))
        $g.DrawPath($c, (Get-Redondo 65 177 52 46 10))
        $r = [Drawing.Pen]::new($gris, 14); $r.StartCap = $r.EndCap = 'Round'
        $g.DrawLine($r, 142, 129, 192, 129); $g.DrawLine($r, 142, 200, 192, 200)
    }
    $g.Dispose(); , $b
}

$tamanos = 16, 20, 24, 32, 40, 48, 64, 128, 256
$png = foreach ($n in $tamanos) { $m = [IO.MemoryStream]::new(); (New-Dibujo $n).Save($m, [Drawing.Imaging.ImageFormat]::Png); , $m.ToArray() }
$sal = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($sal)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$tamanos.Count)
$pos = 6 + 16 * $tamanos.Count
for ($i = 0; $i -lt $tamanos.Count; $i++) {
    $n = $tamanos[$i] % 256                      # 256 se escribe como 0
    $w.Write([byte]$n); $w.Write([byte]$n); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$png[$i].Length); $w.Write([uint32]$pos); $pos += $png[$i].Length
}
foreach ($x in $png) { $w.Write([byte[]]$x) }
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'WipFolders\wip.ico'), $sal.ToArray())

if ($Muestra) {
    $b = [Drawing.Bitmap]::new(640, 290); $g = [Drawing.Graphics]::FromImage($b); $g.Clear([Drawing.Color]::FromArgb(245, 245, 245)); $x = 10
    foreach ($n in 256, 128, 64, 48, 32, 24, 16) { $g.DrawImage((New-Dibujo $n), $x, 10, $n, $n); $x += $n + 8 }
    $b.Save($Muestra)
}
