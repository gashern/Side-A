param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
$store=Join-Path $PSScriptRoot '..\vendor02'
$target=Join-Path $Output 'Tools'
$null=New-Item -ItemType Directory -Path $store,$target -Force
function Get-CheckedPackage([string]$Name,[string]$Remote,[string]$Digest) {
    $path=Join-Path $store $Name
    if(!(Test-Path -LiteralPath $path)) {Invoke-WebRequest -Uri $Remote -UseBasicParsing -OutFile $path}
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $Digest){throw "Checksum mismatch for $Name."}
}
Get-CheckedPackage 'yt-dlp.exe' 'https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp.exe' '4ECF269CF8D492DF9A1E5C8B52658A2B531BB18CB7739045229707FA3D8C76B6'
Get-CheckedPackage 'ffmpeg.zip' 'https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip' 'B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD'
$notice=Join-Path $store 'yt-dlp-LICENSE.txt'
if(!(Test-Path -LiteralPath $notice)){Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/yt-dlp/yt-dlp/2026.12.12/LICENSE' -UseBasicParsing -OutFile $notice}
$ff=Join-Path $store 'ffmpeg\ffmpeg-9.1-essentials_build'
if(!(Test-Path -LiteralPath $ff)){Expand-Archive -LiteralPath "$store\ffmpeg.zip" -DestinationPath "$store\ffmpeg"}
if((Get-FileHash -LiteralPath "$ff\bin\ffmpeg.exe").Hash -ne 'ED8F66CB877087A96F5BBB40A2944F0E764F2AD8870D5CB647360D912E62BC07'){throw 'Unexpected FFmpeg binary'}
if((Get-FileHash -LiteralPath "$ff\bin\ffprobe.exe").Hash -ne 'DF0199F606FAA88E9AD192732A7C3987ACFB647663534C297772E17730611A08'){throw 'Unexpected FFprobe binary'}
Copy-Item -LiteralPath "$store\yt-dlp.exe","$ff\bin\ffmpeg.exe","$ff\bin\ffprobe.exe",$notice -Destination $target -Force
Copy-Item -LiteralPath "$ff\LICENSE" -Destination "$target\GPL-3.0.txt" -Force
Copy-Item -LiteralPath "$ff\README.txt" -Destination "$target\FFmpeg-README.txt" -Force
Copy-Item -LiteralPath "$PSScriptRoot\Tools.txt" -Destination $target -Force
