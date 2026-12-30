# makes the pictures for the readme with shortcuts to normal windows tools, so nobody's own apps show up in them. run shots.ps1 once first.
$root = Split-Path $PSScriptRoot; $fake = "$env:TEMP\sayorcons-readme"; if (Test-Path $fake) { Remove-Item $fake -Recurse -Force }; New-Item -ItemType Directory $fake | Out-Null
$sh = New-Object -ComObject WScript.Shell; $s = "$env:WINDIR\System32"
@{ 'command prompt' = "$s\cmd.exe"; 'registry' = "$env:WINDIR\regedit.exe"; 'task manager' = "$s\Taskmgr.exe"; 'characters' = "$s\charmap.exe"; 'explorer' = "$env:WINDIR\explorer.exe"; 'magnifier' = "$s\magnify.exe"; 'screen keyboard' = "$s\osk.exe"; 'disk cleanup' = "$s\cleanmgr.exe"; 'resources' = "$s\perfmon.exe"; 'powershell' = "$s\WindowsPowerShell\v1.0\powershell.exe"; 'steps recorder' = "$s\psr.exe"; 'remote desktop' = "$s\mstsc.exe"; 'system info' = "$s\msinfo32.exe"; 'colors' = "$s\colorcpl.exe"; 'defrag' = "$s\dfrgui.exe" }.GetEnumerator() |
    Where-Object { Test-Path $_.Value } | ForEach-Object { $l = $sh.CreateShortcut("$fake\$($_.Key).lnk"); $l.TargetPath = $_.Value; $l.Save() }
& "$root\obj\ui\shots.exe" "$env:TEMP\sayorcons-shots-readme" "$root\obj\readme" readme $fake
