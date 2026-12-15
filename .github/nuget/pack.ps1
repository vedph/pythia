#requires -Version 7
<#
.SYNOPSIS
Packs the projects listed in projects.txt, in that order.

.DESCRIPTION
Used by the publish-nuget.yml workflow; it can also be run locally to check
that packing works. It never pushes anything.

Packages are created in artifacts/nuget/out, which is also a package source
for the projects packed next. So, a project can reference a package of the
same solution whose new version has not been published yet.

The repository nuget.config is ignored, because it may list folders which
exist only on a developer PC: packages come from nuget.org and from the
output folder only. A separate package cache is used, so that a local run
does not leave unpublished packages in the user's cache.

.PARAMETER RequireNew
Fail when all the packages are already on nuget.org, which usually means
that the version was not incremented.
#>
param([switch]$RequireNew)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$work = Join-Path $root 'artifacts/nuget'
$out = Join-Path $work 'out'
$config = Join-Path $work 'nuget.config'

# read the list, and check all of it before starting
$projects = @(Get-Content (Join-Path $PSScriptRoot 'projects.txt') |
    ForEach-Object { ($_ -replace '#.*$').Trim().Replace('\', '/') } |
    Where-Object { $_ })
if (-not $projects) { throw 'projects.txt lists no projects.' }
$missing = @($projects | Where-Object {
    -not (Test-Path (Join-Path $root $_) -PathType Leaf) })
if ($missing) { throw "Projects not found: $($missing -join ', ')" }

# start clean
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item $out -ItemType Directory -Force | Out-Null
Set-Content (Join-Path $work '.gitignore') '*'
Set-Content $config @'
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="output" value="out" />
  </packageSources>
</configuration>
'@

# Get the ID and version of a package from its manifest.
function Get-PackageIdentity([string]$Path) {
    $zip = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $entry = $zip.Entries |
            Where-Object { $_.FullName -match '^[^/]+\.nuspec$' } |
            Select-Object -First 1
        $reader = [System.IO.StreamReader]::new($entry.Open())
        $metadata = ([xml]$reader.ReadToEnd()).package.metadata
        return [pscustomobject]@{
            Id = [string]$metadata.id
            # build metadata (+...) is not part of the version on nuget.org
            Version = ([string]$metadata.version -split '\+')[0]
        }
    }
    finally { $zip.Dispose() }
}

# Tell whether a package is new to nuget.org.
function Get-PackageStatus([string]$Id, [string]$Version) {
    $url = 'https://api.nuget.org/v3-flatcontainer/' +
        "$($Id.ToLowerInvariant())/index.json"
    $response = Invoke-WebRequest $url -SkipHttpErrorCheck `
        -MaximumRetryCount 3 -RetryIntervalSec 5
    if ($response.StatusCode -eq 404) { return 'NEW PACKAGE ID' }
    if ($response.StatusCode -ne 200) {
        throw "nuget.org returned $($response.StatusCode) for $Id."
    }
    $versions = ($response.Content | ConvertFrom-Json).versions
    if ($versions -contains $Version) { return 'already published' }
    return 'new version'
}

$packages = [System.Collections.Generic.List[object]]::new()
$oldCache = $env:NUGET_PACKAGES
$env:NUGET_PACKAGES = Join-Path $work 'cache'
Push-Location $root
try {
    foreach ($project in $projects) {
        Write-Host "`n=== $project" -ForegroundColor Cyan
        # persistent build servers would keep files in the cache locked
        dotnet pack $project -c Release -o $out --disable-build-servers `
            "-p:RestoreConfigFile=$config"
        if ($LASTEXITCODE -ne 0) { throw "Packing $project failed." }

        $created = @(Get-ChildItem $out -Filter '*.nupkg' | Where-Object {
            $_.Name -notlike '*.symbols.nupkg' -and
            $_.Name -notin $packages.File })
        if (-not $created) {
            throw "$project created no package: is it packable, and listed once?"
        }
        foreach ($file in $created) {
            $identity = Get-PackageIdentity $file.FullName
            $packages.Add([pscustomobject]@{
                File = $file.Name
                Id = $identity.Id
                Version = $identity.Version
                Status = Get-PackageStatus $identity.Id $identity.Version
            })
        }
    }
}
finally {
    Pop-Location
    $env:NUGET_PACKAGES = $oldCache
}

# the publish job pushes the packages in this order
Set-Content (Join-Path $out 'order.txt') $packages.File

$packages | Format-Table Id, Version, Status -AutoSize | Out-Host
if ($env:GITHUB_STEP_SUMMARY) {
    @('| Package | Version | Status |', '| --- | --- | --- |') +
        @($packages | ForEach-Object {
            "| $($_.Id) | $($_.Version) | $($_.Status) |" }) |
        Add-Content $env:GITHUB_STEP_SUMMARY
}

if (-not ($packages | Where-Object Status -ne 'already published')) {
    $message = 'All packages are already on nuget.org: ' +
        'did you increment the version, commit and push?'
    if ($RequireNew) { throw $message }
    Write-Warning $message
}
