param([long]$ProcessId = 0)
# 把 DSH 主窗口抬回前台（Windows）。供 helper 点击条目时经由 Host 调用。
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Fg {
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
  public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  public static IntPtr Find(uint target){
    IntPtr found = IntPtr.Zero;
    EnumWindows((h,l)=>{ uint pid; GetWindowThreadProcessId(h,out pid); if(pid==target && IsWindowVisible(h)){ found=h; return false; } return true; }, IntPtr.Zero);
    return found;
  }
}
"@
try {
  $h = if ($ProcessId -gt 0) { [Fg]::Find([uint32]$ProcessId) } else { [IntPtr]::Zero }
  if ($h -eq [IntPtr]::Zero) { Write-Output "FOCUSED=0 no-window"; exit 0 }
  if ([Fg]::IsIconic($h)) { [void][Fg]::ShowWindow($h, 9) } # SW_RESTORE
  [void][Fg]::SetForegroundWindow($h)
  Write-Output "FOCUSED=1"
} catch { Write-Output ("FOCUSED=0 " + $_.Exception.Message) }
