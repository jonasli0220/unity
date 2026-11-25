param()

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$script:Assertions = 0

function Import-TestFunctions {
    param([string]$Path, [string[]]$Names)

    $tokens = $null
    $errors = $null
    $ast = [System.Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) { throw "Parse failed: $Path" }
    $functions = @($ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] }, $false))
    foreach ($name in $Names) {
        $definition = @($functions | Where-Object { $_.Name -eq $name })
        if ($definition.Count -ne 1) { throw "Cannot find function: $name" }
        Set-Item -Path "Function:script:$name" -Value ([scriptblock]::Create($definition[0].Body.Extent.Text.TrimStart('{').TrimEnd('}')))
    }
}

function Assert-Equal {
    param($Actual, $Expected, [string]$Name)
    if ($Actual -cne $Expected) { throw "FAIL $Name : expected [$Expected], got [$Actual]" }
    $script:Assertions += 1
    Write-Host "PASS $Name"
}

Import-TestFunctions (Join-Path $root 'QuickReleaseMerge.ps1') @(
    'Get-PropertyValue', 'Get-StringListProperty', 'Get-TargetNodeFilters', 'Test-TicketTargetNode',
    'Get-TicketEndpoint', 'Test-LocalTicketEndpoint', 'Test-LocalTicketServiceHealth'
)

$legacy = [pscustomobject]@{ ticketEndpoint = 'http://127.0.0.1:18765/api/my-open-workitems' }
Assert-Equal (Get-TicketEndpoint $legacy) 'http://127.0.0.1:18766/api/my-open-workitems' 'legacy endpoint migrates'
Assert-Equal $legacy.ticketEndpoint 'http://127.0.0.1:18765/api/my-open-workitems' 'original config is preserved'
Assert-Equal (Get-TicketEndpoint ([pscustomobject]@{ endpoint = 'http://localhost:18765/api/my-open-workitems?x=1' })) 'http://localhost:18766/api/my-open-workitems?x=1' 'localhost and query migrate'
Assert-Equal (Get-TicketEndpoint ([pscustomobject]@{ ticketEndpoint = 'https://tickets.example.test/api/my-open-workitems' })) 'https://tickets.example.test/api/my-open-workitems' 'remote endpoint is preserved'
Assert-Equal (Get-TicketEndpoint ([pscustomobject]@{ ticketEndpoint = 'http://127.0.0.1:18765/custom' })) 'http://127.0.0.1:18765/custom' 'custom path is preserved'
Assert-Equal (Get-TicketEndpoint ([pscustomobject]@{ ticketEndpoint = '' })) '' 'empty endpoint is preserved'
Assert-Equal (Test-LocalTicketEndpoint (Get-TicketEndpoint $legacy)) $true 'migrated endpoint starts own service'
Assert-Equal (Test-LocalTicketEndpoint $legacy.ticketEndpoint) $false 'picker port is not managed'

function Invoke-RestMethod {
    param($Method, $Uri, $TimeoutSec)
    $script:LastHealthUri = $Uri
    return $script:MockHealth
}

$healthFunctions = @(
    @{ Path = 'QuickReleaseMerge.ps1'; Name = 'Test-LocalTicketServiceHealth' },
    @{ Path = 'InstallContextMenu.ps1'; Name = 'Test-TicketServiceHealth' },
    @{ Path = 'SetupLocalMeegoKey.ps1'; Name = 'Test-TicketServiceHealth' }
)
foreach ($entry in $healthFunctions) {
    Import-TestFunctions (Join-Path $root $entry.Path) @($entry.Name)
    $script:MockHealth = [pscustomobject]@{ ok = $true }
    Assert-Equal (& $entry.Name) $false "$($entry.Path) rejects generic health"
    $script:MockHealth = [pscustomobject]@{ ok = $true; service = 'SvnFeishuCommitPicker' }
    Assert-Equal (& $entry.Name) $false "$($entry.Path) rejects other service"
    $script:MockHealth = [pscustomobject]@{ ok = $true; service = 'QuickReleaseMerge' }
    Assert-Equal (& $entry.Name) $true "$($entry.Path) accepts own service"
    Assert-Equal $script:LastHealthUri 'http://127.0.0.1:18766/health' "$($entry.Path) uses dedicated port"
}

$nodes = @(Get-TargetNodeFilters ([pscustomobject]@{}))
$ticket = [pscustomobject]@{ id = '7132342154'; status = 'hsmnobu25'; node = "$($nodes[3]), merge" }
Assert-Equal (Test-TicketTargetNode $ticket $nodes) $true 'release node matches regardless of new state key'

Write-Host "All $script:Assertions assertions passed."
