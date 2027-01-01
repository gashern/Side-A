param([string]$Name="check-download",[string]$Bin='work\bin')
$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$net\csc.exe" /nologo /platform:x64 /codepage:65001 /target:exe "/out:$Bin\DownloadCheck.exe" "/r:$Bin\Side A.exe" work\qa\DownloadCheck.cs
if($LASTEXITCODE -ne 0){throw "Compilation failed"}
& ".\$Bin\DownloadCheck.exe" "work\qa\$Name"
exit $LASTEXITCODE
