# Speaks and types into the real app on Windows: real speech models, made-up key presses, the text read back from a
# text box; then what the app costs in memory, processor time and disk. Run by .github/workflows/windows.yml when asked
# (input "voice"), in Windows PowerShell. It downloads the speech models (75 MB) from their authors' page, adds the
# Greek keyboard and types into a window of its own: not for your own PC.
#   tools\test-voice.ps1 -App publish\GreekAIFlow.exe
param([Parameter(Mandatory)][string]$App)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$App = (Resolve-Path $App).Path
$work = (New-Item -ItemType Directory -Force "$env:RUNNER_TEMP\voice-test").FullName

Add-Type -AssemblyName System.Windows.Forms, System.Drawing, System.Speech
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Runtime.InteropServices;
public static class Keys2 {
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
    public static string Name(IntPtr h) { var t = new System.Text.StringBuilder(256); var c = new System.Text.StringBuilder(256); GetWindowText(h, t, 256); GetClassName(h, c, 256); return "'" + t + "' [" + c + "]"; }
    public static IntPtr Tray() { return FindWindow("GreekAIFlow.Tray", null); }
    public static IntPtr Window() { return FindWindow("GreekAIFlow.Window", null); }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    public static int Peak(string wav) {
        byte[] b = File.ReadAllBytes(wav); int most = 0;
        for (int i = 44; i + 1 < b.Length; i += 2) most = Math.Max(most, Math.Abs((int)BitConverter.ToInt16(b, i)));
        return most;
    }
    public static void Send(byte vk, bool down) {
        uint extended = (vk == 0x5B) ? 1u : 0u;
        keybd_event(vk, (byte)MapVirtualKey(vk, 0), extended | (down ? 0u : 2u), UIntPtr.Zero);
    }
    // any 16-bit mono WAV to 16 kHz
    public static void To16k(string from, string to) {
        byte[] b = File.ReadAllBytes(from);
        int rate = BitConverter.ToInt32(b, 24), at = 12;
        while (System.Text.Encoding.ASCII.GetString(b, at, 4) != "data") at += 8 + BitConverter.ToInt32(b, at + 4);
        int n = (b.Length - at - 8) / 2;
        int m = (int)((long)n * 16000 / rate);
        using (var w = new BinaryWriter(File.Create(to))) {
            w.Write("RIFF".ToCharArray()); w.Write(36 + m * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16);
            w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
            w.Write("data".ToCharArray()); w.Write(m * 2);
            for (int i = 0; i < m; i++) {
                double p = (double)i * rate / 16000; int j = (int)p; double f = p - j;
                double a = BitConverter.ToInt16(b, at + 8 + 2 * j), c = j + 1 < n ? BitConverter.ToInt16(b, at + 10 + 2 * j) : a;
                w.Write((short)(a + (c - a) * f));
            }
        }
    }
}
'@
[void][Keys2]::SetProcessDPIAware()
$ALT = 0xA4; $CTRL = 0xA2; $WIN = 0x5B

# ---- the speech models, as the app downloads them
$source = Get-Content src\GreekAIFlow.App\Voice.cs -Raw
$base = [regex]::Match($source, 'Source = "([^"]+)"').Groups[1].Value
$models = (New-Item -ItemType Directory -Force "$work\models\voicetype").FullName
foreach ($f in [regex]::Matches($source, 'new\("([^"]+)", \d+, (\d+), "([0-9a-f]{64})"\)')) {
  $name = $f.Groups[1].Value
  Invoke-WebRequest "$base$name.gz" -OutFile "$work\$name.gz" -UseBasicParsing
  if ((Get-FileHash "$work\$name.gz" -Algorithm SHA256).Hash -ne $f.Groups[3].Value) { throw "$name is not the expected file" }
  $in = [IO.File]::OpenRead("$work\$name.gz"); $out = [IO.File]::Create("$models\$name")
  (New-Object IO.Compression.GZipStream($in, [IO.Compression.CompressionMode]::Decompress)).CopyTo($out); $in.Close(); $out.Close()
  if ((Get-Item "$models\$name").Length -ne [long]$f.Groups[2].Value) { throw "$name has the wrong size" }
}
Write-Host "speech models in place"

