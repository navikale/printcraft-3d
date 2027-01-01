<#
.SYNOPSIS
    Builds everything that belongs to a release into a folder: the app, each tool, the SDK, samples and checksums.
.EXAMPLE
    ./build/release.ps1 -Version 1.0.0
#>
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(-[\w.]+)?$')][string]$Version,
    [string]$Output = (Join-Path $PSScriptRoot '..' 'dist')
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
New-Item -ItemType Directory -Force $Output | Out-Null
$Output = Resolve-Path $Output
$work = Join-Path ([IO.Path]::GetTempPath()) "printcraft-3d-release-$([guid]::NewGuid().ToString('N'))"
$app = Join-Path $work 'PrintCraft-3D'

function New-Zip([string]$Name, [string[]]$Path) {
    $zip = Join-Path $Output "$Name.zip"
    Compress-Archive -Path $Path -DestinationPath $zip -Force
    Write-Host "  $Name.zip  $([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB"
}

try {
    dotnet publish (Join-Path $root 'Presentation/Wpf/PrintCraft3D.Wpf') -p:PublishProfile=Standalone "-p:Version=$Version" -o $app -v quiet --nologo
    if ($LASTEXITCODE) { throw 'The app could not be published.' }
    Copy-Item (Join-Path $root 'LICENSE') $app
    New-Zip 'PrintCraft-3D-win-x64' $app

    # Each tool is a DLL with its core beside it. The names have no version, so that links to the latest release stay the same.
    foreach ($core in Get-ChildItem (Join-Path $app 'Plugins') -Filter 'PrintCraft3D.*.Core.dll') {
        $tool = $core.Name -replace '^PrintCraft3D\.(.+)\.Core\.dll$', '$1'
        New-Zip "PrintCraft-3D-Tool-$tool" @((Join-Path $app "Plugins/PrintCraft3D.$tool.dll"), $core.FullName)
    }

    $sdk = Join-Path $work 'PrintCraft-3D-SDK'
    dotnet build (Join-Path $root 'Presentation/Wpf/PrintCraft3D.Sdk') -c Release "-p:Version=$Version" -p:GenerateDocumentationFile=true "-p:NoWarn=1591%3B1572%3B1573" -v quiet --nologo -o (Join-Path $work 'sdk-build')
    if ($LASTEXITCODE) { throw 'The SDK could not be built.' }
    New-Item -ItemType Directory $sdk | Out-Null
    Copy-Item (Join-Path $work 'sdk-build/PrintCraft3D.*.dll'), (Join-Path $work 'sdk-build/PrintCraft3D.*.xml'), (Join-Path $root 'LICENSE'), (Join-Path $root 'docs/building-tools.md') $sdk
    New-Item -ItemType Directory (Join-Path $sdk 'SpacerTool') | Out-Null
    Copy-Item (Join-Path $root 'examples/SpacerTool/*') (Join-Path $sdk 'SpacerTool') -Include '*.cs', '*.csproj'
    New-Zip 'PrintCraft-3D-SDK' $sdk
    New-Zip 'PrintCraft-3D-Samples' (Join-Path $root 'docs/samples')

    $sums = Get-ChildItem $Output -Filter 'PrintCraft-3D-*.zip' | Sort-Object Name | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)" }
    [IO.File]::WriteAllText((Join-Path $Output 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"))
}
finally { if (Test-Path $work) { Remove-Item $work -Recurse -Force } }
