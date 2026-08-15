param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Require([bool]$condition, [string]$message) {
    if (-not $condition) { throw $message }
}

function Normalize([string]$path) {
    return [System.IO.Path]::GetFullPath($path).TrimEnd([System.IO.Path]::DirectorySeparatorChar)
}

function Resolve-ProjectPath([string]$basePath, [string]$path) {
    if ([System.IO.Path]::IsPathRooted($path)) {
        return Normalize $path
    }

    return Normalize (Join-Path $basePath $path)
}

$packageRoot = Join-Path $root 'Packages/com.weave.platform'
$sourceRoots = @(
    (Join-Path $packageRoot 'Runtime'),
    (Join-Path $packageRoot 'Editor'),
    (Join-Path $packageRoot 'Tests')
)
$definitions = @{}
foreach ($sourceRoot in $sourceRoots) {
    if (-not (Test-Path -LiteralPath $sourceRoot)) { continue }
    foreach ($file in Get-ChildItem -LiteralPath $sourceRoot -Filter '*.asmdef' -Recurse) {
        $document = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        Require (-not [string]::IsNullOrWhiteSpace($document.name)) "Assembly name is missing: $($file.FullName)"
        Require (-not $definitions.ContainsKey($document.name)) "Assembly name is duplicated: $($document.name)"
        $definitions[$document.name] = [pscustomobject]@{
            Name = $document.name
            Directory = Normalize $file.DirectoryName
            References = @($document.references)
            File = $file.FullName
        }
    }
}
Require ($definitions.Count -gt 0) 'No first-party assembly definitions were found.'

$sourceOwners = @{}
foreach ($sourceRoot in $sourceRoots) {
    if (-not (Test-Path -LiteralPath $sourceRoot)) { continue }
    foreach ($source in Get-ChildItem -LiteralPath $sourceRoot -Filter '*.cs' -File -Recurse) {
        $full = Normalize $source.FullName
        $owner = $definitions.Values |
            Where-Object { $full.StartsWith($_.Directory + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) } |
            Sort-Object { $_.Directory.Length } -Descending |
            Select-Object -First 1
        Require ($null -ne $owner) "C# source has no assembly owner: $full"
        $sourceOwners[$full] = $owner.Name
    }
}

$names = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($name in $definitions.Keys) { [void]$names.Add($name) }

foreach ($definition in $definitions.Values | Sort-Object Name) {
    $projectPath = Join-Path $root ($definition.Name + '.csproj')
    Require (Test-Path -LiteralPath $projectPath) "Unity-generated assembly project is missing: $projectPath"
    [xml]$project = Get-Content -LiteralPath $projectPath -Raw

    $actualSources = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($compile in @($project.Project.ItemGroup.Compile)) {
        if ($null -eq $compile -or [string]::IsNullOrWhiteSpace($compile.Include)) { continue }
        $full = Resolve-ProjectPath $root $compile.Include
        if ($sourceOwners.ContainsKey($full)) { [void]$actualSources.Add($full) }
    }
    $expectedSources = @($sourceOwners.Keys | Where-Object { $sourceOwners[$_] -eq $definition.Name })
    foreach ($source in $expectedSources) {
        Require ($actualSources.Contains($source)) "Unity project '$($definition.Name)' omits owned source: $source"
    }
    foreach ($source in $actualSources) {
        Require ($sourceOwners[$source] -eq $definition.Name) "Unity project '$($definition.Name)' includes source owned by '$($sourceOwners[$source])': $source"
    }

    $expectedReferences = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($reference in $definition.References) {
        if ($names.Contains($reference)) { [void]$expectedReferences.Add($reference) }
    }
    $actualReferences = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($reference in @($project.Project.ItemGroup.ProjectReference)) {
        if ($null -eq $reference -or [string]::IsNullOrWhiteSpace($reference.Include)) { continue }
        $name = [System.IO.Path]::GetFileNameWithoutExtension($reference.Include)
        if ($names.Contains($name)) { [void]$actualReferences.Add($name) }
    }
    foreach ($reference in $expectedReferences) {
        Require ($actualReferences.Contains($reference)) "Unity project '$($definition.Name)' is missing asmdef reference '$reference'."
    }
    foreach ($reference in $actualReferences) {
        Require ($expectedReferences.Contains($reference)) "Unity project '$($definition.Name)' contains stale asmdef reference '$reference'."
    }
}

if (-not $SkipBuild) {
    foreach ($definition in $definitions.Values | Sort-Object Name) {
        $projectPath = Join-Path $root ($definition.Name + '.csproj')
        & dotnet build $projectPath --nologo -warnaserror --verbosity minimal
        if ($LASTEXITCODE -ne 0) {
            throw "Unity assembly project '$($definition.Name)' build failed with exit code $LASTEXITCODE."
        }
    }
}

Write-Output "Unity assembly project verification passed for $($definitions.Count) first-party assemblies."
