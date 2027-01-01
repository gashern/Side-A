param([string]$OutDirectory, [string]$SdkDirectory, [switch]$Check)
$ErrorActionPreference='Stop'
if(!$OutDirectory){$OutDirectory=Join-Path $PSScriptRoot '..\bin'}
if(!$SdkDirectory){$SdkDirectory=Join-Path $PSScriptRoot '..\websdk'}
$null=New-Item -ItemType Directory -Path $OutDirectory -Force
$OutDirectory=(Resolve-Path $OutDirectory).Path
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md=Get-ChildItem -LiteralPath ([Environment]::GetFolderPath('ProgramFilesX86')+'\Windows Kits\10\UnionMetadata') -Directory | Where-Object {$_.Name -match '^\d+\.'} | Sort-Object {[version]$_.Name} -Descending | Select-Object -First 1
if(!$md){throw "Windows 10 or 11 SDK metadata is required to build."}
$refs=@("/r:$($md.FullName)\Windows.winmd","/r:$net\System.Runtime.WindowsRuntime.dll","/r:$net\System.Runtime.dll","/r:$net\System.Runtime.InteropServices.WindowsRuntime.dll","/r:$net\System.Windows.Forms.dll","/r:$net\System.Drawing.dll")
foreach($name in 'WindowsBase','PresentationCore','PresentationFramework','System.Xaml'){
 $base=if($name -eq 'System.Xaml'){$net}else{"$net\WPF"}
 $refs+="/r:$base\$name.dll"
}
$refs+="/r:$net\System.Web.Extensions.dll"
$refs+="/r:$net\System.Net.Http.dll"
$flags=@('/nologo','/platform:x64','/optimize+','/codepage:65001')
if(!$Check){
 if(!(Test-Path -LiteralPath "$SdkDirectory\LICENSE.txt")){
   $pkg=Join-Path $OutDirectory 'WebView2.zip'
   Invoke-WebRequest -Uri 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg' -OutFile $pkg -UseBasicParsing
   if((Get-FileHash -LiteralPath $pkg).Hash -ne 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'){throw 'Unexpected SDK package checksum.'}
   Expand-Archive -LiteralPath $pkg -DestinationPath $SdkDirectory
 }
 foreach($name in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.Wpf.dll','WebView2Loader.dll'){
    $file=if($name -eq 'WebView2Loader.dll'){"$SdkDirectory\runtimes\win-x64\native\$name"}else{"$SdkDirectory\lib\net462\$name"}
    $sig=Get-AuthenticodeSignature -LiteralPath $file
    if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'CN=Microsoft Corporation,'){throw "Invalid signature for $name"}
    Copy-Item -LiteralPath $file -Destination $OutDirectory -Force
    if($name -ne 'WebView2Loader.dll'){$refs+="/r:$OutDirectory\$name"}
 }
 Copy-Item -LiteralPath "$SdkDirectory\LICENSE.txt" -Destination "$OutDirectory\WebView2-LICENSE.txt"
 Copy-Item -LiteralPath "$SdkDirectory\NOTICE.txt" -Destination "$OutDirectory\WebView2-NOTICE.txt"
 & "$PSScriptRoot\BundleTools.ps1" -Output $OutDirectory
 $src=(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs').FullName
 & "$net\csc.exe" @flags @refs /target:winexe "/out:$OutDirectory\Side A.exe" "/win32icon:$PSScriptRoot\SideA.ico" "/res:$PSScriptRoot\Theme.xaml,Theme" "/res:$PSScriptRoot\SideA.ico,Mark" "/res:$PSScriptRoot\Landscape.png,Landscape" @src
}else{
 & "$net\csc.exe" @flags @refs /target:exe "/out:$OutDirectory\Check.exe" "$PSScriptRoot\Library.cs" "$PSScriptRoot\Convert.cs" "$PSScriptRoot\..\qa\Check.cs"
}
if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
