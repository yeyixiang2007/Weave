$ErrorActionPreference = 'Stop'

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$includedExtensions = @('.asmdef', '.cs', '.json', '.md', '.ps1', '.yaml', '.yml')
$excludedRoots = @(
    '.git',
    '.weave-mermaid-render',
    'Docs/Architecture',
    'Assets/ShipWar/Docs',
    'Packages/com.weave.platform',
    'Library',
    'Logs',
    'Temp'
)
$forbiddenPatterns = @(
    '(?i)\b(?:phase|step|task|goal)[-_ ]?\d+\b',
    '(?i)\bP\d+\b',
    '(?:阶段|任务|步骤|批次)[一二三四五六七八九十\d]+'
)

$violations = Get-ChildItem -Path $repositoryRoot -Recurse -File |
    Where-Object {
        $relativePath = $_.FullName.Substring($repositoryRoot.Length).TrimStart([char[]]@('\', '/')).Replace('\', '/')
        $includedExtensions -contains $_.Extension -and
        -not ($excludedRoots | Where-Object {
            $relativePath.Equals($_, [System.StringComparison]::OrdinalIgnoreCase) -or
            $relativePath.StartsWith("$_/", [System.StringComparison]::OrdinalIgnoreCase)
        })
    } |
    Select-String -Pattern $forbiddenPatterns

if ($violations)
{
    $violations | ForEach-Object {
        Write-Error "$($_.Path):$($_.LineNumber): plan-derived numbering is not allowed"
    }

    exit 1
}

Write-Output 'Implementation naming verification passed.'
