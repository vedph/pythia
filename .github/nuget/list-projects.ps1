#requires -Version 7
<#
.SYNOPSIS
Creates projects.txt with all the projects of the solution, dependencies
first.

.DESCRIPTION
Run it once when setting up a solution, then remove from projects.txt the
projects which must not be published. Test projects are left out.

A project depends on another one when it references either its project, or
its package (as when Release builds use packages instead of projects).
Conditions are ignored, so references of all the configurations count.

Projects which probably are not libraries get a comment after their path:
  # app           an executable or a web project
  # not packable  IsPackable is false

.PARAMETER Force
Overwrite projects.txt even when it was already edited.
#>
param([switch]$Force)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$target = Join-Path $PSScriptRoot 'projects.txt'

# the template can be overwritten, an edited list cannot
if (-not $Force -and (Test-Path $target) -and
    -not (Select-String $target -Pattern 'MyLib.Core/' -SimpleMatch -Quiet)) {
    throw 'projects.txt was already edited: use -Force to overwrite it.'
}

# Get the values of all the elements or attributes matching an XPath.
function Get-Values([xml]$Xml, [string]$XPath) {
    # PowerShell hides the InnerText property of attributes, not its getter
    $Xml.SelectNodes($XPath) | ForEach-Object { $_.get_InnerText().Trim() }
}

# 1. read the projects
$projects = [ordered]@{} # full path => project
$pathsById = @{}         # package ID => full path
$files = Get-ChildItem $root -Filter '*.csproj' -Recurse -File |
    Where-Object {
        $relative = [IO.Path]::GetRelativePath($root, $_.FullName)
        $relative -notmatch '(^|[\\/])(bin|obj|artifacts|node_modules)[\\/]' -and
        $_.BaseName -notmatch '\.Tests?$'
    } | Sort-Object FullName

foreach ($file in $files) {
    [xml]$xml = Get-Content $file.FullName -Raw
    $folder = $file.DirectoryName

    # local-name() also matches old projects, which have a namespace
    $projectRefs = Get-Values $xml "//*[local-name()='ProjectReference']/@Include"
    $packageRefs = Get-Values $xml "//*[local-name()='PackageReference']/@Include"
    $sdk = Get-Values $xml '/*/@Sdk'
    $outputType = Get-Values $xml "//*[local-name()='OutputType']"
    $packable = Get-Values $xml "//*[local-name()='IsPackable']"

    # the package ID defaults to the assembly name, and this to the file name
    $id = @(Get-Values $xml "//*[local-name()='PackageId']") +
        @(Get-Values $xml "//*[local-name()='AssemblyName']") |
        Where-Object { $_ -and $_ -notmatch '\$\(' } | Select-Object -First 1
    if (-not $id) { $id = $file.BaseName }

    $note = ''
    if ($packable -contains 'false') { $note = 'not packable' }
    elseif ($sdk -match '\.Web$' -or $outputType -match '^(Win)?Exe$') {
        $note = 'app'
    }

    $projects[$file.FullName] = [pscustomobject]@{
        Path = [IO.Path]::GetRelativePath($root, $file.FullName).Replace('\', '/')
        Note = $note
        ProjectRefs = @($projectRefs | Where-Object { $_ } | ForEach-Object {
            [IO.Path]::GetFullPath($_.Replace('\', '/'), $folder) })
        PackageRefs = @($packageRefs | Where-Object { $_ })
    }
    if ($pathsById.ContainsKey($id)) {
        Write-Warning "Package ID $id is used by more than one project."
    }
    else { $pathsById[$id] = $file.FullName }
}
if ($projects.Count -eq 0) { throw "No projects found in $root." }

# 2. sort them, visiting the dependencies of each project before it
$state = @{}
$sorted = [System.Collections.Generic.List[object]]::new()

function Add-Project([string]$Key, [string[]]$Parents) {
    if ($state[$Key] -eq 'done') { return }
    $project = $projects[$Key]
    $chain = @($Parents) + $project.Path
    if ($state[$Key] -eq 'visiting') {
        throw "Circular dependency: $($chain -join ' > ')"
    }
    $state[$Key] = 'visiting'

    $dependencies = @($project.ProjectRefs) +
        @($project.PackageRefs | ForEach-Object { $pathsById[$_] }) |
        Where-Object { $_ -and $projects.Contains($_) } |
        Sort-Object -Unique
    foreach ($dependency in $dependencies) { Add-Project $dependency $chain }

    $state[$Key] = 'done'
    $sorted.Add($project)
}

foreach ($key in @($projects.Keys)) { Add-Project $key @() }

# 3. write the list
$lines = @(
    '# Projects to publish, one path per line, relative to the repository root.'
    '# List dependencies first: each project comes after those it depends on.'
    '# Only the projects listed here are ever packed. Lines with # are comments.'
    ''
) + @($sorted | ForEach-Object {
    $_.Note ? "$($_.Path) # $($_.Note)" : $_.Path
})
Set-Content $target $lines

$sorted | Format-Table Path, Note -AutoSize | Out-Host
Write-Host "$($sorted.Count) projects written to $target."
Write-Host 'Now remove those which must not be published.'
