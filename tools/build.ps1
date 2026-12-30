param(
    [string]$Dotnet = "$env:TEMP\dotnet-sdk\dotnet.exe"
)

$ErrorActionPreference = 'Stop'
$mod = Split-Path $PSScriptRoot -Parent
$proj = Join-Path $mod 'Source\ElizabethOfYork.csproj'
$out = Join-Path $mod 'bin\Win64_Shipping_Client'

if (-not (Test-Path $Dotnet)) {
    throw "dotnet not found at '$Dotnet'."
}

New-Item -ItemType Directory -Path $out -Force | Out-Null

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

& $Dotnet build $proj -c Release -o (Join-Path $mod 'Source\out')
if ($LASTEXITCODE -ne 0) { throw "build failed" }

Copy-Item (Join-Path $mod 'Source\out\ElizabethOfYork.dll') (Join-Path $out 'ElizabethOfYork.dll') -Force
Remove-Item (Join-Path $mod 'Source\obj'), (Join-Path $mod 'Source\out') -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "deployed -> $out\ElizabethOfYork.dll"