# ---- the speech: English from Windows' own voice
$english = 'Hello. This is a short test of the dictation feature. The weather is very nice today.'
function Say($text, $file) {
  $voice = New-Object System.Speech.Synthesis.SpeechSynthesizer
  $format = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
  $voice.SetOutputToWaveFile($file, $format); $voice.Speak($text); $voice.Dispose()
}
Say $english "$work\english.wav"
Say (($english + ' ') * 5) "$work\long.wav"
# Greek from Piper's natural voice (eSpeak's robotic one is not taken for speech by the models)
$greek = "$work\greek.wav"
python -m pip install --quiet --disable-pip-version-check piper-tts
[IO.File]::WriteAllText("$work\greek.txt", 'Καλημέρα σας. Σήμερα ο καιρός είναι πολύ ωραίος. Θα σε πάρω τηλέφωνο αύριο το πρωί.', (New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllText("$work\say.py", @"
import sys, wave
from piper import PiperVoice
with wave.open(sys.argv[3], 'wb') as out:
    PiperVoice.load(sys.argv[1]).synthesize_wav(open(sys.argv[2], encoding='utf-8').read(), out)
"@)
Push-Location $work
python -m piper.download_voices el_GR-rapunzelina-low
python say.py el_GR-rapunzelina-low.onnx greek.txt greek22.wav
Pop-Location
if (-not (Test-Path "$work\greek22.wav")) { throw "no Greek speech was made" }
[Keys2]::To16k("$work\greek22.wav", $greek)
Write-Host ("Greek speech: {0:N1} s, peak {1}" -f (((Get-Item $greek).Length - 44) / 32000), [Keys2]::Peak($greek))

# ---- a text box to speak into
$form = New-Object System.Windows.Forms.Form
$form.Text = 'Dictation test'; $form.TopMost = $true; $form.StartPosition = 'Manual'
$form.Location = New-Object System.Drawing.Point(80, 80); $form.Size = New-Object System.Drawing.Size(700, 400)
$box = New-Object System.Windows.Forms.TextBox
$box.Multiline = $true; $box.Dock = 'Fill'
$form.Controls.Add($box); $form.Show()

function Pump($ms) {
  $until = [Diagnostics.Stopwatch]::StartNew()
  do { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 15 } while ($until.ElapsedMilliseconds -lt $ms)
}
function Front {
  $middle = $form.PointToScreen((New-Object System.Drawing.Point(300, 150)))
  # a window of Windows' own can be in the way for a moment on a fresh machine: say which, and try again
  for ($try = 1; $try -le 5; $try++) {
    [void][Keys2]::SetCursorPos($middle.X, $middle.Y)
    [Keys2]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Keys2]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Pump 500
    if ([Keys2]::GetForegroundWindow() -eq $form.Handle) { $box.Clear(); Pump 200; return }
    Write-Host "  the keyboard is with $([Keys2]::Name([Keys2]::GetForegroundWindow())) (try $try)"
    [Keys2]::Send(0x1B, $true); [Keys2]::Send(0x1B, $false); Pump 2000
  }
  throw "the test window does not have the keyboard"
}
$failed = @()
function Check($ok, $what) {
  if ($ok) { Write-Host "  ok: $what" } else { Write-Host "  FAILED: $what"; $script:failed += $what }
}
# The finished text ends with a space; while the key is held it does not. Returns the seconds it took.
function Finished($seconds) {
  $t = [Diagnostics.Stopwatch]::StartNew()
  while ($t.Elapsed.TotalSeconds -lt $seconds) { if ($box.Text.EndsWith(' ')) { return $t.Elapsed.TotalSeconds }; Pump 50 }
  return $null
}
$running = $null
function Restart($wav, $settings) {
  if ($script:running) { Stop-Process -Id $script:running.Id -Force; $script:running.WaitForExit() }
  [IO.File]::WriteAllText("$work\settings.ini", "on=1`nspelling=0`nwelcomed=1`nlanguage=en`nvoicetype=1`nvoicetype_language=0`nvoicetype_double=1`nvoicetype_sound=1`n$settings`n")
  $env:GREEKAIFLOW_HOME = $work; $env:VOICETYPE_TEST_WAV = $wav
  $script:running = Start-Process $App -PassThru
  Pump 12000
  if ($script:running.HasExited) { throw "the app closed" }
}
function Lock {
  $tray = [Keys2]::Tray()
  if ($tray -eq [IntPtr]::Zero) { throw "the app's window was not found" }
  [void][Keys2]::PostMessage($tray, 0x2B1, [IntPtr]7, [IntPtr]0)   # "the session was locked"
}
$oneKey = "voicetype_live=1`nvoicetype_key=164`nvoicetype_mods=0"

Write-Host "English, holding left Alt"
Restart "$work\english.wav" $oneKey
Front
Write-Host ("  memory with the speech models loaded: {0:N0} MB" -f ((Get-Process -Id $running.Id).WorkingSet64 / 1MB))
[Keys2]::Send($ALT, $true); Pump 7500
Write-Host "  while held: $($box.Text)"
[Keys2]::Send($ALT, $false); $took = Finished 60
Write-Host "  written:    $($box.Text)"
Check ($null -ne $took -and $box.Text -match 'test' -and $box.Text -match 'weather') "English is written"
if ($null -ne $took) { Write-Host ("  {0:N2} s from letting go to the finished text" -f $took) }

Write-Host "Greek"
Restart $greek $oneKey
Front
[Keys2]::Send($ALT, $true); Pump 9500
Write-Host "  while held: $($box.Text)"
[Keys2]::Send($ALT, $false); $took = Finished 60
Write-Host "  written:    $($box.Text)"
Check ($null -ne $took -and ([regex]::Matches($box.Text, '\p{IsGreek}+')).Count -ge 10) "Greek is written"
if ($null -ne $took) { Write-Host ("  {0:N2} s from letting go to the finished text" -f $took) }

Write-Host "The screen is locked while left Alt is held"
Restart "$work\long.wav" $oneKey
Front
[Keys2]::Send($ALT, $true); Pump 6000
Lock
$took = Finished 30
$after = $box.Text
Write-Host "  written:    $after"
Check ($null -ne $took) "the dictation ends without the key being let go"
Pump 6000
Check ($box.Text -eq $after -and ([regex]::Matches($after, '(?i)weather')).Count -le 1) "and nothing more is heard"
[Keys2]::Send($ALT, $false); Pump 500
Front
[Keys2]::Send($ALT, $true); Pump 4000; [Keys2]::Send($ALT, $false)
Check ($null -ne (Finished 60)) "the next press works: $($box.Text)"

Write-Host "Ctrl+Win, live text off, and a lock during which the releases are never seen"
Restart "$work\long.wav" "voicetype_live=0`nvoicetype_key=0`nvoicetype_mods=10"
Front
[Keys2]::Send($CTRL, $true); [Keys2]::Send($WIN, $true); Pump 5000
Check ($box.Text -eq '') "live text off: nothing while held"
[Keys2]::Send($WIN, $false); [Keys2]::Send($CTRL, $false)
Check ($null -ne (Finished 60)) "the combination writes: $($box.Text)"
Front
[Keys2]::Send($CTRL, $true); [Keys2]::Send($WIN, $true); Pump 4000
Lock
Check ($null -ne (Finished 30)) "a lock ends it: $($box.Text)"
$box.Clear(); Pump 3500
[Keys2]::Send($CTRL, $true); Pump 3000; [Keys2]::Send($CTRL, $false); Pump 4000
Check ($box.Text -eq '') "Ctrl alone records nothing afterwards"
[Keys2]::Send($WIN, $false)
Front
[Keys2]::Send($CTRL, $true); [Keys2]::Send($WIN, $true); Pump 4000; [Keys2]::Send($WIN, $false); [Keys2]::Send($CTRL, $false)
Check ($null -ne (Finished 60)) "and the combination still writes: $($box.Text)"

# ---- typing: the wrong keyboard, accents, and words that must stay
[void][Keys2]::LoadKeyboardLayout('00000408', 0x80)   # Greek, so that the app can switch to it
function UsKeys { [void][Keys2]::LoadKeyboardLayout('00000409', 1); Pump 300 }
function TypeKeys($text, $gap) {
  foreach ($c in $text.ToCharArray()) {
    $vk = if ($c -eq ' ') { 0x20 } else { [byte][char]::ToUpper($c) }
    [Keys2]::Send($vk, $true); Pump 15; [Keys2]::Send($vk, $false); Pump $gap
  }
}
Write-Host "Typing"
$withSpelling = "voicetype=0`nspelling=1`nspellcheck_2=1`ntypo_fix=1"
Copy-Item models\epsilon-2-spellcheck.gafm "$work\models"
UsKeys
Restart $null $withSpelling
Front
TypeKeys 'kalhmera sas ti kanete shmera ' 90; Pump 1500
Write-Host "  typed as Greek on the English keyboard: $($box.Text)"
Check ($box.Text -cmatch 'καλημέρα' -and $box.Text -cmatch 'σήμερα') "the wrong keyboard and the accents are fixed"
UsKeys; Front
TypeKeys 'the weather is very nice today and we will walk near the river ' 60; Pump 1500
Check ($box.Text.Trim() -eq 'the weather is very nice today and we will walk near the river') "English stays as typed: $($box.Text)"

# ---- what it costs: memory, processor time, disk
Write-Host "Footprint (processor: share of one core of this $([Environment]::ProcessorCount)-core machine)"
function CpuMs { (Get-Process -Id $script:running.Id).TotalProcessorTime.TotalMilliseconds }
function Mem { (Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess=$($script:running.Id)").WorkingSetPrivate / 1MB }
function Rest($what) {
  Pump 8000
  $before = CpuMs; Pump 30000; $used = (CpuMs) - $before
  Write-Host ("  FOOT at rest, {0}: {1:N0} MB private, {2:N0} MB working set, CPU {3:N2}%" -f $what, (Mem), ((Get-Process -Id $running.Id).WorkingSet64 / 1MB), ($used / 300))
}
function TypingCost($what, $text) {
  Front
  $keys = $text.Length; $before = CpuMs; $t = [Diagnostics.Stopwatch]::StartNew()
  TypeKeys $text 60; Pump 1500
  $used = (CpuMs) - $before
  Write-Host ("  FOOT typing, {0}: {1:N1} ms of CPU per key, {2:N1}% at {3:N0} keys a second; {4:N0} MB private" -f $what, ($used / $keys), ($used / $t.ElapsedMilliseconds * 100), ($keys / $t.Elapsed.TotalSeconds), (Mem))
}
$greekText = 'kalhmera sas shmera o kairos einai polu vraios kai ua pame mia bolta sth ualassa ' * 3
$englishText = 'the weather is very nice today and we will walk near the river in the evening ' * 3
UsKeys; Restart $null "voicetype=0`nspelling=0"
Rest 'as installed'
UsKeys; TypingCost 'English, as installed' $englishText
UsKeys; TypingCost 'Greek, as installed' $greekText
UsKeys; Restart $null $withSpelling
Rest 'with spelling and typo fixing'
UsKeys; TypingCost 'Greek, with spelling and typo fixing' $greekText
UsKeys; Restart "$work\long.wav" "voicetype=1`n$oneKey"
Rest 'with dictation on'
Front
$before = CpuMs; [Keys2]::Send($ALT, $true); Pump 20000
$held = (CpuMs) - $before; $middle = Mem
$before = CpuMs; [Keys2]::Send($ALT, $false); $took = Finished 90
$after = (CpuMs) - $before
Write-Host ("  FOOT speaking for 20 s: CPU {0:N0}% while held, then {1:N1} s of CPU and {2:N2} s of waiting for the final text" -f ($held / 200), ($after / 1000), $took)
Write-Host ("  FOOT memory while speaking: {0:N0} MB private, peak working set {1:N0} MB" -f $middle, ((Get-Process -Id $running.Id).PeakWorkingSet64 / 1MB))
Rest 'after dictating'
Write-Host ("  FOOT disk: app {0:N1} MB, speech models {1:N1} MB, spelling model {2:N1} MB" -f ((Get-Item $App).Length / 1MB), ((Get-ChildItem "$work\models\voicetype" | Measure-Object Length -Sum).Sum / 1MB), ((Get-Item "$work\models\epsilon-2-spellcheck.gafm").Length / 1MB))

Stop-Process -Id $running.Id -Force
$running.WaitForExit()
$form.Close()

# ---- the walkthrough's two downloads, on a PC without either model: its buttons are clicked where they are drawn
Write-Host "Walkthrough: spelling and dictation downloaded and switched on from their steps"
$new = (New-Item -ItemType Directory -Force "$work\new").FullName
[IO.File]::WriteAllText("$new\settings.ini", "welcomed=1`nlanguage=en`n")
$env:GREEKAIFLOW_HOME = $new; $env:VOICETYPE_TEST_WAV = $null
$running = Start-Process $App -ArgumentList '--welcome' -PassThru
Pump 8000
$window = [Keys2]::Window()
if ($window -eq [IntPtr]::Zero) { throw "the walkthrough did not open" }
$r = New-Object Keys2+RECT
[void][Keys2]::GetWindowRect($window, [ref]$r)
# Tab and Enter, sent to the window: the same on every font and scale. Next has the focus when the window opens.
function Press($vk, $times) { for ($i = 0; $i -lt $times; $i++) { [void][Keys2]::PostMessage($window, 0x100, [IntPtr]$vk, [IntPtr]0); Pump 400 }; Pump 1000 }
function Enter { Press 0x0D 1 }
function Tab($times) { Press 0x09 $times }
function Picture($name) {
  $bmp = New-Object System.Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($r.Left, $r.Top, 0, 0, $bmp.Size)
  $bmp.Save("$work\$name.png", [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
  if ($env:PRINT_PICTURES) {
    $text = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$work\$name.png"))
    for ($i = 0; $i -lt $text.Length; $i += 4000) { Write-Host "PICTURE|$name|$($text.Substring($i, [Math]::Min(4000, $text.Length - $i)))" }
  }
}
function Saved($line) { @(Get-Content "$new\settings.ini") -contains $line }
function Within($seconds, $test) {
  $t = [Diagnostics.Stopwatch]::StartNew()
  while ($t.Elapsed.TotalSeconds -lt $seconds) { if (& $test) { return $true }; Pump 500 }
  return $false
}
Enter; Enter                                 # Welcome, Keyboards: Next
Tab 3; Enter                                 # past the two languages: download and switch on the spelling model
Check (Within 120 { (Test-Path "$new\models\epsilon-2-spellcheck.gafm") -and (Saved 'spelling=1') -and (Saved 'spellcheck_2=1') }) "the spelling step downloads Epsilon 2 and switches it on"
Pump 1500; Picture 'walkthrough-spelling'
Tab 6; Enter                                 # round to Next
Tab 3; Enter                                 # download and switch on the speech models
Check (Within 300 { Saved 'voicetype=1' }) "the dictation step downloads the speech models and switches dictation on"
Pump 8000; Picture 'walkthrough-dictation'
Stop-Process -Id $running.Id -Force
if (Test-Path "$new\errors.log") { Write-Host "errors.log (walkthrough):"; Get-Content "$new\errors.log" }
if (Test-Path "$work\errors.log") { Write-Host "errors.log:"; Get-Content "$work\errors.log" }
if ($failed) { throw "failed: $($failed -join '; ')" }
Write-Host "all dictation checks passed"
