# Fotografia la ventana principal de un proceso (PrintWindow, tambien si la tapa otra) y la guarda en PNG.
param([int]$Proceso, [string]$Salida)
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Ven {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Ri, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out R r, int n);
}
'@
[Ven]::SetProcessDPIAware() | Out-Null
$h = [IntPtr]::Zero
for ($i = 0; $i -lt 60 -and $h -eq [IntPtr]::Zero; $i++) {
    Start-Sleep -Milliseconds 250
    $p = Get-Process -Id $Proceso -ErrorAction Stop
    $h = $p.MainWindowHandle
}
if ($h -eq [IntPtr]::Zero) { throw 'La ventana no aparecio.' }
Start-Sleep -Milliseconds 800
$r = New-Object Ven+R
[Ven]::GetWindowRect($h, [ref]$r) | Out-Null
$bmp = New-Object System.Drawing.Bitmap ($r.Ri - $r.L), ($r.B - $r.T)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$dc = $g.GetHdc()
[Ven]::PrintWindow($h, $dc, 2) | Out-Null
$g.ReleaseHdc($dc); $g.Dispose()
# Sin los bordes invisibles de Windows 11 (salen negros): solo el marco visible.
$v = New-Object Ven+R
if ([Ven]::DwmGetWindowAttribute($h, 9, [ref]$v, 16) -eq 0) {
    $zona = New-Object System.Drawing.Rectangle ($v.L - $r.L), ($v.T - $r.T), ($v.Ri - $v.L), ($v.B - $v.T)
    $recorte = $bmp.Clone($zona, $bmp.PixelFormat)
    $bmp.Dispose()
    $bmp = $recorte
}
$bmp.Save($Salida, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
