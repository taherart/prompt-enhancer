# Builds dist\PromptEnhancer.exe with the C# compiler that ships with Windows. Nothing to install.
# -Only runs one group of those checks, for example -Only "Chromium".
# -Test builds and runs the copy/paste checks instead (uses the mouse, keyboard and clipboard for up to a minute).
param([string]$Out = (Join-Path $PSScriptRoot 'dist'), [switch]$Test, [string]$Only = '')
$ErrorActionPreference = 'Stop'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$icon = Join-Path $PSScriptRoot 'src\app.ico'

if (-not (Test-Path $icon)) {
    # Draw the sparkle icon once, as PNG images inside an .ico file.
    Add-Type -AssemblyName System.Drawing
    $images = foreach ($size in 16, 20, 24, 32, 48, 256) {
        $bmp = New-Object System.Drawing.Bitmap $size, $size
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $g.ScaleTransform($size / 32, $size / 32)
        $box = New-Object System.Drawing.Drawing2D.GraphicsPath
        $box.AddArc(0, 0, 14, 14, 180, 90); $box.AddArc(17.5, 0, 14, 14, 270, 90)
        $box.AddArc(17.5, 17.5, 14, 14, 0, 90); $box.AddArc(0, 17.5, 14, 14, 90, 90); $box.CloseFigure()
        $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(76, 201, 164))), $box)
        $star = New-Object System.Drawing.Drawing2D.GraphicsPath
        $star.AddBezier(16, 4, 17.2, 12, 20, 14.8, 28, 16); $star.AddBezier(28, 16, 20, 17.2, 17.2, 20, 16, 28)
        $star.AddBezier(16, 28, 14.8, 20, 12, 17.2, 4, 16); $star.AddBezier(4, 16, 12, 14.8, 14.8, 12, 16, 4)
        $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(14, 31, 25))), $star)
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        [pscustomobject]@{ Size = $size; Bytes = $ms.ToArray() }
    }
    $w = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($icon))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($i in $images) {
        $w.Write([byte]($i.Size % 256)); $w.Write([byte]($i.Size % 256)); $w.Write([uint16]0)
        $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$i.Bytes.Length); $w.Write([uint32]$offset)
        $offset += $i.Bytes.Length
    }
    foreach ($i in $images) { $w.Write([byte[]]$i.Bytes) }
    $w.Close()
}

New-Item -ItemType Directory -Force $Out | Out-Null
$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Net.Http.dll', 'System.Security.dll',
        'System.Web.Extensions.dll', 'System.Xaml.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll',
        'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll' | ForEach-Object { "/r:$(Join-Path $fw $_)" }
$sources = Get-ChildItem (Join-Path $PSScriptRoot 'src\*.cs') | ForEach-Object FullName
if ($Test) {
    $exe = Join-Path $Out 'BridgeTest.exe'
    $sources = @($sources | Where-Object { $_ -notlike '*\App.cs' -and $_ -notlike '*\SettingsWindow.cs' -and $_ -notlike '*\ChipWindow.cs' }) + (Join-Path $PSScriptRoot 'tests\BridgeTest.cs')
    & (Join-Path $fw 'csc.exe') /nologo /target:winexe /platform:x64 /codepage:65001 "/out:$exe" "/win32manifest:$(Join-Path $PSScriptRoot 'src\app.manifest')" $refs $sources
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    $report = Join-Path $Out 'BridgeTest.txt'
    if (Test-Path $report) { Remove-Item $report }
    $run = Start-Process $exe -ArgumentList "`"$report`" `"$Only`"" -PassThru -Wait
    Get-Content $report -Encoding UTF8
    exit $run.ExitCode
}
& (Join-Path $fw 'csc.exe') /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$(Join-Path $Out 'PromptEnhancer.exe')" `
    "/win32icon:$icon" "/win32manifest:$(Join-Path $PSScriptRoot 'src\app.manifest')" $refs $sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed. If the program is running, exit it from the tray first.' }
"Built $(Join-Path $Out 'PromptEnhancer.exe')"
