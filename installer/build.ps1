$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$here=$PSScriptRoot
$stage=Join-Path $here 'prepared'
New-Item -ItemType Directory -Path $stage,"$stage\runtime" -Force | Out-Null
node .\verify.cjs
if ($LASTEXITCODE -ne 0){throw 'Release verification failed'}
$v=(Get-Content -LiteralPath "$stage\version.txt" -Raw).Trim()
if ($v -notmatch '^\d{1,4}\.\d{1,4}\.\d{1,4}$'){throw 'Invalid version'}
node .\ikona.cjs "$stage\Atlas.ico"
if ($LASTEXITCODE -ne 0){throw 'Icon creation failed'}
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/win32icon:$stage\Atlas.ico" "/out:$stage\TeyvatAtlas.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll .\AtlasPC.cs
if ($LASTEXITCODE -ne 0){throw 'Desktop build failed'}
Copy-Item -LiteralPath '.\start.mjs','.\assets','.\Atlas-HoYoLAB','.\Atlas-Mapy' -Destination $stage -Recurse
if (@(Get-ChildItem -LiteralPath "$stage\assets" -File -Recurse -Filter '*.png').Count -lt 22){throw 'Incomplete artwork'}
$sdkVersion='1.0.3537.50'
nuget install Microsoft.Web.WebView2 -Version $sdkVersion -Source 'https://api.nuget.org/v3/index.json' -OutputDirectory "$here\sdk" -NonInteractive -DirectDownload
if ($LASTEXITCODE -ne 0){throw 'WebView2 SDK unavailable'}
$sdk=Join-Path $here "sdk\Microsoft.Web.WebView2.$sdkVersion"
foreach($file in @('Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll')){
    Copy-Item -LiteralPath "$sdk\lib\net462\$file" -Destination $stage
}
Copy-Item -LiteralPath "$sdk\runtimes\win-x64\native\WebView2Loader.dll" -Destination $stage
Copy-Item -LiteralPath "$sdk\LICENSE.txt" -Destination "$stage\WebView2-LICENSE.txt"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/win32icon:$stage\Atlas.ico" "/out:$stage\AtlasChronicle.exe" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/reference:$stage\Microsoft.Web.WebView2.Core.dll" "/reference:$stage\Microsoft.Web.WebView2.WinForms.dll" /resource:Atlas-HoYoLAB\prenos.js,Chronicle.js .\HoYoLAB.cs
if ($LASTEXITCODE -ne 0){throw 'Chronicle build failed'}
if (!(Test-Path -LiteralPath "$stage\AtlasLive.exe")){throw 'Missing signed LIVE payload'}
$nodeSource='https://nodejs.org/dist'
$releases=Invoke-RestMethod "$nodeSource/index.json" -MaximumRetryCount 3 -TimeoutSec 60
$ver=($releases | Where-Object { $_.version -match '^v24\.\d+\.\d+$' -and $_.lts -and $_.files -contains 'win-x64-zip' } | Select-Object -First 1).version
if($ver -isnot [string] -or $ver -notmatch '^v24\.\d+\.\d+$'){throw 'No Windows Node LTS release'}
$archive="node-$ver-win-x64.zip"
$checks=(Invoke-WebRequest -Uri "$nodeSource/$ver/SHASUMS256.txt" -MaximumRetryCount 3 -TimeoutSec 60).Content
if($checks -is [byte[]]){$checks=[Text.Encoding]::UTF8.GetString($checks)}
$expected=[regex]::Match($checks,('(?im)^([0-9a-f]{64})\s+'+[regex]::Escape($archive)+'\s*$')).Groups[1].Value
if(!$expected){throw 'Node checksum not available'}
if (!(Test-Path -LiteralPath $archive -PathType Leaf) -or (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
    Invoke-WebRequest "$nodeSource/$ver/$archive" -OutFile $archive -MaximumRetryCount 3 -TimeoutSec 180
}
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected){throw 'Invalid Node archive'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$bundle=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $archive).Path)
try {
    foreach ($part in @('node.exe','LICENSE')) {
        $entry=$bundle.GetEntry("node-$ver-win-x64/$part")
        if (!$entry -or !$entry.Length) {throw "Missing runtime file $part"}
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path "$stage\runtime" $part),$true)
    }
} finally {$bundle.Dispose()}
Write-Output "Bundled Node $ver $expected"
$compiler=Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Inno Setup 6\ISCC.exe'
if(!(Test-Path -LiteralPath $compiler)){
    choco install innosetup -y --no-progress --limit-output
    if($LASTEXITCODE -notin @(0,1641,3010)){throw "Inno Setup installation failed $LASTEXITCODE"}
}
if(!(Test-Path -LiteralPath $compiler)){
    $compiler=(Get-ChildItem -LiteralPath ([Environment]::GetFolderPath('ProgramFilesX86')) -Directory -Filter 'Inno Setup *' | ForEach-Object {Join-Path $_.FullName 'ISCC.exe'} | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1)
}
if(!$compiler){throw 'ISCC compiler not found'}
& $compiler /Qp "/DAtlasVersion=$v" .\atlas.iss
if($LASTEXITCODE -ne 0){throw 'Installer compilation failed'}
$setup=Join-Path $here 'out\Teyvat-Atlas-Setup.exe'
$dest=Join-Path $env:RUNNER_TEMP 'Atlas Install Test'
$setupLog=Join-Path $env:RUNNER_TEMP 'Atlas-setup.log'
$inst=Start-Process -FilePath $setup -ArgumentList "/SP- /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /DIR=""$dest"" /LOG=""$setupLog""" -PassThru -Wait -WindowStyle Hidden
if($inst.ExitCode -ne 0){Get-Content -LiteralPath $setupLog -Tail 30;throw "Installer exit code $($inst.ExitCode)"}
$exe=Join-Path $dest 'TeyvatAtlas.exe'
if((Get-Content -LiteralPath "$dest\version.txt" -Raw).Trim() -ne $v){throw 'Wrong installed version'}
if(!(Test-Path -LiteralPath "$dest\runtime\LICENSE")){throw 'Missing runtime license'}
$app=Start-Process -FilePath $exe -ArgumentList '--check' -PassThru -Wait -WindowStyle Hidden
if($app.ExitCode -ne 0){throw "First startup failed $($app.ExitCode)"}
$qa=Join-Path $env:RUNNER_TEMP 'chronicle-result.json'
$test=Start-Process -FilePath "$dest\AtlasLive.exe" -ArgumentList '--check' -RedirectStandardOutput $qa -PassThru -Wait -WindowStyle Hidden
if($test.ExitCode -ne 0 -or !(Get-Content -LiteralPath $qa -Raw | ConvertFrom-Json).ok){throw 'Live check failed'}
$tcg=Start-Process -FilePath "$dest\AtlasLive.exe" -ArgumentList '--tcg-check' -RedirectStandardOutput $qa -PassThru -Wait -WindowStyle Hidden
if($tcg.ExitCode -ne 0 -or !(Get-Content -LiteralPath $qa -Raw | ConvertFrom-Json).ok){throw 'TCG overlay check failed'}
if((Get-Content -LiteralPath "$dest\Atlas-Mapy\manifest.json" -Raw | ConvertFrom-Json).version -ne $v){throw 'Wrong map extension version'}
Write-Output 'PASS LIVE, TCG and map extension'
$test=Start-Process -FilePath "$dest\AtlasChronicle.exe" -ArgumentList '--check' -RedirectStandardOutput $qa -PassThru -Wait -WindowStyle Hidden
if($test.ExitCode -ne 0 -or !(Get-Content -LiteralPath $qa -Raw | ConvertFrom-Json).ok){throw 'Chronicle check failed'}
if ($env:GITHUB_REF -like 'refs/heads/build/windows-*') {
    $qa=Join-Path $env:RUNNER_TEMP 'webview-result.json'
    $test=Start-Process -FilePath "$dest\AtlasChronicle.exe" -ArgumentList '--check-view' -RedirectStandardOutput $qa -PassThru -WindowStyle Hidden
    if(!$test.WaitForExit(55000)){ $test.Kill(); throw 'WebView2 timed out' }
    $test.WaitForExit()
    Get-Content -LiteralPath $qa
    if ($test.ExitCode -ne 0 -or !(Get-Content -LiteralPath $qa -Raw | ConvertFrom-Json).webview){throw 'WebView2 page test unavailable'}
    Write-Output 'PASS Windows WebView2 Battle Chronicle'
}
Write-Output "PASS clean Windows installation $v"
$remove=Start-Process -FilePath "$dest\unins000.exe" -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait -WindowStyle Hidden
if($remove.ExitCode -ne 0 -or (Test-Path -LiteralPath $exe)){throw 'Uninstall failed'}
Write-Output 'PASS Windows uninstall'
Get-FileHash -LiteralPath $setup -Algorithm SHA256 | Format-List
