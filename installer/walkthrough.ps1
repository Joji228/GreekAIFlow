# Walks through the setup and the uninstall on Windows as a person would: clicks the buttons, checks what each step
# left behind, and takes a picture of every screen. Run by .github/workflows/windows.yml in Windows PowerShell.
# It installs and removes the app for the current user, settings and models included: not for your own PC.
#   walkthrough.ps1 -Setup GreekAIFlow-Setup.exe -Portable publish\GreekAIFlow.exe -Out setup-pages
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Portable, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$Setup = (Resolve-Path $Setup).Path
$Portable = (Resolve-Path $Portable).Path
$Out = (New-Item -ItemType Directory -Force $Out).FullName

Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class Win {
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, string l);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    public static string Text(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    public static IntPtr[] Top() { var l = new List<IntPtr>(); EnumWindows((h, x) => { if (IsWindowVisible(h)) l.Add(h); return true; }, IntPtr.Zero); return l.ToArray(); }
    public static IntPtr[] Children(IntPtr p) { var l = new List<IntPtr>(); EnumChildWindows(p, (h, x) => { if (IsWindowVisible(h)) l.Add(h); return true; }, IntPtr.Zero); return l.ToArray(); }
    public static IntPtr AppWindow() { foreach (var h in Top()) if (Class(h) == "GreekAIFlow.Window") return h; return IntPtr.Zero; }
    public static RECT Frame(IntPtr h) { RECT r; if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r); return r; }
}
'@
[void][Win]::SetProcessDPIAware()

$dir = "$env:LOCALAPPDATA\Programs\Greek AI Flow"
$roaming = "$env:APPDATA\GreekAIFlow"
$local = "$env:LOCALAPPDATA\GreekAIFlow"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{B6629F79-BA3A-4746-8E2F-6C2731C60AA7}_is1'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$menu = "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Greek AI Flow.lnk"

function Check($ok, $what) { if (-not $ok) { throw "FAILED: $what" }; Write-Host "  ok: $what" }
function Until($what, $test) {
  for ($i = 0; $i -lt 120; $i++) { if (& $test) { Write-Host "  ok: $what"; return }; Start-Sleep -Milliseconds 250 }
  throw "FAILED (timed out): $what"
}
function AppPaths { @(Get-Process GreekAIFlow -ErrorAction SilentlyContinue | ForEach-Object Path) }
function SetupProcesses { @(Get-Process | Where-Object { $_.ProcessName -like 'GreekAIFlow-Setup*' -or $_.ProcessName -like '*unins*' -or $_.ProcessName -like '_iu*' }) }
function SetupWindows {
  $ids = @(SetupProcesses | ForEach-Object Id)
  @([Win]::Top() | Where-Object {
    $p = 0; [void][Win]::GetWindowThreadProcessId($_, [ref]$p)
    $r = [Win]::Frame($_)
    ($ids -contains $p) -and ($r.Right - $r.Left -gt 100) -and ($r.Bottom - $r.Top -gt 60)
  })
}
# A button by its caption, in any window of the setup or the uninstaller.
function Find([string[]]$captions) {
  foreach ($w in SetupWindows) {
    foreach ($c in [Win]::Children($w)) {
      if ([Win]::Class($c) -notlike '*Button*') { continue }   # the page's text says these words too
      $t = [Win]::Text($c) -replace '&', ''
      foreach ($want in $captions) { if ($t -like $want -and [Win]::IsWindowEnabled($c)) { return $c } }
    }
  }
}
function WaitFor([string[]]$captions) {
  for ($i = 0; $i -lt 120; $i++) { $c = Find $captions; if ($c) { Start-Sleep -Milliseconds 500; return $c }; Start-Sleep -Milliseconds 250 }
  foreach ($w in SetupWindows) { Write-Host "window '$([Win]::Text($w))' [$([Win]::Class($w))]"; foreach ($c in [Win]::Children($w)) { Write-Host "    [$([Win]::Class($c))] $([Win]::Text($c))" } }
  throw "FAILED: no button '$($captions -join "' or '")'"
}
function Press([string[]]$captions) { [void][Win]::PostMessage((WaitFor $captions), 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero); Start-Sleep -Milliseconds 700 }
function TypeFolder($path) {
  foreach ($w in SetupWindows) { foreach ($c in [Win]::Children($w)) { if ([Win]::Class($c) -like '*Edit') { [void][Win]::SendMessage($c, 0x000C, [IntPtr]::Zero, $path); return } } }
  throw 'FAILED: no folder box'
}
function Shot($name, $only) {
  Start-Sleep -Milliseconds 900
  $windows = @(if ($only) { $only } else { SetupWindows })
  [array]::Reverse($windows)   # bottom one first, so each stays above the one before
  $l = 1e9; $t = 1e9; $r = 0; $b = 0
  foreach ($w in $windows) {
    [void][Win]::SetWindowPos($w, [IntPtr](-1), 0, 0, 0, 0, 0x13)
    $f = [Win]::Frame($w)
    $l = [Math]::Min($l, $f.Left); $t = [Math]::Min($t, $f.Top); $r = [Math]::Max($r, $f.Right); $b = [Math]::Max($b, $f.Bottom)
  }
  Start-Sleep -Milliseconds 500
  $bmp = New-Object System.Drawing.Bitmap ([int]($r - $l)), ([int]($b - $t))
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen([int]$l, [int]$t, 0, 0, $bmp.Size)
  $bmp.Save("$Out\$name.png", [System.Drawing.Imaging.ImageFormat]::Png)
  Write-Host "  picture $name ($($bmp.Width)x$($bmp.Height))"
  $g.Dispose(); $bmp.Dispose()
}
function Uninstaller { (Get-ItemProperty -LiteralPath $key).UninstallString.Trim('"') }

