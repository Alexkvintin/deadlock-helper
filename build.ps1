param([string]$OutputDirectory = 'dist', [switch]$ReleaseAssetsOnly, [switch]$TestFixtures, [string]$WebView2Sdk, [string]$ReplayZstdDirectory, [string]$ReplayParserRuntime)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $compiler)) { throw '.NET Framework 4.8 is required.' }

New-Item -ItemType Directory -Force $output | Out-Null
$exe = Join-Path $output 'DeadlockHelper.exe'
$sources = (Get-ChildItem src\*.cs).FullName
$buildFlags = @(if ($TestFixtures) { '/define:TEST_FIXTURES' })
if ($WebView2Sdk) {
    $sdk = (Resolve-Path -LiteralPath $WebView2Sdk).Path
    $core = Join-Path $sdk 'lib/net462/Microsoft.Web.WebView2.Core.dll'
    $winforms = Join-Path $sdk 'lib/net462/Microsoft.Web.WebView2.WinForms.dll'
    $loader = Join-Path $sdk 'runtimes/win-x64/native/WebView2Loader.dll'
    foreach ($file in @($core, $winforms, $loader)) { if (!(Test-Path -LiteralPath $file)) { throw "Incomplete WebView2 SDK at $sdk" } }
    $buildFlags += @('/define:WEBVIEW2', "/r:$core", "/r:$winforms")
}
& $compiler @buildFlags /nologo /target:winexe /platform:x64 /optimize+ /warn:4 "/out:$exe" /win32manifest:src\app.manifest /win32icon:assets\companion.ico /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Web.dll /r:System.Security.dll /r:vendor\Tesseract.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

if ($ReplayZstdDirectory) {
    $replayDependencies = (Resolve-Path -LiteralPath $ReplayZstdDirectory).Path
    foreach ($name in @('libzstd.dll','Zstd-LICENSE.txt')) {
        $dependency = Join-Path $replayDependencies $name
        if (!(Test-Path -LiteralPath $dependency -PathType Leaf)) { throw "Missing replay dependency $name." }
        Copy-Item -LiteralPath $dependency -Destination $output -Force
    }
}

if ($ReplayParserRuntime) {
    $runtime = (Resolve-Path -LiteralPath $ReplayParserRuntime).Path
    foreach ($file in @('python.exe', 'python314.zip', 'LICENSE.txt', 'packages/boon', 'packages/polars', 'packages/zstandard')) {
        if (!(Test-Path -LiteralPath (Join-Path $runtime $file))) { throw "Incomplete replay parser runtime: $file" }
    }
    $parserOutput = Join-Path $output 'replay-parser'
    New-Item -ItemType Directory -Force $parserOutput | Out-Null
    Get-ChildItem -LiteralPath $runtime -Recurse -File | Where-Object {
        $_.FullName -notmatch '[\\/]__pycache__[\\/]' -and $_.Name -ne 'parse_replay.py' -and $_.Extension -ne '.pyc'
    } | ForEach-Object {
        $target = Join-Path $parserOutput $_.FullName.Substring($runtime.Length + 1)
        New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $target -Force
    }
    Copy-Item -LiteralPath replay-parser/parse_replay.py,replay-parser/requirements.txt -Destination $parserOutput -Force
}

Copy-Item vendor\Tesseract.dll,vendor\LICENSE*,vendor\THIRD-PARTY.md,src\DeadlockHelper.exe.config,README.md,LICENSE $output -Force
foreach ($folder in @('x64','tessdata')) {
    $target = Join-Path $output $folder
    New-Item -ItemType Directory -Force $target | Out-Null
    Copy-Item "vendor/$folder/*" $target -Force
}

$assetOutput = Join-Path $output 'assets'
$docsOutput = Join-Path $output 'docs'
New-Item -ItemType Directory -Force $assetOutput,$docsOutput | Out-Null
Copy-Item assets\sources.json,assets\companion.ico,assets\resource-register.json,assets\ranked-seasons.json $assetOutput -Force
Copy-Item assets\brand $assetOutput -Recurse -Force
if ($WebView2Sdk) {
    Copy-Item $core,$winforms,$loader $output -Force
    Copy-Item (Join-Path $sdk 'LICENSE.txt') (Join-Path $output 'WebView2-LICENSE.txt') -Force
    Copy-Item (Join-Path $sdk 'NOTICE.txt') (Join-Path $output 'WebView2-NOTICE.txt') -Force
    Copy-Item assets\profile-web $assetOutput -Recurse -Force
} else {
    $tokenDirectory = Join-Path $assetOutput 'profile-web'
    New-Item -ItemType Directory -Force $tokenDirectory | Out-Null
    Copy-Item assets\profile-web\tokens.css $tokenDirectory -Force
}
if ($ReleaseAssetsOnly) {
    $register = Get-Content assets/resource-register.json -Raw | ConvertFrom-Json
    foreach ($entry in ($register | Where-Object redistribute -eq $true)) {
        $source = Join-Path assets $entry.file
        $target = Join-Path $assetOutput $entry.file
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            New-Item -ItemType Directory -Force (Split-Path $target -Parent) | Out-Null
            Copy-Item -LiteralPath $source -Destination $target -Force
        }
    }
} else {
    foreach ($folder in @('','local-art','ui')) {
        $source = if ($folder) { Join-Path 'assets' $folder } else { 'assets' }
        $target = if ($folder) { Join-Path $assetOutput $folder } else { $assetOutput }
        if (Test-Path $source) {
            New-Item -ItemType Directory -Force $target | Out-Null
            Get-ChildItem $source -Filter *.png -File | Copy-Item -Destination $target -Force
        }
    }
}
Copy-Item docs\HELP.md,docs\PRIVACY.md,docs\CREDITS.md,docs\LICENSE-REVIEW.md $docsOutput -Force
Write-Output "Built $exe"
