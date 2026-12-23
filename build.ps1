param(
    [switch]$SkipTests,
    [switch]$SkipSigning,
    [string]$CertificateThumbprint = '071755FE08DC7531F19ACF3F13DAACE36865D78A',
    [string]$TimestampServer = 'http://timestamp.digicert.com'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$version = '1.4.1'
$project = Join-Path $root 'src\ShadowTimer\ShadowTimer.csproj'
$unitProject = Join-Path $root 'tests\ShadowTimer.Tests\ShadowTimer.Tests.csproj'
$smokeProject = Join-Path $root 'tests\ShadowTimer.UiSmoke\ShadowTimer.UiSmoke.csproj'
$smokeArtifacts = Join-Path $root 'artifacts\ui-smoke'
$releaseRoot = Join-Path $root 'release'

Push-Location $root
try {
    Write-Host '== Build ShadowTimer (Release, net472) ==' -ForegroundColor Cyan
    & dotnet build $project -c Release --nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Application build failed.' }

    if (-not $SkipTests) {
        Write-Host '== Build and run core tests ==' -ForegroundColor Cyan
        & dotnet build $unitProject -c Release --nologo -v:minimal
        if ($LASTEXITCODE -ne 0) { throw 'Core test build failed.' }
        & (Join-Path $root 'tests\ShadowTimer.Tests\bin\Release\net472\ShadowTimer.Tests.exe')
        if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }

        Write-Host '== Build and run UI/controller smoke tests ==' -ForegroundColor Cyan
        & dotnet build $smokeProject -c Release --nologo -v:minimal
        if ($LASTEXITCODE -ne 0) { throw 'UI smoke test build failed.' }
        New-Item -ItemType Directory -Path $smokeArtifacts -Force | Out-Null
        & (Join-Path $root 'tests\ShadowTimer.UiSmoke\bin\Release\net472\ShadowTimer.UiSmoke.exe') $smokeArtifacts
        if ($LASTEXITCODE -ne 0) { throw 'UI/controller smoke tests failed.' }
    }

    Write-Host '== Create timestamped release build folder ==' -ForegroundColor Cyan
    New-Item -ItemType Directory -Path $releaseRoot -Force | Out-Null
    $buildStamp = Get-Date -Format 'yyyyMMdd_HHmm'
    $baseBuildName = "ST_v${version}_build_$buildStamp"
    $buildName = $baseBuildName
    $collisionIndex = 2
    while (Test-Path -LiteralPath (Join-Path $releaseRoot $buildName)) {
        $buildName = $baseBuildName + '_' + $collisionIndex
        $collisionIndex++
    }
    $buildRoot = Join-Path $releaseRoot $buildName
    $appDir = Join-Path $buildRoot 'release'
    $zipPath = Join-Path $buildRoot "ShadowTimer_v${version}_portable.zip"
    New-Item -ItemType Directory -Path $appDir -Force | Out-Null
    Copy-Item (Join-Path $root 'src\ShadowTimer\bin\Release\net472\ShadowTimer.exe') $appDir
    Copy-Item (Join-Path $root 'src\ShadowTimer\bin\Release\net472\ShadowTimer.exe.config') $appDir
    Copy-Item (Join-Path $root 'packaging\使用说明.txt') (Join-Path $appDir '使用说明.txt')
    Copy-Item (Join-Path $root 'LICENSE') (Join-Path $appDir 'LICENSE')

    $publishedExe = Join-Path $appDir 'ShadowTimer.exe'
    if (-not $SkipSigning) {
        Write-Host '== Sign ShadowTimer.exe (Authenticode, SHA-256, RFC 3161 timestamp) ==' -ForegroundColor Cyan
        $signingCert = Get-ChildItem "Cert:\CurrentUser\My\$CertificateThumbprint" -ErrorAction SilentlyContinue
        if (-not $signingCert -or -not $signingCert.HasPrivateKey) {
            throw "找不到带私钥的代码签名证书 $CertificateThumbprint。请安装证书，或显式使用 -SkipSigning 生成未签名构建。"
        }

        & Set-AuthenticodeSignature -LiteralPath $publishedExe -Certificate $signingCert -HashAlgorithm SHA256 -TimestampServer $TimestampServer -ErrorAction Stop | Out-Null
        $verify = Get-AuthenticodeSignature -LiteralPath $publishedExe -ErrorAction Stop
        if (-not $verify -or $verify.Status -ne 'Valid') {
            throw "Authenticode 签名校验失败：$($verify.Status) $($verify.StatusMessage)"
        }
        if (-not $verify.SignerCertificate -or $verify.SignerCertificate.Thumbprint -ne $signingCert.Thumbprint) {
            throw '签名者证书指纹与指定证书不一致。'
        }
        if ($TimestampServer -and -not $verify.TimeStamperCertificate) {
            throw "签名已生成，但未取得时间戳（$TimestampServer）。"
        }
        Write-Host ("Signed: {0} | status={1} | signer={2} | thumbprint={3} | timestamp={4}" -f $publishedExe, $verify.Status, $verify.SignerCertificate.Subject, $verify.SignerCertificate.Thumbprint, $(if ($verify.TimeStamperCertificate) { $verify.TimeStamperCertificate.Subject } else { '(none)' })) -ForegroundColor Green
    }
    else {
        Write-Warning '跳过 Authenticode 签名（-SkipSigning）；该发布包不可作为已签名版本交付。'
    }

    Write-Host '== Create portable zip package ==' -ForegroundColor Cyan
    $stageDir = Join-Path $buildRoot ('.zip-stage-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path (Join-Path $stageDir 'ShadowTimer') -Force | Out-Null
    Copy-Item (Join-Path $appDir '*') (Join-Path $stageDir 'ShadowTimer')
    try {
        Compress-Archive -Path (Join-Path $stageDir 'ShadowTimer') -DestinationPath $zipPath -CompressionLevel Optimal
    }
    finally {
        if (Test-Path -LiteralPath $stageDir) {
            Remove-Item -LiteralPath $stageDir -Recurse -Force
        }
    }

    $exe = Get-Item (Join-Path $appDir 'ShadowTimer.exe')
    $zip = Get-Item $zipPath
    Write-Host ''
    Write-Host 'Release ready:' -ForegroundColor Green
    Write-Host ("  Build folder: {0}" -f $buildRoot)
    Write-Host ("  Release dir:  {0}" -f $appDir)
    Write-Host ("  Executable:   {0}  ({1:N0} bytes)" -f $exe.FullName, $exe.Length)
    Write-Host ("  Portable zip: {0}  ({1:N0} bytes)" -f $zip.FullName, $zip.Length)
}
finally {
    Pop-Location
}
