# opens the real window (off screen, on COPIES of the shortcuts), clicks through everything and saves pictures. parts run side by side.
param([string]$Out = "$PSScriptRoot\..\obj\shots", [string]$Exe = "$PSScriptRoot\..\sayorcons.exe", [string[]]$Parts = @('window,error', 'layers,own', 'brush,ropes', 'apply', 'shop,small', 'apps,exe', 'big,pin'))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"; $obj = "$root\obj\ui"; $null = New-Item -ItemType Directory -Force $obj; $Out = [IO.Path]::GetFullPath($Out)
Copy-Item $Exe "$obj\sayorcons.exe" -Force
& "$fw\csc.exe" /nologo /platform:x64 "/out:$obj\shots.exe" "/r:$obj\sayorcons.exe" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Core.dll "$PSScriptRoot\Shots.cs"
if ($LASTEXITCODE) { throw 'build failed' }
$run = foreach ($p in $Parts) { $n = $p -replace ',', '-'; $log = "$obj\shots-$n.txt"; $x = Start-Process "$obj\shots.exe" "`"$env:TEMP\sayorcons-shots-$n`" `"$Out`" $p" -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError "$log.err"; $null = $x.Handle; @{ Log = $log; P = $x } }
$bad = 0; foreach ($r in $run) { if (-not $r.P.WaitForExit(90000)) { $r.P.Kill(); 'TIMED OUT' ; $bad++ } ; Get-Content $r.Log; Get-Content "$($r.Log).err"; if ($r.P.ExitCode -ne 0 -or (Get-Content $r.Log -Tail 1) -ne 'ALL GOOD') { $bad++ } }
if ($bad) { "$bad parts FAILED"; exit 1 } else { 'EVERYTHING GOOD' }
