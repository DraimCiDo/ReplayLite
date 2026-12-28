$ff = Resolve-Path bin/ffmpeg.exe; $fp = Resolve-Path bin/ffprobe.exe
& $ff -hide_banner -h filter=gfxcapture
& $ff -hide_banner -h filter=scale_d3d11
Get-CimInstance Win32_VideoController | Format-List Name,DriverVersion
foreach ($a in ':0',':1',':2','',':0,vendor_id=0x1414') { Write-Output "--- d3d11va=x$a"; & $ff -hide_banner -loglevel verbose -init_hw_device "d3d11va=x$a" -f lavfi -i nullsrc -frames:v 1 -f null - 2>&1 | Select-String 'D3D11|Device|adapter|fail' | Select-Object -First 4 }

$code = @'
using System;using System.Drawing;using System.Windows.Forms;using System.Runtime.InteropServices;
public class W:Form{[DllImport("user32.dll")]static extern bool SetProcessDPIAware();
[STAThread]public static void Main(string[] a){SetProcessDPIAware();var f=new W{FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Location=new Point(100,60),Size=new Size(int.Parse(a[0]),int.Parse(a[1])),BackColor=Color.Red,ShowInTaskbar=true,Text="probe"};
int n=0;var p=new Panel{BackColor=Color.Lime,Size=new Size(100,100)};f.Controls.Add(p);var t=new Timer{Interval=30};t.Tick+=delegate{n++;p.Left=n*5%400;if(a.Length>2&&n*30>int.Parse(a[2]))f.Close();if(a.Length>3&&n==60)f.Size=new Size(400,400);};t.Start();f.Shown+=delegate{Console.WriteLine(f.Handle.ToInt64());Console.Out.Flush();};Application.Run(f);}}
'@
Set-Content w.cs $code
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:w.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll w.cs
function Win($a) { $i = [Diagnostics.ProcessStartInfo]::new((Resolve-Path w.exe), $a); $i.RedirectStandardOutput = $true; $i.UseShellExecute = $false; $p = [Diagnostics.Process]::Start($i); $h = $p.StandardOutput.ReadLine(); Start-Sleep -Milliseconds 500; return @($p, $h) }
function Cap($name, $source, $extra) {
  Write-Output "=== $name"; $sw = [Diagnostics.Stopwatch]::StartNew()
  & $ff -hide_banner -loglevel warning -y -init_hw_device d3d11va=capture:0 -filter_hw_device capture -filter_complex "$source,hwdownload,format=bgra,format=yuv420p[v]" -map "[v]" @extra -c:v libx264 -preset ultrafast -fps_mode vfr "$name.mp4" 2>&1 | Select-Object -First 15
  Write-Output "exit $LASTEXITCODE in $($sw.ElapsedMilliseconds)"
  if (Test-Path "$name.mp4") { & $fp -v error -count_frames -show_entries stream=width,height,nb_read_frames,duration -of csv=p=0 "$name.mp4"; & $ff -v error -y -sseof -0.4 -i "$name.mp4" -frames:v 1 "$name.png" }
}
$w = Win '640 360'
Cap 'window' "gfxcapture=hwnd=$($w[1]):max_framerate=30:capture_cursor=0:display_border=0" @('-t','3')
Cap 'scaled' "gfxcapture=hwnd=$($w[1]):max_framerate=30:capture_cursor=0:display_border=0:width=320:height=240:resize_mode=scale_aspect:scale_mode=bicubic" @('-t','3')
Cap 'd3dscale' "gfxcapture=hwnd=$($w[1]):max_framerate=30,scale_d3d11=320:180:format=nv12,hwdownload,format=nv12" @('-t','2')
Cap 'monitor' "gfxcapture=monitor_idx=0:max_framerate=30:width=640:height=360:resize_mode=scale_aspect" @('-t','3')
Cap 'ddascale' "ddagrab=output_idx=0:framerate=30,scale_d3d11=640:360:format=bgra" @('-t','2')
$w[0].Kill()
$w = Win '640 360 4000'
Cap 'closing' "gfxcapture=hwnd=$($w[1]):max_framerate=30" @('-t','15')
$w = Win '640 360 9000 1'
Cap 'resized' "gfxcapture=hwnd=$($w[1]):max_framerate=30:width=640:height=360:resize_mode=scale_aspect" @('-t','4')
Cap 'gone' "gfxcapture=hwnd=123456" @('-t','3')
exit 0
