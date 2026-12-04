$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $scriptDir

Add-Type -AssemblyName System.Drawing

function New-DropBeamIcon {
    param([string]$OutPath)
    $sizes = @(16, 32, 48, 256)
    $pngList = New-Object System.Collections.Generic.List[byte[]]

    foreach ($sz in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $pad = [float]($sz * 0.06)
        $rect = New-Object System.Drawing.RectangleF($pad, $pad, ($sz - $pad * 2), ($sz - $pad * 2))
        $rad = [float]($sz * 0.24); $d = $rad * 2.0

        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $path.AddArc($rect.X, $rect.Y, $d, $d, 180, 90)
        $path.AddArc($rect.Right - $d, $rect.Y, $d, $d, 270, 90)
        $path.AddArc($rect.Right - $d, $rect.Bottom - $d, $d, $d, 0, 90)
        $path.AddArc($rect.X, $rect.Bottom - $d, $d, $d, 90, 90)
        $path.CloseFigure()

        $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
            $rect, [System.Drawing.Color]::FromArgb(255, 22, 32, 48), [System.Drawing.Color]::FromArgb(255, 11, 15, 23), 45.0)
        $g.FillPath($bgBrush, $path)

        $bdPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 56, 189, 248), [Math]::Max(1.2, $sz * 0.048))
        $g.DrawPath($bdPen, $path)

        # Crisp QR finder mini-corners + Emerald Lightning Beam in center
        $cPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(210, 56, 189, 248), [Math]::Max(1.2, $sz * 0.055))
        $m = [float]($sz * 0.21); $arm = [float]($sz * 0.12)
        $rEdge = [float]($sz - $m)
        # Top-left bracket
        $g.DrawLine($cPen, $m, ($m + $arm), $m, $m); $g.DrawLine($cPen, $m, $m, ($m + $arm), $m)
        # Top-right bracket
        $g.DrawLine($cPen, ($rEdge - $arm), $m, $rEdge, $m); $g.DrawLine($cPen, $rEdge, $m, $rEdge, ($m + $arm))
        # Bottom-left bracket
        $g.DrawLine($cPen, $m, ($rEdge - $arm), $m, $rEdge); $g.DrawLine($cPen, $m, $rEdge, ($m + $arm), $rEdge)
        # Bottom-right bracket
        $g.DrawLine($cPen, ($rEdge - $arm), $rEdge, $rEdge, $rEdge); $g.DrawLine($cPen, $rEdge, ($rEdge - $arm), $rEdge, $rEdge)

        $pts = @(
            (New-Object System.Drawing.PointF(([float]($sz * 0.55)), ([float]($sz * 0.22)))),
            (New-Object System.Drawing.PointF(([float]($sz * 0.32)), ([float]($sz * 0.53)))),
            (New-Object System.Drawing.PointF(([float]($sz * 0.49)), ([float]($sz * 0.53)))),
            (New-Object System.Drawing.PointF(([float]($sz * 0.44)), ([float]($sz * 0.78)))),
            (New-Object System.Drawing.PointF(([float]($sz * 0.68)), ([float]($sz * 0.47)))),
            (New-Object System.Drawing.PointF(([float]($sz * 0.51)), ([float]($sz * 0.47))))
        )
        $boltBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 52, 211, 153))
        $g.FillPolygon($boltBrush, $pts)

        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $pngList.Add($ms.ToArray())
        $ms.Dispose(); $boltBrush.Dispose(); $cPen.Dispose(); $bdPen.Dispose(); $bgBrush.Dispose(); $path.Dispose(); $g.Dispose(); $bmp.Dispose()
    }

    $fs = [System.IO.File]::Create($OutPath)
    $bw = New-Object System.IO.BinaryWriter($fs)
    try {
        $bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
        $offset = 6 + (16 * $sizes.Count)
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $sz = $sizes[$i]; $bytes = $pngList[$i]
            $dim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
            $bw.Write($dim); $bw.Write($dim); $bw.Write([byte]0); $bw.Write([byte]0)
            $bw.Write([uint16]1); $bw.Write([uint16]32)
            $bw.Write([uint32]$bytes.Length); $bw.Write([uint32]$offset)
            $offset += $bytes.Length
        }
        foreach ($bytes in $pngList) { $bw.Write($bytes) }
    } finally { $bw.Dispose(); $fs.Dispose() }
}

Write-Host "Generating app.ico..."
New-DropBeamIcon -OutPath (Join-Path $scriptDir "app.ico")

$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "csc.exe not found under $env:WINDIR\Microsoft.NET" }

Write-Host "Compiling DropBeam.exe..."
& $csc `
    /nologo `
    /target:winexe `
    /optimize+ `
    /platform:anycpu `
    /codepage:65001 `
    /utf8output `
    /win32icon:"$scriptDir\app.ico" `
    /win32manifest:"$scriptDir\app.manifest" `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.IO.Compression.dll `
    /reference:System.Web.Extensions.dll `
    /reference:System.Windows.Forms.dll `
    /out:"$scriptDir\DropBeam.exe" `
    "$scriptDir\Loc.cs" `
    "$scriptDir\QrEncoder.cs" `
    "$scriptDir\NetworkDiscovery.cs" `
    "$scriptDir\MobileWebUi.cs" `
    "$scriptDir\DropBeamServer.cs" `
    "$scriptDir\LocalSendEngine.cs" `
    "$scriptDir\Program.cs"

if ($LASTEXITCODE -ne 0) { throw "Compilation failed (ExitCode=$LASTEXITCODE)" }

$exeInfo = Get-Item (Join-Path $scriptDir "DropBeam.exe")
Write-Host ("Successfully built: {0} ({1:N1} KB)" -f $exeInfo.FullName, ($exeInfo.Length / 1024.0))
