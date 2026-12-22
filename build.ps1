param([switch]$Tests, [switch]$Stage)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $metadata = Join-Path $env:WINDIR 'System32\WinMetadata'
    $refs = @("System.Runtime.dll","System.Runtime.InteropServices.WindowsRuntime.dll",
        "System.Threading.Tasks.dll","System.ObjectModel.dll","System.Collections.dll","System.Web.Extensions.dll","System.Net.Http.dll","System.Xaml.dll",
        "System.Windows.Forms.dll","System.Drawing.dll","$fx\WPF\PresentationCore.dll","$fx\WPF\PresentationFramework.dll","$fx\WPF\WindowsBase.dll",
        "$metadata\Windows.Foundation.winmd","$metadata\Windows.Globalization.winmd","$metadata\Windows.Media.winmd","$metadata\Windows.Storage.winmd")
    $flags = $refs | ForEach-Object { "/r:$_" }
    $common = @('/nologo','/utf8output','/codepage:65001','/platform:x64','/win32icon:Lyra.ico',
        '/resource:LICENSE,LICENSE','/resource:Theme.xaml','/resource:Overlay.xaml','/resource:Settings.xaml','/resource:Versions.xaml',
        'AssemblyInfo.cs','Versions.cs','Media.cs','Furigana.cs','Lyrics.cs','Preferences.cs','Overlay.cs')
    if ($Tests) {
        & "$fx\csc.exe" /target:exe /debug:full /optimize- /main:Tests /out:Tests.exe @flags @common Tests.cs
    } else {
        $filename = if ($Stage) { "Lyra.next.exe" } else { "Lyra.exe" }
        & "$fx\csc.exe" /target:winexe /optimize+ "/out:$filename" @flags @common
    }
    if ($LASTEXITCODE) { throw 'Build failed' }
} finally {
    Pop-Location
}
