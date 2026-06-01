# Rebuild BifrostAstap-<version>.msi from sources.
# Refreshes both publish folders first, then invokes wix.exe.

$ErrorActionPreference = 'Stop'
$RepoRoot = (Resolve-Path "$PSScriptRoot\..\..").Path

Push-Location $RepoRoot
try {
    Write-Host "Publishing BifrostAstap (Release, framework-dependent)..." -ForegroundColor Cyan
    dotnet publish BifrostAstap\BifrostAstap.csproj -c Release -r win-x64 --self-contained false -o BifrostAstap\publish | Out-Null

    Write-Host "Publishing BifrostDemo (Release, framework-dependent)..." -ForegroundColor Cyan
    dotnet publish BifrostDemo\BifrostDemo.csproj   -c Release -r win-x64 --self-contained false -o BifrostDemo\publish | Out-Null

    $wxs = "BifrostAstap\installer-msi\BifrostAstap.wxs"
    $version = (Select-String -Path $wxs -Pattern 'ProductVersion\s*=\s*"([^"]+)"').Matches[0].Groups[1].Value
    $out = "BifrostAstap\installer-msi\Output\BifrostAstap-$version.msi"

    Write-Host "Building $out..." -ForegroundColor Cyan
    & wix build $wxs -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -out $out
    if ($LASTEXITCODE -ne 0) { throw "wix build failed" }

    Write-Host "Done: $out" -ForegroundColor Green
} finally {
    Pop-Location
}
