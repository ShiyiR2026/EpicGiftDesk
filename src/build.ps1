param([switch]$Test,[switch]$Quick,[string]$OutDir=(Join-Path $PSScriptRoot 'bin'))
$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $sdk=Join-Path $PSScriptRoot 'deps'
    $fw=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
    $pinned=@{
        'Microsoft.Web.WebView2.Core.dll'='98FE2F435D4A3AAAC4B96F4EF11915F12AAAC5BA702214ECA2154F575E3D9D10'
        'WebView2Loader.dll'='95A001A77B41C642B63D2D5A583CD868C9782C806F9CC03FF55EE95E46601A23'
    }
    function Copy-VerifiedGiftDependencies([string]$folder){
        $dir=Join-Path $folder 'deps'
        [void][IO.Directory]::CreateDirectory($dir)
        foreach($name in $pinned.Keys){
            $src=Join-Path $sdk $name
            if(!(Test-Path -LiteralPath $src)){throw "Missing $name. Restore the SDK in deps first."}
            if((Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash -ne $pinned[$name]){throw "Wrong SDK file: $name"}
            if($sdk -ne $dir){Copy-Item -LiteralPath $src -Destination $dir}
        }
        if($sdk -ne $dir){Get-ChildItem -LiteralPath $sdk -File |Where-Object {$_.Extension -in @('.txt','.md')} |Copy-Item -Destination $dir}
    }
    $destination=[IO.Path]::GetFullPath($OutDir)
    [void][IO.Directory]::CreateDirectory($destination)
    Copy-VerifiedGiftDependencies $destination
    $cc="$fw\csc.exe"
    $temp=[IO.Path]::Combine($PSScriptRoot, 'obj', 'Gift-'+[Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($temp)
    & $cc /nologo /t:exe /codepage:65001 "/out:$temp\Icon.exe" Icon.cs
    if($LASTEXITCODE -ne 0){throw 'Icon build failed'}
    & "$temp\Icon.exe" "$temp\Gift.ico"
    if($LASTEXITCODE -ne 0){throw 'Icon export failed'}
    $opts=@('/nologo','/platform:x64','/optimize+','/codepage:65001','/r:System.Net.Http.dll','/r:System.Web.Extensions.dll',
        "/r:$sdk\Microsoft.Web.WebView2.Core.dll","/r:$fw\WPF\PresentationFramework.dll","/r:$fw\WPF\PresentationCore.dll",
        "/r:$fw\WPF\WindowsBase.dll",'/r:System.Xaml.dll','/resource:Main.xaml,Main.xaml','/resource:product.js,product.js',
        '/resource:guard.js,guard.js','/resource:region.js,region.js','/resource:launcher.js,launcher.js','/resource:browse.js,browse.js','/resource:catalog-20261231.json,catalog-20261231.json',
        '/resource:Welcome.xaml,Welcome.xaml',"/win32icon:$temp\Gift.ico",'FollowUp.cs','App.cs','Public.cs','Store.cs','Catalog.cs','Inventory.cs','GraphFeed.cs','HtmlShelf.cs')
    & $cc /t:winexe "/out:$destination\EpicGift40.exe" @opts
    if($LASTEXITCODE -ne 0){throw 'Build failed'}
    if($Test -or $Quick){
        Copy-VerifiedGiftDependencies $temp
        & $cc /t:exe /main:EpicGift.Tests "/out:$temp\Tests.exe" @opts 'Tests.cs' 'OfferTests.cs' 'PublicTests.cs' 'FollowUpTests.cs' 'GraphTests.cs' 'InventoryTests.cs' 'HtmlShelfTests.cs' 'IndexTests.cs'
        if($LASTEXITCODE -ne 0){throw 'Test build failed'}
        if($Quick){& "$temp\Tests.exe" $temp $destination --quick}else{& "$temp\Tests.exe" $temp $destination}
        if($LASTEXITCODE -ne 0){throw 'Test failed'}
        node launcher.test.js
        if($LASTEXITCODE -ne 0){throw 'Launcher tests failed'}
        node region.test.js
        if($LASTEXITCODE -ne 0){throw 'Region tests failed'}
        node guard.test.js
        if($LASTEXITCODE -ne 0){throw 'Checkout tests failed'}
        node product.test.js
        if($LASTEXITCODE -ne 0){throw 'Product tests failed'}
        node browse.test.js
        if($LASTEXITCODE -ne 0){throw 'Browse tests failed'}
    }
    Get-Item -LiteralPath "$destination\EpicGift40.exe" | Select-Object Name,Length
} finally { Pop-Location }

