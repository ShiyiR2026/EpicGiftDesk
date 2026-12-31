# Optional source-build helper for Windows PowerShell 5.1 or PowerShell 7.
# No arguments: check existing DLLs, fetching the fixed NuGet package only if absent.
# -Package C:\path\Microsoft.Web.WebView2.1.0.2365.46.nupkg : check local package.
# -CompareOnline : fetch and compare the package even if the DLLs already exist.
[CmdletBinding(DefaultParameterSetName='Default')]
param(
    [Parameter(ParameterSetName='Offline',Mandatory=$true)][string]$Package,
    [Parameter(ParameterSetName='Online')][switch]$CompareOnline,
    [string]$Destination=(Join-Path $PSScriptRoot 'deps')
)
$ErrorActionPreference='Stop'
Set-StrictMode -Version 2
Add-Type -AssemblyName System.IO.Compression
$version='1.0.2365.46'
$manifest=@(
    @{ Name='Microsoft.Web.WebView2.Core.dll'; Path='^lib/net4[0-9]{1,2}/Microsoft\.Web\.WebView2\.Core\.dll$'; Hash='98FE2F435D4A3AAAC4B96F4EF11915F12AAAC5BA702214ECA2154F575E3D9D10' },
    @{ Name='WebView2Loader.dll'; Path='^runtimes/win-x64/native/WebView2Loader\.dll$'; Hash='95A001A77B41C642B63D2D5A583CD868C9782C806F9CC03FF55EE95E46601A23' }
)
$folder=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$missing=$false
foreach($item in $manifest){
    $target=Join-Path $folder $item.Name
    if(-not [IO.File]::Exists($target)){$missing=$true;continue}
    if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $item.Hash){
        throw "Refusing to overwrite unexpected file $target"
    }
}
if($missing -or $Package -or $CompareOnline){
    if($Package){
        $stream=[IO.File]::OpenRead((Resolve-Path -LiteralPath $Package).Path)
    }else{
        Add-Type -AssemblyName System.Net.Http
        $address="https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
        $http=New-Object System.Net.Http.HttpClient
        $http.MaxResponseContentBufferSize=32MB
        $http.Timeout=[TimeSpan]::FromSeconds(60)
        try{
            Write-Output "Retrieving $address"
            $stream=[IO.MemoryStream]::new($http.GetByteArrayAsync($address).GetAwaiter().GetResult(),$false)
        }finally{$http.Dispose()}
    }
    try{
        $archive=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read,$true)
        try{
            foreach($item in $manifest){
                $entries=@($archive.Entries | Where-Object {$_.FullName.Replace('\','/') -match $item.Path})
                if($entries.Count -ne 1 -or $entries[0].Length -gt 4MB){throw "Missing, ambiguous or oversized component $($item.Name)"}
                $data=[IO.MemoryStream]::new()
                $inputFile=$entries[0].Open()
                try{
                    $inputFile.CopyTo($data)
                    $data.Position=0
                    if((Get-FileHash -Algorithm SHA256 -InputStream $data).Hash -ne $item.Hash){
                        throw "NuGet entry $($entries[0].FullName) differs from release pin. No files were replaced."
                    }
                    $item.Bytes=$data.ToArray()
                    Write-Output "Matched release pin $($entries[0].FullName)"
                }finally{$inputFile.Dispose();$data.Dispose()}
            }
        }finally{$archive.Dispose()}
    }finally{$stream.Dispose()}
    [void][IO.Directory]::CreateDirectory($folder)
    foreach($item in $manifest){
        $target=Join-Path $folder $item.Name
        if([IO.File]::Exists($target)){continue}
        $outputFile=[IO.File]::Open($target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
        try{$outputFile.Write($item.Bytes,0,$item.Bytes.Length)}finally{$outputFile.Dispose()}
    }
}
foreach($item in $manifest){
    $target=Join-Path $folder $item.Name
    if((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -ne $item.Hash){throw "Invalid hash $target"}
    $sig=Get-AuthenticodeSignature -LiteralPath $target
    if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation,'){
        throw "Could not validate Microsoft signature $target"
    }
    if((Get-Item -LiteralPath $target).VersionInfo.FileVersion -ne $version){throw "Incorrect version $target"}
    Write-Output "Verified $($item.Name) $version Microsoft Corporation $($item.Hash)"
}
