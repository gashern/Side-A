param([string]$Name='ui1',[string]$Bin='work\bin')
$ErrorActionPreference='Stop'
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$Bin\Side A.exe","/r:$Bin\Microsoft.Web.WebView2.Core.dll","/r:$Bin\Microsoft.Web.WebView2.Wpf.dll","/r:$net\System.Xaml.dll")
foreach($n in 'WindowsBase','PresentationCore','PresentationFramework'){$refs+="/r:$net\WPF\$n.dll"}
& "$net\csc.exe" /nologo /platform:x64 /target:exe "/out:$Bin\UiCheck.exe" @refs 'work\qa\UI.cs'
if($LASTEXITCODE -ne 0){throw "Harness compilation failed."}
& ".\$Bin\UiCheck.exe" "work\qa\$Name"
exit $LASTEXITCODE
