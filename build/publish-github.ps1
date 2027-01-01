<#
.SYNOPSIS
    Puts a tagged version on GitHub as one first commit, without the history of this repository. The tag starts the release there.
.DESCRIPTION
    Branches, tags and settings of this repository stay as they are. Without -Push it only shows what would be pushed.
.EXAMPLE
    ./build/publish-github.ps1 -Repository https://github.com/you/printcraft-3d.git -Name "Your Name" -Email 12345+you@users.noreply.github.com -Push
#>
param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Name,
    [Parameter(Mandatory)][string]$Email,
    [string]$Tag = 'v1.0.0',
    [switch]$Push
)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..')

$old = git log -1 --format=%ae $Tag
if ($LASTEXITCODE) { throw "There is no tag $Tag." }
if ($old -ne $Email) {
    $found = git grep -l -F $old $Tag
    if ($found) { throw "The address of the earlier commits is in these files: $found" }
}

$env:GIT_AUTHOR_NAME = $env:GIT_COMMITTER_NAME = $Name
$env:GIT_AUTHOR_EMAIL = $env:GIT_COMMITTER_EMAIL = $Email
try { $commit = git commit-tree "$Tag^{tree}" -m "PrintCraft-3D $($Tag.TrimStart('v'))" }
finally { Remove-Item Env:GIT_AUTHOR_NAME, Env:GIT_COMMITTER_NAME, Env:GIT_AUTHOR_EMAIL, Env:GIT_COMMITTER_EMAIL }
if ($LASTEXITCODE) { throw 'The commit could not be made.' }

git log --stat=1 --format='%H%nBy %an <%ae>%n%s' $commit | Select-Object -First 3
"$((git ls-tree -r --name-only $commit | Measure-Object).Count) files, $((git rev-list $commit | Measure-Object).Count) commit"
if (-not $Push) { 'Nothing was pushed. Add -Push to publish it.'; return }

git push $Repository "${commit}:refs/heads/main"
if ($LASTEXITCODE) { throw 'The push was refused. The repository on GitHub must be empty, without a README or license.' }
git push $Repository "${commit}:refs/tags/$Tag"
if ($LASTEXITCODE) { throw 'The tag could not be pushed.' }
'Done. The release appears under Actions, and after some minutes under Releases.'
