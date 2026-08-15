$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot

function Require([bool]$condition, [string]$message) {
    if (-not $condition) { throw $message }
}

$sdk = Get-Content -LiteralPath (Join-Path $root 'global.json') -Raw | ConvertFrom-Json
Require ($sdk.sdk.version -eq '9.0.301') 'The repository SDK must match the compatibility matrix.'
Require ($sdk.sdk.rollForward -eq 'disable') 'The repository SDK must not roll forward implicitly.'

$projectVersion = Get-Content -LiteralPath (Join-Path $root 'ProjectSettings/ProjectVersion.txt') -Raw
Require ($projectVersion -match 'm_EditorVersion: 2022\.3\.62f3c1') 'The Unity Editor version is not pinned.'
Require (Test-Path -LiteralPath (Join-Path $root 'Packages/packages-lock.json')) 'The Unity package lock is missing.'
Require (Test-Path -LiteralPath (Join-Path $root 'Tools/Weave.Headless.Tests/packages.lock.json')) 'The NuGet package lock is missing.'

$submoduleConfigPath = Join-Path $root '.gitmodules'
Require (Test-Path -LiteralPath $submoduleConfigPath) 'The framework submodule configuration is missing.'
$submoduleUrl = & git -C $root config -f $submoduleConfigPath --get 'submodule.Packages/com.weave.platform.url'
Require ($LASTEXITCODE -eq 0 -and $submoduleUrl -eq 'https://github.com/yeyixiang2007/Weave.Platform.git') 'The framework submodule URL is not pinned to the canonical repository.'
$submoduleBranch = & git -C $root config -f $submoduleConfigPath --get 'submodule.Packages/com.weave.platform.branch'
Require ($LASTEXITCODE -eq 0 -and $submoduleBranch -eq 'main') 'The framework development branch is not pinned to main.'
$gitlink = & git -C $root ls-files -s -- 'Packages/com.weave.platform'
Require ($LASTEXITCODE -eq 0 -and $gitlink -match '^160000\s+([0-9a-f]{40})\s+0\s+') 'The framework path is not recorded as a gitlink.'
$expectedFrameworkCommit = $Matches[1]
$actualFrameworkCommit = & git -C (Join-Path $root 'Packages/com.weave.platform') rev-parse HEAD
Require ($LASTEXITCODE -eq 0 -and $actualFrameworkCommit -eq $expectedFrameworkCommit) 'The checked-out framework commit does not match the game repository gitlink.'

$attributes = Get-Content -LiteralPath (Join-Path $root '.gitattributes') -Raw
foreach ($pattern in @('*.png filter=lfs', '*.wav filter=lfs', '*.ttf filter=lfs', '*.psd filter=lfs', '*.fbx filter=lfs', '*.mp4 filter=lfs')) {
    Require ($attributes.Contains($pattern)) "Git LFS rule is missing: $pattern"
}

foreach ($governanceAsset in @(
    'Docs/Governance/Compatibility-Matrix.md',
    'Docs/Governance/Templates/Architecture-Decision.md',
    'Docs/Governance/Templates/Contract-Decision.md',
    'Docs/Governance/Templates/Risk-Entry.md')) {
    Require (Test-Path -LiteralPath (Join-Path $root $governanceAsset)) "Governance asset is missing: $governanceAsset"
}

$contractTemplate = Get-Content -LiteralPath (Join-Path $root 'Docs/Governance/Templates/Contract-Decision.md') -Raw
foreach ($heading in @('Problem', 'Consumers', 'Classification', 'State Owner', 'Determinism', 'Engine Boundary', 'Public Contract', 'Default Implementation', 'Alternatives', 'Persistence', 'Lifecycle', 'Concurrency', 'Capacity', 'Testing', 'Non-goals', 'Extraction Gate', 'Status')) {
    Require ($contractTemplate.Contains("## $heading")) "Contract decision field is missing: $heading"
}

$packageManifest = Get-Content -LiteralPath (Join-Path $root 'Packages/com.weave.platform/package.json') -Raw | ConvertFrom-Json
Require ($packageManifest.unity -eq '2022.3') 'The package Unity baseline does not match the compatibility matrix.'
Require ($packageManifest.version -eq '0.1.0-preview.2') 'The framework package version does not match the verified game baseline.'

$assemblyNames = @{}
$assemblyDefinitions = Get-ChildItem -LiteralPath (Join-Path $root 'Packages/com.weave.platform') -Filter '*.asmdef' -Recurse
foreach ($assemblyDefinition in $assemblyDefinitions) {
    $document = Get-Content -LiteralPath $assemblyDefinition.FullName -Raw | ConvertFrom-Json
    Require (-not [string]::IsNullOrWhiteSpace($document.name)) "Assembly name is missing: $($assemblyDefinition.FullName)"
    Require (-not $assemblyNames.ContainsKey($document.name)) "Assembly name is duplicated: $($document.name)"
    $assemblyNames.Add($document.name, $assemblyDefinition.FullName)
}

$pureAssemblies = @('Weave.Kernel', 'Weave.Contracts', 'Weave.Messaging', 'Weave.Application', 'Weave.Simulation')
foreach ($assemblyName in $pureAssemblies) {
    Require ($assemblyNames.ContainsKey($assemblyName)) "Pure C# assembly is missing: $assemblyName"
    $document = Get-Content -LiteralPath $assemblyNames[$assemblyName] -Raw | ConvertFrom-Json
    Require ($document.noEngineReferences -eq $true) "Pure C# assembly must disable engine references: $assemblyName"
    foreach ($reference in @($document.references)) {
        Require ($reference -notmatch '^(Unity|VContainer|Cysharp)') "Pure C# assembly has an engine or vendor reference: $assemblyName -> $reference"
    }
}

$inventoryPath = Join-Path $root 'Docs/Governance/Third-Party-Inventory.json'
$inventory = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
foreach ($artifact in $inventory.artifacts) {
    $artifactPath = Join-Path $root $artifact.path
    Require (Test-Path -LiteralPath $artifactPath) "Third-party artifact is missing: $($artifact.path)"
    $actual = (Get-FileHash -LiteralPath $artifactPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Require ($actual -eq $artifact.sha256) "Third-party artifact hash changed: $($artifact.path)"
}

Write-Output 'Repository baseline verification passed.'
