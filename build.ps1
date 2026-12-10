$ErrorActionPreference = "Stop"
$fx = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fx\WPF"
$csc = "$fx\csc.exe"
$root = "E:\Game3A\HogWoz\HogwartsModHub"
$outExe = "$root\HogwartsModHub.exe"

$sources = @(
    "$root\src\Models.cs",
    "$root\src\NativeInput.cs",
    "$root\src\GameDataService.cs",
    "$root\src\OverlayWindow.cs",
    "$root\src\Program.cs"
)

& $csc /nologo /target:winexe /platform:x64 /optimize+ /utf8output `
    "/out:$outExe" `
    "/r:$wpf\PresentationFramework.dll" `
    "/r:$wpf\PresentationCore.dll" `
    "/r:$wpf\WindowsBase.dll" `
    "/r:$fx\System.Xaml.dll" `
    "/r:$fx\System.Windows.Forms.dll" `
    "/r:$fx\System.Drawing.dll" `
    "/r:$fx\System.Web.Extensions.dll" `
    "/r:$fx\System.Core.dll" `
    $sources

Write-Output "BUILD_SUCCESS: $outExe ($((Get-Item $outExe).Length) bytes)"
