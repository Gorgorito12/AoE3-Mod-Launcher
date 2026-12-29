# Goes through a window with the keyboard alone, and says what has the focus after every key: no real
# keyboard, the messages go to the window. Called by `testbed.py keys`, which supplies -ProcessId.
# Keep this file ASCII.
#
#   TAB*n  SHIFTTAB  ENTER  SPACE  ESC  UP  DOWN  LEFT  RIGHT  ALTLEFT      a key, n times
#   FIND:TEXT      Tab until the id or the name of what has the focus contains it (120 at most)
#   WAITms         let a page settle
#   WINDOWS        the windows of the launcher and how many menu items each has
#
# On the tests' own desktop no menu can take the keyboard, not even a plain one of WPF: it opens, and
# the arrows stay in the window under it.
param([int]$ProcessId, [string]$Title, [Parameter(ValueFromRemainingArguments=$true)][string[]]$Steps)
$ErrorActionPreference='Stop'
[Console]::OutputEncoding=[System.Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text;
public static class K {
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
 [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
 [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr SetActiveWindow(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr GetFocus();
 [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
 [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
 [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] s);
 [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] s);
 [DllImport("user32.dll")] static extern uint MapVirtualKeyW(uint c, uint t);
 static IntPtr hwnd;
 public static bool Take(IntPtr h) { uint p; hwnd=h; AttachThreadInput(GetCurrentThreadId(), GetWindowThreadProcessId(h, out p), true); SetForegroundWindow(h); SetActiveWindow(h); SetFocus(h); return GetFocus()==h; }
 public static void Hold(int vk, bool on) { var s=new byte[256]; GetKeyboardState(s); s[vk]=(byte)(on?0x80:0); s[vk==16?0xA0:0xA4]=s[vk]; SetKeyboardState(s); }
 public static void Press(int vk, bool alt) {
  IntPtr to=GetFocus(); if (to==IntPtr.Zero) to=hwnd;
  long scan=MapVirtualKeyW((uint)vk,0); bool ext=vk>=0x21&&vk<=0x28;
  long down=1|(scan<<16)|(ext?1L<<24:0)|(alt?1L<<29:0); long up=down|(1L<<30)|(1L<<31);
  SendMessageW(to, alt?0x104u:0x100u, (IntPtr)vk, (IntPtr)down); SendMessageW(to, alt?0x105u:0x101u, (IntPtr)vk, (IntPtr)up);
 }
}
"@
$AE=[System.Windows.Automation.AutomationElement]; $D=[System.Windows.Automation.TreeScope]::Descendants
$mine=New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty,$ProcessId)
$win=$AE::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$mine) | Where-Object { $_.Current.Name -like "*$Title*" } | Select-Object -First 1
if(-not $win){ "no window '$Title'"; exit 1 }
"took the keyboard: " + [K]::Take([IntPtr]$win.Current.NativeWindowHandle)
$has=New-Object System.Windows.Automation.PropertyCondition($AE::HasKeyboardFocusProperty,$true)
function Where-Focus { foreach($w in $AE::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$mine)){ $all=$w.FindAll($D,$has); if($all.Count){ $e=$all[$all.Count-1].Current; $r=$e.BoundingRectangle; return "{0} [{1}] {2} @{3:0},{4:0} {5:0}x{6:0}{7}" -f $e.ControlType.ProgrammaticName.Replace('ControlType.',''),$e.AutomationId,$e.Name,$r.X,$r.Y,$r.Width,$r.Height,$(if($e.IsOffscreen){' OFFSCREEN'}) } }; return '(nothing with a name)' }
$vk=@{TAB=9;ENTER=13;SPACE=32;ESC=27;DOWN=40;UP=38;LEFT=37;RIGHT=39}
foreach($s in $Steps){
  $n=1; if($s -match '^(.*)\*(\d+)$'){ $s=$Matches[1]; $n=[int]$Matches[2] }
  if($s -like 'FIND:*'){ $t=$s.Substring(5); $k=0; do { [K]::Press(9,$false); Start-Sleep -Milliseconds 40; $f=Where-Focus; $k++ } until($f.Contains($t) -or $k -ge 120); "FIND $t after $k : $f"; continue }
  if($s -eq 'WINDOWS'){ foreach($w in $AE::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children,$mine)){ $c=$w.Current; $r=$c.BoundingRectangle; '   window [{0}] {1} {2:0}x{3:0} has {4} items' -f $c.Name,$c.ClassName.Substring(0,[Math]::Min(20,$c.ClassName.Length)),$r.Width,$r.Height,$w.FindAll($D,(New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty,[System.Windows.Automation.ControlType]::MenuItem))).Count }; continue }
  if($s -like 'WAIT*'){ Start-Sleep -Milliseconds ([int]$s.Substring(4)); continue }
  for($i=0;$i -lt $n;$i++){
    if($s -eq 'SHIFTTAB'){ [K]::Hold(16,$true); [K]::Press(9,$false); [K]::Hold(16,$false) }
    elseif($s -eq 'ALTLEFT'){ [K]::Hold(18,$true); [K]::Press(37,$true); [K]::Hold(18,$false) }
    else { [K]::Press($vk[$s],$false) }
    Start-Sleep -Milliseconds $(if($s -like '*TAB'){40}else{500})
    "$s -> " + (Where-Focus)
  }
}
