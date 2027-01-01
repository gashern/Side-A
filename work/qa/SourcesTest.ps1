param([string]$Name='sources-check',[string]$Bin='work\bin',[switch]$Live)
$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$Bin\Side A.exe","/r:$Bin\Microsoft.Web.WebView2.Core.dll","/r:$Bin\Microsoft.Web.WebView2.Wpf.dll","/r:$net\System.Xaml.dll")
foreach($n in 'WindowsBase','PresentationCore','PresentationFramework'){$refs+="/r:$net\WPF\$n.dll"}
& "$net\csc.exe" /nologo "/r:$net\System.Net.Http.dll" /platform:x64 /target:exe "/out:$Bin\SourcesTest.exe" @refs 'work\qa\SourcesTest.cs'
if($LASTEXITCODE -ne 0){throw "Harness compilation failed."}
$mode=if($Live){"live"}else{"offline"}
& ".\$Bin\SourcesTest.exe" "work\qa\$Name" $mode
exit $LASTEXITCODE
