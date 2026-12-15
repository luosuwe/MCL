param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$CertThumbprint = "",
    [string]$PfxPath = "",
    [string]$PfxPassword = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$dotnet = Join-Path $root ".tools\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }

& $dotnet publish "src\Mcl.App\Mcl.App.csproj" `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o "dist" `
    --nologo

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "已生成单文件: $root\dist\MCL.exe"

# Optional Authenticode signing. A trusted code-signing certificate is required to
# remove the "unknown publisher" status in Windows; a self-signed certificate does
# not change SmartScreen behavior.
$exe = Join-Path $root "dist\MCL.exe"
$cert = $null
if ($PfxPath) {
    if (-not (Test-Path -LiteralPath $PfxPath)) { throw "找不到证书文件: $PfxPath" }
    $secure = ConvertTo-SecureString $PfxPassword -AsPlainText -Force
    $cert = Import-PfxCertificate -FilePath $PfxPath -CertStoreLocation Cert:\CurrentUser\My -Password $secure
} elseif ($CertThumbprint) {
    $cert = Get-Item "Cert:\CurrentUser\My\$CertThumbprint" -ErrorAction Stop
}
if ($cert) {
    $signature = Set-AuthenticodeSignature -LiteralPath $exe -Certificate $cert `
        -HashAlgorithm SHA256 -TimestampServer "http://timestamp.digicert.com"
    Write-Output ("已签名: {0} ({1})" -f $exe, $signature.Status)
    if ($signature.Status -ne "Valid") { exit 1 }
}
