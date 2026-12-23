param(
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$version = '1.2.0'
$project = Join-Path $root 'src\ShandowTimer\ShandowTimer.csproj'
$unitProject = Join-Path $root 'tests\ShandowTimer.Tests\ShandowTimer.Tests.csproj'
$smokeProject = Join-Path $root 'tests\ShandowTimer.UiSmoke\ShandowTimer.UiSmoke.csproj'
$smokeArtifacts = Join-Path $root 'artifacts\ui-smoke'
$releaseRoot = Join-Path $root 'release'
$appDir = Join-Path $releaseRoot 'ShandowTimer'
$zipPath = Join-Path $releaseRoot "ShandowTimer-v$version-win-x64.zip"

Push-Location $root
try {
    Write-Host '== Build ShandowTimer (Release, net472) ==' -ForegroundColor Cyan
    & dotnet build $project -c Release --nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }

    if (-not $SkipTests) {
        Write-Host '== Build and run core tests ==' -ForegroundColor Cyan
        & dotnet build $unitProject -c Release --nologo -v:minimal
        if ($LASTEXITCODE -ne 0) { throw 'Core test build failed.' }
        & (Join-Path $root 'tests\ShandowTimer.Tests\bin\Release\net472\ShandowTimer.Tests.exe')
        if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }

        Write-Host '== Build and run UI/controller smoke tests ==' -ForegroundColor Cyan
        & dotnet build $smokeProject -c Release --nologo -v:minimal
        if ($LASTEXITCODE -ne 0) { throw 'UI smoke test build failed.' }
        New-Item -ItemType Directory -Path $smokeArtifacts -Force | Out-Null
        & (Join-Path $root 'tests\ShandowTimer.UiSmoke\bin\Release\net472\ShandowTimer.UiSmoke.exe') $smokeArtifacts
        if ($LASTEXITCODE -ne 0) { throw 'UI/controller smoke tests failed.' }
    }

    Write-Host '== Stage release folder ==' -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $releaseRoot -Force | Out-Null
    if (Test-Path -LiteralPath $appDir) {
        $resolved = (Resolve-Path -LiteralPath $appDir).Path
        if (-not $resolved.StartsWith($releaseRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clean unexpected path: $resolved"
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
    New-Item -ItemType Directory -Path $appDir -Force | Out-Null
    Copy-Item (Join-Path $root 'src\ShandowTimer\bin\Release\net472\ShandowTimer.exe') $appDir
    Copy-Item (Join-Path $root 'src\ShandowTimer\bin\Release\net472\ShandowTimer.exe.config') $appDir
    Copy-Item (Join-Path $root 'packaging\使用说明.txt') (Join-Path $appDir '使用说明.txt')

    Write-Host '== Create zip package ==' -ForegroundColor Cyan
    if (Test-Path -LiteralPath $zipPath) {
        $resolvedZip = (Resolve-Path -LiteralPath $zipPath).Path
        if (-not $resolvedZip.StartsWith($releaseRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to replace unexpected zip path: $resolvedZip"
        }
        Remove-Item -LiteralPath $resolvedZip -Force
    }
    $stageDir = Join-Path $releaseRoot ('.zip-stage-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path (Join-Path $stageDir 'ShandowTimer') -Force | Out-Null
    Copy-Item (Join-Path $appDir '*') (Join-Path $stageDir 'ShandowTimer')
    try {
        Compress-Archive -Path (Join-Path $stageDir 'ShandowTimer') -DestinationPath $zipPath -CompressionLevel Optimal
    }
    finally {
        if (Test-Path -LiteralPath $stageDir) {
            Remove-Item -LiteralPath $stageDir -Recurse -Force
        }
    }

    $exe = Get-Item (Join-Path $appDir 'ShandowTimer.exe')
    $zip = Get-Item $zipPath
    Write-Host ''
    Write-Host 'Release ready:' -ForegroundColor Green
    Write-Host ("  {0}  ({1:N0} bytes)" -f $exe.FullName, $exe.Length)
    Write-Host ("  {0}  ({1:N0} bytes)" -f $zip.FullName, $zip.Length)
}
finally {
    Pop-Location
}
