<#
Checks the real overlay window: it shows, hides and returns with a pretend call,
the hotkey works, and Jarvis never takes the keyboard focus. Run publish.ps1 first.
Leave Jarvis's tray icon alone while this runs: opening its menu takes the focus, as it should.
#>
param([int]$HotkeyRounds = 10)

Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class OverlayCheck {
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);
  [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);

  static string Title(IntPtr h) { var s = new StringBuilder(200); GetWindowText(h, s, 200); return s.ToString(); }
  static IntPtr HotKeyWindow() { return FindWindowExW(new IntPtr(-3), IntPtr.Zero, null, "Jarvis hotkey"); }
  public static bool IsReady() { return HotKeyWindow() != IntPtr.Zero; }
  public static bool PressHotKey() { return PostMessageW(HotKeyWindow(), 0x0312, new IntPtr(1), IntPtr.Zero); }
  public static bool IsShown(uint pid) {
    bool shown = false;
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p); if (p == pid && IsWindowVisible(h) && Title(h) == "Jarvis overlay") shown = true; return !shown; }, IntPtr.Zero);
    return shown;
  }

  // Notes every time one of Jarvis's windows comes to the front, and what was going on.
  static volatile bool watching; static Thread watcher;
  public static volatile string Step = "";
  public static readonly List<string> Stolen = new List<string>();
  public static void Watch(uint pid) {
    watching = true;
    watcher = new Thread(() => {
      IntPtr last = IntPtr.Zero;
      while (watching) {
        IntPtr h = GetForegroundWindow(); uint p = 0;
        if (h != IntPtr.Zero) GetWindowThreadProcessId(h, out p);
        if (p == pid && h != last) { var c = new StringBuilder(200); GetClassName(h, c, 200);
          lock (Stolen) Stolen.Add("during '" + Step + "': class=" + c + " title='" + Title(h) + "' visible=" + IsWindowVisible(h)); }
        last = h; Thread.Sleep(2);
      }
    });
    watcher.IsBackground = true; watcher.Start();
  }
  public static void StopWatching() { watching = false; if (watcher != null) watcher.Join(); }
}
'@

$exe = Join-Path (Split-Path $PSScriptRoot) 'dist\Jarvis.App.exe'
if (Get-Process Jarvis.App -ErrorAction Ignore) { throw 'Quit Jarvis from the tray first.' }
$script:failed = $false

function Expect([string]$Name, [scriptblock]$Test, [double]$Seconds, [switch]$Quiet) {
    [OverlayCheck]::Step = $Name
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while ($clock.Elapsed.TotalSeconds -lt $Seconds) {
        if (& $Test) {
            if (-not $Quiet) { "ok    $Name ($([math]::Round($clock.Elapsed.TotalSeconds, 1)) s)" }
            return
        }
        Start-Sleep -Milliseconds 20
    }
    $script:failed = $true
    "FAIL  $Name"
}

function Invoke-Jarvis([string[]]$Arguments, [scriptblock]$Checks) {
    $start = @{ FilePath = $exe; PassThru = $true }
    if ($Arguments) { $start.ArgumentList = $Arguments }
    [OverlayCheck]::Step = 'starting'
    $app = Start-Process @start
    [OverlayCheck]::Watch($app.Id)
    try { & $Checks $app.Id }
    finally {
        [OverlayCheck]::StopWatching()
        Stop-Process -Id $app.Id -ErrorAction Ignore
        [void]$app.WaitForExit(5000)
    }
}

Invoke-Jarvis @() {
    param($id)
    Expect 'tray mode starts' { [OverlayCheck]::IsReady() } 15
    for ($round = 1; $round -le $HotkeyRounds; $round++) {
        [void][OverlayCheck]::PressHotKey()
        Expect "hotkey shows it (round $round)" { [OverlayCheck]::IsShown($id) } 8 -Quiet
        [void][OverlayCheck]::PressHotKey()
        Expect "hotkey hides it (round $round)" { -not [OverlayCheck]::IsShown($id) } 8 -Quiet
    }
    if (-not $script:failed) { "ok    hotkey shows and hides it, $HotkeyRounds times" }
}
Invoke-Jarvis @('--demo') {
    param($id)
    Expect 'demo shows the overlay' { [OverlayCheck]::IsShown($id) } 15
    Expect 'it hides after the hang-up' { -not [OverlayCheck]::IsShown($id) } 25
    Expect 'it returns for the next call' { [OverlayCheck]::IsShown($id) } 10
}

if ([OverlayCheck]::Stolen.Count) {
    $script:failed = $true
    'FAIL  Jarvis took the keyboard focus:'
    [OverlayCheck]::Stolen | ForEach-Object { "        $_" }
}
else { 'ok    Jarvis never took the keyboard focus' }
if ($script:failed) { exit 1 }
