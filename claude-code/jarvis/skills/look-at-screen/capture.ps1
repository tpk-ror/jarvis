<#
Saves one picture of the monitor the mouse pointer is on, or of all monitors with -All, to a
temporary file, and prints its path. Whoever runs this deletes the file after use.
#>
param([switch]$All)
$ErrorActionPreference = 'Stop'

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Jarvis -Name Display -MemberDefinition '[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);'
# Without this, Windows reports a scaled desktop's size wrong and the picture is cut off.
[void][Jarvis.Display]::SetProcessDpiAwarenessContext([IntPtr]::new(-4))

$area = if ($All) { [Windows.Forms.SystemInformation]::VirtualScreen }
        else { [Windows.Forms.Screen]::FromPoint([Windows.Forms.Cursor]::Position).Bounds }
# Claude sees no more detail than this, and a smaller picture is quicker to send.
$scale = [Math]::Min(1.0, $(if ($All) { 2400.0 } else { 1800.0 }) / [Math]::Max($area.Width, $area.Height))

$screen = [Drawing.Bitmap]::new($area.Width, $area.Height)
$graphics = [Drawing.Graphics]::FromImage($screen)
$picture = $null
try {
    $graphics.CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
    $picture = [Drawing.Bitmap]::new($screen, [int]($area.Width * $scale), [int]($area.Height * $scale))
    $path = Join-Path ([IO.Path]::GetTempPath()) "jarvis-screen-$([guid]::NewGuid().ToString('N')).png"
    $picture.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    $path
}
finally {
    $graphics.Dispose()
    $screen.Dispose()
    if ($picture) { $picture.Dispose() }
}
