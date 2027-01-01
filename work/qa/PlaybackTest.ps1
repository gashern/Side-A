param([string]$Name='playback-check',[string]$Bin='work\bin')
$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$Bin\Side A.exe","/r:$Bin\Microsoft.Web.WebView2.Core.dll","/r:$Bin\Microsoft.Web.WebView2.Wpf.dll","/r:$net\System.Xaml.dll")
foreach($n in 'WindowsBase','PresentationCore','PresentationFramework'){$refs+="/r:$net\WPF\$n.dll"}
& "$net\csc.exe" /nologo /codepage:65001 /platform:x64 /target:exe "/out:$Bin\PlaybackTest.exe" @refs 'work\qa\PlaybackTest.cs'
if($LASTEXITCODE -ne 0){throw "Harness compilation failed."}

& ".\$Bin\PlaybackTest.exe" "work\qa\$Name"
exit $LASTEXITCODE
