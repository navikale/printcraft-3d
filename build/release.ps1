<#
.SYNOPSIS
    Builds everything that belongs to a release into a folder: the app, each tool, the SDK, samples and checksums. Or only one tool.
.DESCRIPTION
    The version of the app is in Directory.Build.props, and that of each tool in the folder tools.
    files.txt in the output lists the files with the labels that they get on GitHub. The app reads the versions of tools from those.
.PARAMETER Tool
    Builds only this tool, as committed, with the core of the oldest version of the app that it says it runs in. So it cannot use what that version does not have.
.EXAMPLE
    ./build/release.ps1
.EXAMPLE
    ./build/release.ps1 -Tool HoseAdapters
#>
param(
    [ValidatePattern('^[A-Za-z0-9]+$')][string]$Tool,
    [string]$Output = (Join-Path $PSScriptRoot '..' 'dist')
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
if ($Tool -and -not (Test-Path (Join-Path $root "tools/$Tool.props"))) { throw "There is no tools/$Tool.props." }
New-Item -ItemType Directory -Force $Output | Out-Null
$Output = Resolve-Path $Output
$work = Join-Path ([IO.Path]::GetTempPath()) "printcraft-3d-release-$([guid]::NewGuid().ToString('N'))"
$labels = @{}

function Read-Property([string]$File, [string]$Name) { ([xml](Get-Content $File -Raw)).SelectSingleNode("//$Name").InnerText }

function New-Zip([string]$Name, [string[]]$Path) {
    $zip = Join-Path $Output "$Name.zip"
    Compress-Archive -Path $Path -DestinationPath $zip -Force
    Write-Host "  $Name.zip  $([math]::Round((Get-Item $zip).Length / 1MB, 1)) MB  $($labels["$Name.zip"])"
}

# Each tool is a DLL with its core beside it. The names have no version, so that links to the latest release stay the same.
function New-ToolZip([string]$Name, [string]$Folder, [string]$Source) {
    $about = Join-Path $Source "tools/$Name.props"
    # ReleaseFeed reads this. Change both together.
    $labels["PrintCraft-3D-Tool-$Name.zip"] = "$(Read-Property $about ToolTitle) $(Read-Property $about Version), needs PrintCraft-3D $(Read-Property $about MinimumAppVersion) or later"
    New-Zip "PrintCraft-3D-Tool-$Name" @((Join-Path $Folder "PrintCraft3D.$Name.dll"), (Join-Path $Folder "PrintCraft3D.$Name.Core.dll"))
}

function Build-Tool {
    $source = Join-Path $work 'source'
    git -C $root worktree add --detach --quiet $source HEAD
    if ($LASTEXITCODE) { throw 'The source could not be copied.' }
    $least = Read-Property (Join-Path $source "tools/$Tool.props") MinimumAppVersion
    git -C $root rev-parse --quiet --verify "refs/tags/v$least^{commit}" | Out-Null
    if ($LASTEXITCODE -eq 0) {
        foreach ($part in 'PrintCraft3D.Core', 'Presentation/Wpf/PrintCraft3D.Sdk') {
            Remove-Item (Join-Path $source $part) -Recurse -Force
            git -C $source checkout --quiet "v$least" -- $part
            if ($LASTEXITCODE) { throw "$part of version $least could not be read." }
        }
    }
    elseif ($env:GITHUB_REF_TYPE -eq 'tag') { throw "$Tool needs version $least of the app, which is not released." }
    else { Write-Warning "Version $least of the app has no tag yet, so this was built with the core as it is now." }
    $built = Join-Path $work 'tool'
    dotnet build (Join-Path $source "Presentation/Wpf/PrintCraft3D.$Tool.Wpf") -c Release -v quiet --nologo -o $built
    if ($LASTEXITCODE) { throw "$Tool could not be built with the core of version $least. If it uses something newer, raise MinimumAppVersion in tools/$Tool.props." }
    New-ToolZip $Tool $built $source
}

function Build-All {
    $app = Join-Path $work 'PrintCraft-3D'
    dotnet publish (Join-Path $root 'Presentation/Wpf/PrintCraft3D.Wpf') -p:PublishProfile=Standalone -o $app -v quiet --nologo
    if ($LASTEXITCODE) { throw 'The app could not be published.' }
    Copy-Item (Join-Path $root 'LICENSE') $app
    New-Zip 'PrintCraft-3D-win-x64' $app
    foreach ($core in Get-ChildItem (Join-Path $app 'Plugins') -Filter 'PrintCraft3D.*.Core.dll') { New-ToolZip ($core.Name -replace '^PrintCraft3D\.(.+)\.Core\.dll$', '$1') $core.DirectoryName $root }

    $sdk = Join-Path $work 'PrintCraft-3D-SDK'
    dotnet build (Join-Path $root 'Presentation/Wpf/PrintCraft3D.Sdk') -c Release -p:GenerateDocumentationFile=true "-p:NoWarn=1591%3B1572%3B1573" -v quiet --nologo -o (Join-Path $work 'sdk-build')
    if ($LASTEXITCODE) { throw 'The SDK could not be built.' }
    New-Item -ItemType Directory $sdk | Out-Null
    Copy-Item (Join-Path $work 'sdk-build/PrintCraft3D.*.dll'), (Join-Path $work 'sdk-build/PrintCraft3D.*.xml'), (Join-Path $root 'LICENSE'), (Join-Path $root 'docs/building-tools.md') $sdk
    New-Item -ItemType Directory (Join-Path $sdk 'SpacerTool') | Out-Null
    Copy-Item (Join-Path $root 'examples/SpacerTool/*') (Join-Path $sdk 'SpacerTool') -Include '*.cs', '*.csproj'
    New-Zip 'PrintCraft-3D-SDK' $sdk
    New-Zip 'PrintCraft-3D-Samples' (Join-Path $root 'docs/samples')
}

try {
    # Nothing of an earlier run may get into the checksums.
    Get-ChildItem $Output -Filter 'PrintCraft-3D-*.zip' | Remove-Item
    if ($Tool) { Build-Tool } else { Build-All }
    $files = Get-ChildItem $Output -Filter 'PrintCraft-3D-*.zip' | Sort-Object Name
    $sums = $files | ForEach-Object { "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($_.Name)" }
    [IO.File]::WriteAllText((Join-Path $Output 'SHA256SUMS.txt'), (($sums -join "`n") + "`n"))
    $list = @($files | ForEach-Object { if ($labels[$_.Name]) { "$($_.Name)#$($labels[$_.Name])" } else { $_.Name } }) + 'SHA256SUMS.txt'
    [IO.File]::WriteAllText((Join-Path $Output 'files.txt'), (($list -join "`n") + "`n"))
}
finally {
    if (Test-Path $work) { Remove-Item $work -Recurse -Force }
    git -C $root worktree prune
}
