# builds sayorcons.exe with the c# compiler that already comes with windows. nothing to install.
param([switch]$Test, [string]$Out = "$PSScriptRoot\sayorcons.exe")
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$csc = "$fw\csc.exe"
$refs = 'PresentationCore','PresentationFramework','WindowsBase','UIAutomationProvider','UIAutomationTypes' | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$refs += '/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Core.dll','/r:Microsoft.CSharp.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll'
$src = Get-ChildItem "$here\src\*.cs" | ForEach-Object FullName
$obj = "$here\obj"; New-Item -ItemType Directory -Force $obj | Out-Null

function Invoke-Csc { & $csc /nologo /optimize+ /platform:x64 /warn:3 @args; if ($LASTEXITCODE) { throw 'build failed' } }

if (-not (Test-Path "$here\assets\app.ico")) {
    Invoke-Csc /main:MakeIcon "/out:$obj\makeicon.exe" @refs @src "$here\test\MakeIcon.cs"
    & "$obj\makeicon.exe" "$here\assets\app.ico"
}
$res = @("/resource:$here\src\Ui.xaml,Ui.xaml") + ('back.jpg','golf.jpg','box.jpg','sayori.png','sayori-error.png','app.ico' | ForEach-Object { "/resource:$here\assets\$_,$_" })
Invoke-Csc /target:winexe "/out:$Out" "/win32icon:$here\assets\app.ico" "/win32manifest:$here\src\app.manifest" @res @refs @src
'built sayorcons.exe'

if ($Test) {
    if ($Out -ne "$obj\sayorcons.exe") { Copy-Item $Out "$obj\sayorcons.exe" -Force }
    Invoke-Csc "/out:$obj\enginetest.exe" "/r:$obj\sayorcons.exe" @refs "$here\test\EngineTest.cs"
    & "$obj\enginetest.exe" (Join-Path $env:TEMP 'sayorcons-test')
}
