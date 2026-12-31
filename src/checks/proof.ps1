param([string]$App=(Join-Path $PSScriptRoot '..\bin\EpicGift40.exe'))
$ErrorActionPreference='Stop'
$sdk=Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $App).Path) 'deps'
$cc=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$run=Join-Path $PSScriptRoot ('isolated-'+[Guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $run
$output=Join-Path $run 'Proof.exe'
& $cc /nologo /platform:x64 /target:exe /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$sdk\Microsoft.Web.WebView2.Core.dll" "/out:$output" (Join-Path $PSScriptRoot 'Proof.cs')
if($LASTEXITCODE -ne 0){throw 'Could not build local test harness'}
$target=(Resolve-Path -LiteralPath $App).Path
$before=(Get-FileHash -LiteralPath $target).Hash
Write-Output "SHA256 $before"
& $output $target $run | Tee-Object -FilePath "$run\proof.log"
if($LASTEXITCODE -ne 0){throw 'Offline check failed'}
if((Get-FileHash -LiteralPath $target).Hash -ne $before){throw 'App changed during check'}
if(Get-ChildItem -LiteralPath "$run\download-area" -Force){throw 'Unexpected output file'}
Write-Output 'Final file check passed, no saved attachment, application file unchanged.'
