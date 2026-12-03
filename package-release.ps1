param(
    [string]$Configuration = 'Release',
    [string]$Version = '1.0.0',
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$safeVersion = ($Version -replace '[^A-Za-z0-9._-]', '_')
if ([string]::IsNullOrWhiteSpace($safeVersion)) { $safeVersion = '1.0.0' }

$binRoot = Join-Path $root "src\Longhorn.ResourceReader\bin\$Configuration"
$cliRoot = Join-Path $root "src\Longhorn.ResourceReader.Cli\bin\$Configuration"
$guiRoot = Join-Path $root "src\Longhorn.ResourceReader.Gui\bin\$Configuration"
$pluginRoot = Join-Path $root "plugin\Longhorn.ResourceReader.ILSpy\bin\$Configuration"

$required = @(
    (Join-Path $binRoot 'Longhorn.ResourceReader.dll'),
    (Join-Path $cliRoot 'ResourceReader.Cli.exe'),
    (Join-Path $guiRoot 'ResourceReader.Gui.exe'),
    (Join-Path $pluginRoot 'Longhorn.ResourceReader.ILSpy.Plugin.dll')
)
foreach ($file in $required) {
    if (!(Test-Path $file)) { throw "Missing build output: $file" }
}

$stageName = "lh-cil-resource-reader-$safeVersion"
$stage = Join-Path $OutputDirectory $stageName
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $stage 'bin') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $stage 'ilspy-plugin') | Out-Null
New-Item -ItemType Directory -Force (Join-Path $stage 'docs') | Out-Null

Copy-Item (Join-Path $binRoot 'Longhorn.ResourceReader.dll') (Join-Path $stage 'bin') -Force
Copy-Item (Join-Path $cliRoot 'ResourceReader.Cli.exe') (Join-Path $stage 'bin') -Force
Copy-Item (Join-Path $guiRoot 'ResourceReader.Gui.exe') (Join-Path $stage 'bin') -Force
Copy-Item (Join-Path $binRoot 'Longhorn.ResourceReader.dll') (Join-Path $stage 'bin') -Force
Copy-Item (Join-Path $pluginRoot 'Longhorn.ResourceReader.ILSpy.Plugin.dll') (Join-Path $stage 'ilspy-plugin') -Force

foreach ($doc in @('README.md', 'README.zh-CN.md')) {
    Copy-Item (Join-Path $root $doc) (Join-Path $stage $doc) -Force
}
foreach ($doc in @('USAGE.md', 'USAGE.zh-CN.md', 'RESOURCE_FORMAT.md')) {
    Copy-Item (Join-Path $root "docs\$doc") (Join-Path $stage "docs\$doc") -Force
}

$zip = Join-Path $OutputDirectory ($stageName + '.zip')
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
Remove-Item $stage -Recurse -Force

$size = (Get-Item $zip).Length
Write-Host ("ZIP: {0} ({1:N1} KB)" -f $zip, ($size / 1KB))
