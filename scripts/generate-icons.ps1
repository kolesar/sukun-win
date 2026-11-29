<#
.SYNOPSIS
    Generates the Sukun application icon (multi-resolution .ico) and a 256 px PNG mark.

.DESCRIPTION
    The icon is a calm mint tile with a white crescent and a single breathing dot. It is drawn at
    high resolution and downsampled per frame so 16 px tray/taskbar sizes stay legible.

    Run from anywhere:  powershell -ExecutionPolicy Bypass -File scripts/generate-icons.ps1
#>
[CmdletBinding()]
param(
    [string]$OutputDirectory
)
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $scriptDirectory = Split-Path -Parent $MyInvocation.MyCommand.Definition
    $OutputDirectory = Join-Path (Split-Path -Parent $scriptDirectory) 'src\Sukun.App\Assets'
}

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class SukunIconArt
{
    private static readonly Color Top = Color.FromArgb(255, 125, 243, 220);
    private static readonly Color Bottom = Color.FromArgb(255, 11, 107, 99);
    private static readonly Color Ink = Color.FromArgb(255, 4, 33, 29);
    private static readonly Color Paper = Color.FromArgb(255, 247, 251, 250);

    public static Bitmap Render(int size)
    {
        int scale = size <= 32 ? 8 : 4;
        int canvas = size * scale;
        var bitmap = new Bitmap(canvas, canvas, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pad = canvas * 0.035f;
            var tile = new RectangleF(pad, pad, canvas - pad * 2, canvas - pad * 2);
            float radius = tile.Width * 0.255f;
            using (var path = Rounded(tile, radius))
            using (var brush = new LinearGradientBrush(tile, Top, Bottom, 55f))
            {
                g.FillPath(brush, path);
            }

            // A soft inner contour keeps the tile crisp on light and dark taskbars.
            using (var path = Rounded(tile, radius))
            using (var pen = new Pen(Color.FromArgb(46, 255, 255, 255), Math.Max(1f, canvas * 0.012f)))
            {
                g.DrawPath(pen, path);
            }

            // Crescent: outer disc minus an offset disc (even-odd fill).
            float cx = canvas * 0.50f;
            float cy = canvas * 0.50f;
            float outer = canvas * 0.30f;
            float inner = canvas * 0.23f;
            var crescent = new GraphicsPath(FillMode.Alternate);
            crescent.AddEllipse(cx - outer, cy - outer, outer * 2f, outer * 2f);
            crescent.AddEllipse(cx - inner + canvas * 0.145f, cy - inner - canvas * 0.03f, inner * 2f, inner * 2f);
            using (var brush = new SolidBrush(Paper))
            {
                g.FillPath(brush, crescent);
            }
            crescent.Dispose();




        }

        var result = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(result))
        {
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(bitmap, new Rectangle(0, 0, size, size));
        }
        bitmap.Dispose();
        return result;
    }

    public static byte[] EncodeDib(Bitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        int maskStride = ((width + 31) / 32) * 4;
        int xorSize = width * height * 4;
        int maskSize = maskStride * height;
        using (var memory = new MemoryStream())
        using (var writer = new BinaryWriter(memory))
        {
            writer.Write(40);
            writer.Write(width);
            writer.Write(height * 2);
            writer.Write((short)1);
            writer.Write((short)32);
            writer.Write(0);
            writer.Write(xorSize + maskSize);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);
            writer.Write(0);

            var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                var row = new byte[width * 4];
                for (int y = height - 1; y >= 0; y--)
                {
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), row, 0, row.Length);
                    writer.Write(row);
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            var maskRow = new byte[maskStride];
            for (int y = 0; y < height; y++)
            {
                writer.Write(maskRow);
            }
            writer.Flush();
            return memory.ToArray();
        }
    }
    private static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2f;
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
'@

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$frames = @()
foreach ($size in $sizes) {
    $bitmap = [SukunIconArt]::Render($size)
    $frames += ,@{ Size = $size; Bytes = [SukunIconArt]::EncodeDib($bitmap) }
    $bitmap.Dispose()
}

$icoPath = Join-Path $OutputDirectory 'sukun.ico'
$stream = [System.IO.File]::Create($icoPath)
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($frame in $frames) {
    $dimension = if ($frame.Size -ge 256) { 0 } else { $frame.Size }
    $writer.Write([byte]$dimension)
    $writer.Write([byte]$dimension)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$frame.Bytes.Length)
    $writer.Write([UInt32]$offset)
    $offset += $frame.Bytes.Length
}
foreach ($frame in $frames) { $writer.Write($frame.Bytes) }
$writer.Flush()
$writer.Close()
$stream.Close()

$mark = [SukunIconArt]::Render(256)
$mark.Save((Join-Path $OutputDirectory 'sukun-mark.png'), [System.Drawing.Imaging.ImageFormat]::Png)
$mark.Dispose()

Write-Host "Wrote $icoPath with $($frames.Count) frames."
Write-Host "Wrote $(Join-Path $OutputDirectory 'sukun-mark.png')."
