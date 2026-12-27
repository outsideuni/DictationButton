# Builds dist\DictationButton.exe with the C# compiler that comes with .NET Framework 4.8.
$ErrorActionPreference = 'Stop'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

& $csc /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 `
    "/out:$dist\DictationButton.exe" `
    "/win32icon:$PSScriptRoot\assets\DictationButton.ico" `
    "/win32manifest:$PSScriptRoot\src\app.manifest" `
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll `
    "/reference:$wpf\UIAutomationClient.dll" "/reference:$wpf\UIAutomationTypes.dll" "/reference:$wpf\WindowsBase.dll" `
    "/reference:$PSScriptRoot\lib\sherpa-onnx.dll" `
    "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw "The compiler reported errors (code $LASTEXITCODE)." }

Copy-Item "$PSScriptRoot\Manual.txt" $dist
foreach ($file in Get-ChildItem "$PSScriptRoot\lib") {
    # A running app locks its libraries. Unchanged files can stay.
    $target = Join-Path $dist $file.Name
    if (-not (Test-Path $target) -or (Get-FileHash $target).Hash -ne (Get-FileHash $file.FullName).Hash) { Copy-Item $file.FullName $target }
}
Write-Host "Done: $dist\DictationButton.exe"
