<#
.SYNOPSIS
    Checks that tools built for the last release of the app still run in this one: the core and the SDK may gain things, but not lose or change them.
.DESCRIPTION
    Before the first version with this promise, 1.2.0, and after a new major version there is nothing to compare with.
#>
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$now = [version]((([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).SelectSingleNode('//Version').InnerText) -replace '-.*')
$last = git -C $root tag --list 'v*' | Where-Object { $_ -match '^v\d+\.\d+\.\d+$' } | ForEach-Object { [version]$_.Substring(1) } | Where-Object { $_ -ge [version]'1.2.0' -and $_ -le $now -and $_.Major -eq $now.Major } | Sort-Object | Select-Object -Last 1
if (-not $last) { Write-Host "There is no release before $now to compare with."; return }

$work = Join-Path ([IO.Path]::GetTempPath()) "printcraft-3d-compatibility-$([guid]::NewGuid().ToString('N'))"
$rollForward = $env:DOTNET_ROLL_FORWARD
try {
    git -C $root worktree add --detach --quiet (Join-Path $work 'last') "v$last"
    if ($LASTEXITCODE) { throw "Version $last could not be read." }
    dotnet tool install Microsoft.DotNet.ApiCompat.Tool --version 8.0.428 --tool-path (Join-Path $work 'tool')
    if ($LASTEXITCODE) { throw 'The tool that compares could not be installed.' }
    foreach ($side in @{ Name = 'old'; Source = Join-Path $work 'last' }, @{ Name = 'new'; Source = $root }) {
        dotnet build (Join-Path $side.Source 'Presentation/Wpf/PrintCraft3D.Sdk') -c Release -v quiet --nologo -o (Join-Path $work $side.Name)
        if ($LASTEXITCODE) { throw 'The SDK could not be built.' }
    }
    # It is built for .NET 6, which a computer with only newer versions does not have.
    $env:DOTNET_ROLL_FORWARD = 'Major'
    & (Join-Path $work 'tool/apicompat') --version
    if ($LASTEXITCODE) { throw 'The tool that compares does not start.' }
    foreach ($part in 'Core', 'Sdk') {
        $report = & (Join-Path $work 'tool/apicompat') --left (Join-Path $work "old/PrintCraft3D.$part.dll") --right (Join-Path $work "new/PrintCraft3D.$part.dll") 2>&1 | Out-String
        Write-Host $report
        # It ends with 0 even if it finds something, so only its words count.
        if ($LASTEXITCODE -or $report -notmatch 'without finding any breaking changes') { throw "PrintCraft3D.$part lost or changed something that tools of version $last can use. Put it back, for example as an overload." }
    }
    Write-Host "Tools for version $last still run."
}
finally {
    $env:DOTNET_ROLL_FORWARD = $rollForward
    if (Test-Path $work) { Remove-Item $work -Recurse -Force }
    git -C $root worktree prune
}