try {
  Check (-not (Test-Path -LiteralPath $key)) 'nothing installed to start with'

  Write-Host '1. A PC with a portable copy running, then install in English'
  New-Item -ItemType Directory -Force $roaming | Out-Null
  Set-ItemProperty $run -Name GreekAIFlow -Value '"C:\Gone\GreekAIFlow-0.7.7.exe"'
  Set-Content "$roaming\settings.ini" 'welcomed=1'   # someone who has used the app before
  Start-Process $Portable
  Until 'the portable copy runs' { (AppPaths) -contains $Portable }
  Start-Sleep 3
  Start-Process $Setup
  [void](WaitFor 'Next*'); Shot 'en-1-folder'
  TypeFolder "$env:ProgramFiles\Greek AI Flow"; Press 'Next*'
  [void](WaitFor 'OK'); Shot 'en-2-program-files-refused'; Press 'OK'
  TypeFolder $dir; Press 'Next*'
  [void](WaitFor 'Install'); Shot 'en-3-shortcut'; Press 'Install'
  [void](WaitFor 'Finish'); Shot 'en-4-finished'; Press 'Finish'
  Until 'the installed app opens' { (AppPaths) -contains "$dir\GreekAIFlow.exe" }
  Check (@(AppPaths).Count -eq 1) 'the setup closed the portable copy'
  Check ((Get-ItemProperty -LiteralPath $key).InstallLocation.TrimEnd('\') -eq $dir) 'listed in Installed apps, with its folder'
  Check (Test-Path $menu) 'Start menu entry'
  Until '"start with Windows" moved to the installed app' { (Get-ItemProperty $run).GreekAIFlow -eq "`"$dir\GreekAIFlow.exe`"" }
  Until 'the walkthrough opens after the setup, for someone who has seen it before too' { [Win]::AppWindow() -ne [IntPtr]::Zero }
  Shot 'en-4b-walkthrough' ([Win]::AppWindow())
  Start-Sleep 3

  Write-Host '2. Uninstall, then No'
  Start-Process (Uninstaller)
  [void](WaitFor 'Yes'); Shot 'en-5-uninstall'; Press 'No'
  Until 'the uninstaller closes' { @(SetupProcesses).Count -eq 0 }
  Check (Test-Path "$dir\GreekAIFlow.exe") 'still installed'
  Check ((AppPaths) -contains "$dir\GreekAIFlow.exe") 'the app still runs'

  Write-Host '3. Uninstall, then Yes: everything goes'
  New-Item -ItemType Directory -Force "$local\models\voicetype", "$local\update" | Out-Null
  Set-Content "$local\models\added-by-me.gafm" 'stand-in'
  Set-Content "$local\models\voicetype\encoder.bin" 'stand-in'
  Set-Content "$roaming\words-left-alone.txt" 'stand-in'
  Start-Process (Uninstaller)
  Press 'Yes'
  [void](WaitFor 'OK'); Shot 'en-6-removed'; Press 'OK'
  Until 'the program folder is gone' { -not (Test-Path $dir) }
  Check (@(AppPaths).Count -eq 0) 'the app is closed'
  Check (-not (Test-Path $roaming)) 'settings and word lists are gone'
  Check (-not (Test-Path $local)) 'downloaded and added models are gone'
  Check (-not (Test-Path -LiteralPath $key)) 'no longer in Installed apps'
  Check (-not (Test-Path $menu)) 'no Start menu entry'
  Check ($null -eq (Get-ItemProperty $run).GreekAIFlow) 'no "start with Windows" entry'

  Write-Host '4. In Greek: cancel, then install'
  Start-Process $Setup '/LANG=el'
  [void](WaitFor '*Επόμενο*'); Shot 'el-1-folder'; Press '*Άκυρο*'
  [void](WaitFor '*Ναι*'); Shot 'el-2-cancel'; Press '*Ναι*'
  Until 'the setup closes' { @(SetupProcesses).Count -eq 0 }
  Check (-not (Test-Path $dir)) 'cancelling installed nothing'
  Start-Process $Setup '/LANG=el'
  Press '*Επόμενο*'
  [void](WaitFor '*Εγκατάσταση*'); Shot 'el-3-shortcut'; Press '*Εγκατάσταση*'
  [void](WaitFor '*Τέλος*'); Shot 'el-4-finished'; Press '*Τέλος*'
  Until 'the installed app opens' { (AppPaths) -contains "$dir\GreekAIFlow.exe" }
  Start-Sleep 3

  Write-Host '5. Uninstall in Greek'
  Start-Process (Uninstaller)
  [void](WaitFor '*Ναι*'); Shot 'el-5-uninstall'; Press '*Ναι*'
  [void](WaitFor 'OK', 'ΟΚ'); Shot 'el-6-removed'; Press 'OK', 'ΟΚ'
  Until 'the program folder is gone' { -not (Test-Path $dir) }
  Check (@(AppPaths).Count -eq 0) 'the app is closed'
  Check (-not (Test-Path $roaming) -and -not (Test-Path $local)) 'settings and models are gone'
  Write-Host 'The walkthrough passed.'
}
finally {
  Get-Process GreekAIFlow -ErrorAction SilentlyContinue | Stop-Process -Force
  SetupProcesses | Stop-Process -Force -ErrorAction SilentlyContinue
  # On request (a workflow input): the pictures as text in the log, for reading them where artifacts cannot be fetched.
  if ($env:PRINT_PICTURES) {
    foreach ($png in Get-ChildItem "$Out\*.png") {
      $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes($png.FullName))
      for ($i = 0; $i -lt $text.Length; $i += 4000) { Write-Host "PICTURE|$($png.BaseName)|$($text.Substring($i, [Math]::Min(4000, $text.Length - $i)))" }
    }
  }
}
