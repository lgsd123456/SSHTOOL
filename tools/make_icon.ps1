Add-Type -AssemblyName System.Drawing
[void][System.IO.Directory]::CreateDirectory("F:\amazon\workspace\SSHTool\Assets")
function Add-RoundRect($path,$x,$y,$w,$h,$r){
 $dd = 2.0*$r
 $path.AddArc($x, $y, $dd, $dd, 180, 90)
 $path.AddArc($x+$w-$dd, $y, $dd, $dd, 270, 90)
 $path.AddArc($x+$w-$dd, $y+$h-$dd, $dd, $dd, 0, 90)
 $path.AddArc($x, $y+$h-$dd, $dd, $dd, 90, 90)
 $path.CloseFigure()
}
function Draw-Icon($sz){
 $bmp = New-Object System.Drawing.Bitmap($sz,$sz,[System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
 $g = [System.Drawing.Graphics]::FromImage($bmp)
 $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
 $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
 $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
 $pad = [double]$sz*0.055
 $rw = [double]$sz - 2.0*$pad
 $rad = [double]$sz*0.22
 $path = New-Object System.Drawing.Drawing2D.GraphicsPath
 Add-RoundRect $path $pad $pad $rw $rw $rad
 $rect = New-Object System.Drawing.RectangleF($pad,$pad,$rw,$rw)
 $c1 = [System.Drawing.Color]::FromArgb(255,56,150,236)
 $c2 = [System.Drawing.Color]::FromArgb(255,9,32,58)
 $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect,$c1,$c2,90)
 $g.FillPath($brush,$path)
 $penB = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(70,255,255,255), [single]([Math]::Max(1.0,$sz*0.012)))
 $g.DrawPath($penB,$path)
 $pw = [single]([double]$sz*0.105)
 $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,240,244,248), $pw)
 $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
 $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
 $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
 $p1 = New-Object System.Drawing.PointF([single]($sz*0.31),[single]($sz*0.33))
 $p2 = New-Object System.Drawing.PointF([single]($sz*0.49),[single]($sz*0.50))
 $p3 = New-Object System.Drawing.PointF([single]($sz*0.31),[single]($sz*0.67))
 $pts = [System.Drawing.PointF[]]@($p1,$p2,$p3)
 $g.DrawLines($pen, $pts)
 $pen2 = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255,61,220,132), $pw)
 $pen2.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
 $pen2.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
 $u1 = New-Object System.Drawing.PointF([single]($sz*0.55),[single]($sz*0.65))
 $u2 = New-Object System.Drawing.PointF([single]($sz*0.71),[single]($sz*0.65))
 $g.DrawLine($pen2,$u1,$u2)
 $g.Dispose()
 return $bmp
}
$sizes = @(16,32,48,64,128,256)
$blobs = New-Object System.Collections.ArrayList
foreach($sz in $sizes){
 $bmp = Draw-Icon $sz
 if($sz -eq 256){ $bmp.Save("F:\amazon\workspace\SSHTool\Assets\AppIcon.png",[System.Drawing.Imaging.ImageFormat]::Png) }
 $ms = New-Object System.IO.MemoryStream
 $bmp.Save($ms,[System.Drawing.Imaging.ImageFormat]::Png)
 [void]$blobs.Add($ms.ToArray())
 $bmp.Dispose()
}
$out = "F:\amazon\workspace\SSHTool\Assets\AppIcon.ico"
$fs = New-Object System.IO.FileStream($out,[System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + 16*$sizes.Count
for($i=0;$i -lt $sizes.Count;$i++){
 $sz = $sizes[$i]
 $len = $blobs[$i].Length
 $wb = if($sz -ge 256){0}else{$sz}
 $bw.Write([byte]$wb)
 $bw.Write([byte]$wb)
 $bw.Write([byte]0)
 $bw.Write([byte]0)
 $bw.Write([UInt16]1)
 $bw.Write([UInt16]32)
 $bw.Write([UInt32]$len)
 $bw.Write([UInt32]$offset)
 $offset += $len
}
for($i=0;$i -lt $sizes.Count;$i++){ $bw.Write($blobs[$i]) }
$bw.Flush(); $fs.Close()
Write-Output ("ICO=" + (Get-Item $out).Length + " PNG=" + (Get-Item "F:\amazon\workspace\SSHTool\Assets\AppIcon.png").Length)
