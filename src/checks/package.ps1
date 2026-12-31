param([string]$App=(Join-Path $PSScriptRoot '..\bin\EpicGift40.exe'))
$ErrorActionPreference='Stop'
$target=(Resolve-Path -LiteralPath $App).Path
$fw=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$run=Join-Path $PSScriptRoot ('isolated-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$output=Join-Path $run 'PackageProbe.exe'
& "$fw\csc.exe" /nologo /platform:x64 /target:exe /codepage:65001 "/r:$fw\WPF\PresentationFramework.dll" "/r:$fw\WPF\PresentationCore.dll" "/r:$fw\WPF\WindowsBase.dll" /r:System.Xaml.dll "/out:$output" (Join-Path $PSScriptRoot 'PackageProbe.cs')
if($LASTEXITCODE -ne 0){throw 'Could not build package test'}
& $output $target valid
if($LASTEXITCODE -ne 0){throw 'Startup test failed'}
$test=Join-Path $run 'Missing or damaged'
[void][IO.Directory]::CreateDirectory((Join-Path $test 'deps'))
Copy-Item -LiteralPath $target -Destination $test
$copy=Join-Path $test 'EpicGift40.exe'
& $output $copy 'Microsoft.Web.WebView2.Core.dll'
if($LASTEXITCODE -ne 0){throw 'Missing SDK test failed'}
Copy-Item -LiteralPath (Join-Path (Split-Path $target -Parent) 'deps\Microsoft.Web.WebView2.Core.dll') -Destination (Join-Path $test 'deps')
[IO.File]::WriteAllText((Join-Path $test 'deps\WebView2Loader.dll'),'simulated corruption')
& $output $copy 'WebView2Loader.dll'
if($LASTEXITCODE -ne 0){throw 'SDK corruption test failed'}
