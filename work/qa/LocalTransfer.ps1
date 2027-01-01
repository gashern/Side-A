param([string]$Name="ui-local")
$ErrorActionPreference='Stop'
$base=Join-Path (Get-Location) "work\qa\$Name"
if(Test-Path -LiteralPath $base){throw "Choose a new QA directory."}
$dir=New-Item -ItemType Directory -Path $base
$bin=Join-Path $base 'test-build'
$null=New-Item -ItemType Directory -Path $bin
Copy-Item -LiteralPath 'work\src' -Destination $base -Recurse
$file=Join-Path $base 'src\Download.cs'
# Only the private QA copy sends the validated video ID to a loopback fixture.
# No test endpoint, substitute URL or alternate input option is in the app build.
$original=Get-Content -LiteralPath $file -Encoding UTF8 -Raw
$key='return Fetch(video,video,dir,rate,naming,saved,token,progress);'
if(!$original.Contains($key)){throw 'The production entry point has changed.'}
$portFinder=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$portFinder.Start()
$port=$portFinder.LocalEndpoint.Port
$portFinder.Stop()
$rewritten=$original.Replace($key,('return Fetch("http://127.0.0.1:'+ $port +'/" + (video.EndsWith("QA_ONLY_099") ? "missing.mp4" : "short.mp4"),video,dir,rate,naming,saved,token,progress);'))
Set-Content -LiteralPath $file -Value $rewritten -Encoding utf8
$null=New-Item -ItemType File -Path "$bin\QA-LOCAL"
Copy-Item -LiteralPath 'work\qa\short.mp4' -Destination $base
# Point the test builder at the same read-only cache of vendor binaries.
$bundle=Join-Path $base 'src\BundleTools.ps1'
$pkg=(Resolve-Path 'work\vendor02').Path
$script=(Get-Content -LiteralPath $bundle -Raw).Replace("Join-Path "+'$PSScriptRoot'+" '..\vendor02'","'"+$pkg.Replace("'","''")+"'")
Set-Content -LiteralPath $bundle -Value $script -Encoding utf8
& "$base\src\Build.ps1" -OutDirectory $bin -SdkDirectory (Resolve-Path 'work\websdk').Path
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs=@("/r:$bin\Side A.exe","/r:$bin\Microsoft.Web.WebView2.Core.dll","/r:$bin\Microsoft.Web.WebView2.Wpf.dll","/r:$net\System.Xaml.dll")
foreach($n in 'WindowsBase','PresentationCore','PresentationFramework'){$refs+="/r:$net\WPF\$n.dll"}
& "$net\csc.exe" /nologo /platform:x64 /target:exe /define:LOCAL_FIXTURE "/out:$bin\UiCheck.exe" @refs 'work\qa\UI.cs'
if($LASTEXITCODE -ne 0){throw "Could not compile UI test harness."}
$media=New-Item -ItemType Directory -Path "$base\fixtures"
Copy-Item -LiteralPath 'work\qa\short.mp4' -Destination $media
$helper=Start-Process -FilePath (Get-Command python.exe).Source -ArgumentList @('-m','http.server',"$port",'--bind','127.0.0.1') -WorkingDirectory $media -WindowStyle Hidden -PassThru
try{
 Start-Sleep -Milliseconds 450
 if($helper.HasExited){throw "No local fixture server."}
 & "$bin\UiCheck.exe" "$base\results"
 if($LASTEXITCODE -ne 0){throw "Local transfer UI test failed."}
 & "$net\csc.exe" /nologo /platform:x64 /target:exe /define:LOCAL_FIXTURE "/out:$bin\CatalogTest.exe" @refs 'work\qa\CatalogTest.cs'
 if($LASTEXITCODE -ne 0){throw "Could not compile catalog UI test harness."}
 & "$bin\CatalogTest.exe" "$base\matched"
 if($LASTEXITCODE -ne 0){throw "Tagged download UI test failed."}
 & "$net\csc.exe" /nologo /codepage:65001 /platform:x64 /target:exe /define:LOCAL_FIXTURE "/out:$bin\CombinedTest.exe" @refs 'work\qa\CombinedTest.cs'
 if($LASTEXITCODE -ne 0){throw "Could not compile combined UI test harness."}
 & "$bin\CombinedTest.exe" "$base\combined"
 if($LASTEXITCODE -ne 0){throw "Combined transfer UI test failed."}
 & "$net\csc.exe" /nologo /codepage:65001 /platform:x64 /target:exe /define:LOCAL_FIXTURE "/out:$bin\AutoTest.exe" @refs 'work\qa\AutoTest.cs'
 if($LASTEXITCODE -ne 0){throw "Could not compile Auto list UI test harness."}
 & "$bin\AutoTest.exe" "$base\auto"
 if($LASTEXITCODE -ne 0){throw "Auto list transfer UI test failed."}
}finally{
 if(!$helper.HasExited){$helper.Kill();$helper.WaitForExit()}
}
