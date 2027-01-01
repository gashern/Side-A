param([string]$Name='queue-playback',[string]$Bin='work\bin')
$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$Bin\Side A.exe","/r:$Bin\Microsoft.Web.WebView2.Core.dll","/r:$Bin\Microsoft.Web.WebView2.Wpf.dll","/r:$net\System.Xaml.dll")
foreach($n in 'WindowsBase','PresentationCore','PresentationFramework'){$refs+="/r:$net\WPF\$n.dll"}
& "$net\csc.exe" /nologo /codepage:65001 /platform:x64 /target:exe "/out:$Bin\PlayerQueueTest.exe" @refs 'work\qa\PlayerQueueTest.cs'
if($LASTEXITCODE -ne 0){throw "Harness compilation failed."}

$qaRoot=Join-Path (Get-Location) "work\qa\$Name"
if(Test-Path -LiteralPath $qaRoot){throw 'Use a fresh test directory'}
$null=New-Item -ItemType Directory -Path $qaRoot
foreach($take in 'short','standard'){
  $duration=if($take -eq 'short'){'1.25'}else{'16'}
  & "$Bin\Tools\ffmpeg.exe" -nostdin -loglevel error -f lavfi -i 'anullsrc=r=44100:cl=stereo' -t $duration -codec:a libmp3lame -b:a 128k -n "$qaRoot\$take.mp3"
  if($LASTEXITCODE -ne 0){throw 'Could not generate silent MP3 fixtures'}
}
& ".\$Bin\PlayerQueueTest.exe" "work\qa\$Name"
exit $LASTEXITCODE
