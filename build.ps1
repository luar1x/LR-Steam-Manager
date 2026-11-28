# LR Steam Manager build script.
# Uses the C# compiler that ships with Windows (.NET Framework 4.x). No downloads needed.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src  = Join-Path $root 'src'
$web  = Join-Path $src 'web'
$out  = Join-Path $root 'dist'
$logo = Join-Path $root 'assets\logo.png'
New-Item -ItemType Directory -Force $out, (Join-Path $web 'img') | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe bulunamadi: $csc" }

# ---------------- assets from assets\logo.png ----------------
Add-Type -AssemblyName System.Drawing

function Get-Trimmed([System.Drawing.Bitmap]$bmp) {
  $minX = $bmp.Width; $minY = $bmp.Height; $maxX = -1; $maxY = -1
  for ($y = 0; $y -lt $bmp.Height; $y += 2) {
    for ($x = 0; $x -lt $bmp.Width; $x += 2) {
      if ($bmp.GetPixel($x, $y).A -gt 8) {
        if ($x -lt $minX) { $minX = $x }; if ($x -gt $maxX) { $maxX = $x }
        if ($y -lt $minY) { $minY = $y }; if ($y -gt $maxY) { $maxY = $y }
      }
    }
  }
  $minX = [Math]::Max(0, $minX - 2); $minY = [Math]::Max(0, $minY - 2)
  $maxX = [Math]::Min($bmp.Width - 1, $maxX + 2); $maxY = [Math]::Min($bmp.Height - 1, $maxY + 2)
  return New-Object System.Drawing.Rectangle $minX, $minY, ($maxX - $minX + 1), ($maxY - $minY + 1)
}

function New-Scaled($srcBmp, [System.Drawing.Rectangle]$rect, [int]$w, [int]$h, [bool]$square) {
  $dst = New-Object System.Drawing.Bitmap $w, $h, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($dst)
  $g.InterpolationMode = 'HighQualityBicubic'; $g.SmoothingMode = 'HighQuality'; $g.PixelOffsetMode = 'HighQuality'
  $g.Clear([System.Drawing.Color]::Transparent)
  $scale = [Math]::Min($w / $rect.Width, $h / $rect.Height)
  $dw = [int]($rect.Width * $scale); $dh = [int]($rect.Height * $scale)
  $dx = [int](($w - $dw) / 2); $dy = [int](($h - $dh) / 2)
  $g.DrawImage($srcBmp, (New-Object System.Drawing.Rectangle $dx, $dy, $dw, $dh), $rect, [System.Drawing.GraphicsUnit]::Pixel)
  $g.Dispose()
  return $dst
}

function Get-PngBytes($bmp) {
  $ms = New-Object System.IO.MemoryStream
  $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
  return ,$ms.ToArray()
}

# intermediate files live in obj\ – dist\ only receives the exe (icon and web files are embedded in it)
$obj = Join-Path $root 'obj'
New-Item -ItemType Directory -Force $obj | Out-Null
$ico = Join-Path $obj 'LRSteamManager.ico'
$webLogo = Join-Path $web 'img\logo.png'
$needAssets = (-not (Test-Path $ico)) -or (-not (Test-Path $webLogo)) -or ((Get-Item $logo).LastWriteTimeUtc -gt (Get-Item $ico).LastWriteTimeUtc) -or ((Get-Item $PSCommandPath).LastWriteTimeUtc -gt (Get-Item $ico).LastWriteTimeUtc)
if ($needAssets) {
  $srcBmp = [System.Drawing.Bitmap]::FromFile($logo)
  $rect = Get-Trimmed $srcBmp

  # web logo (max 480 px wide)
  $ww = [Math]::Min(480, $rect.Width); $wh = [int]($rect.Height * $ww / $rect.Width)
  $wb = New-Scaled $srcBmp $rect $ww $wh $false
  $wb.Save($webLogo, [System.Drawing.Imaging.ImageFormat]::Png); $wb.Dispose()

  # multi-size .ico: classic 32-bit DIB frames up to 64 px (read everywhere, never upscaled), PNG for 128/256
  $sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
  $images = @()
  foreach ($s in $sizes) {
    $b = New-Scaled $srcBmp $rect $s $s $true
    if ($s -le 64) {
      $bd = $b.LockBits((New-Object System.Drawing.Rectangle 0, 0, $s, $s), 'ReadOnly', ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb))
      $px = New-Object byte[] ($s * $s * 4)
      [System.Runtime.InteropServices.Marshal]::Copy($bd.Scan0, $px, 0, $px.Length)
      $b.UnlockBits($bd)
      $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
      $ms2 = New-Object System.IO.MemoryStream
      $w2 = New-Object System.IO.BinaryWriter $ms2
      $w2.Write([UInt32]40); $w2.Write([Int32]$s); $w2.Write([Int32]($s * 2)); $w2.Write([UInt16]1); $w2.Write([UInt16]32)
      $w2.Write([UInt32]0); $w2.Write([UInt32]($s * $s * 4 + $maskRow * $s)); $w2.Write([Int32]0); $w2.Write([Int32]0); $w2.Write([UInt32]0); $w2.Write([UInt32]0)
      for ($y = $s - 1; $y -ge 0; $y--) { $w2.Write($px, $y * $s * 4, $s * 4) }   # bottom-up BGRA rows
      $w2.Write((New-Object byte[] ($maskRow * $s)))                                # empty AND mask (alpha is used)
      $w2.Flush()
      $images += ,($ms2.ToArray())
    } else {
      $images += ,(Get-PngBytes $b)
    }
    $b.Dispose()
  }
  $srcBmp.Dispose()
  $fs = [System.IO.File]::Create($ico)
  $bw = New-Object System.IO.BinaryWriter $fs
  $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
  $offset = 6 + 16 * $sizes.Count
  for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $images[$i].Length
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([Byte]$dim); $bw.Write([Byte]$dim); $bw.Write([Byte]0); $bw.Write([Byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32); $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
    $offset += $len
  }
  foreach ($img in $images) { $bw.Write($img) }
  $bw.Close()
  Copy-Item $ico (Join-Path $web 'img\favicon.ico') -Force
  Write-Host "Ikon ve logo uretildi"
}

# ---------------- compile ----------------
$refs = 'System.Web.Extensions.dll', 'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Core.dll' | ForEach-Object { "/r:$_" }
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object { $_.FullName }
# every file under src\web is embedded as "web/<relative path>"
$res = @(Get-ChildItem $web -Recurse -File | ForEach-Object {
  $rel = $_.FullName.Substring($web.Length + 1).Replace('\', '/')
  "/resource:$($_.FullName),web/$rel"
})
$res += "/resource:$ico,app.ico"
$exe = Join-Path $out 'LRSteamManager.exe'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32icon:$ico" "/out:$exe" @refs @res @files
if ($LASTEXITCODE -ne 0) { throw "Derleme basarisiz" }
$old = Join-Path $out 'PlaySim.exe'; if (Test-Path $old) { Remove-Item $old -Force -ErrorAction SilentlyContinue }
foreach ($leftover in 'PlaySim.ico', 'LRSteamManager.ico') { $f = Join-Path $out $leftover; if (Test-Path $f) { Remove-Item $f -Force -ErrorAction SilentlyContinue } }
Write-Host "OK -> $exe"
