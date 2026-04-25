$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$catalogPath = Join-Path $root "tools_catalog.json"
$appPath = Join-Path $root "addin\App.cs"
$commandsPath = Join-Path $root "addin\Commands"

Write-Host "Auditando MCP Revit AI..." -ForegroundColor Cyan

$catalog = Get-Content $catalogPath -Raw | ConvertFrom-Json
$catalogTools = @($catalog.tools)
$catalogNames = $catalogTools.name | Sort-Object -Unique
$serverOnlyTools = @("launch_revit")
$nonTransactionalTools = @("new_project", "open_project", "save_project")

$commandFiles = Get-ChildItem $commandsPath -Filter *.cs | Where-Object { $_.Name -notin @("ElementSummaryBuilder.cs") }
$commandMap = @{}

foreach ($file in $commandFiles) {
    $content = Get-Content $file.FullName -Raw
    $classMatch = [regex]::Match($content, 'public sealed class\s+([A-Za-z0-9_]+)')
    $nameMatch = [regex]::Match($content, 'public string Name => "([^"]+)"')
    if (-not $classMatch.Success -or -not $nameMatch.Success) { continue }

    $commandMap[$classMatch.Groups[1].Value] = [pscustomobject]@{
        ClassName = $classMatch.Groups[1].Value
        ToolName = $nameMatch.Groups[1].Value
        Path = $file.FullName
        Content = $content
    }
}

$appContent = Get-Content $appPath -Raw
$registeredClasses = [regex]::Matches($appContent, 'registry\.Register\(new\s+([A-Za-z0-9_]+)\(\)\);') |
    ForEach-Object { $_.Groups[1].Value }
$registeredTools = foreach ($className in $registeredClasses) {
    if ($commandMap.ContainsKey($className)) { $commandMap[$className].ToolName }
}

$implementedTools = $commandMap.Values.ToolName | Sort-Object -Unique
$registeredTools = $registeredTools | Sort-Object -Unique

$missingImplementation = $catalogNames | Where-Object { $_ -notin $implementedTools -and $_ -notin $serverOnlyTools }
$missingFromCatalog = $implementedTools | Where-Object { $_ -notin $catalogNames }
$unregisteredTools = $catalogNames | Where-Object { $_ -notin $registeredTools -and $_ -notin $serverOnlyTools }

$transactionIssues = @()
foreach ($tool in $catalogTools) {
    if ($tool.name -in $serverOnlyTools) { continue }
    $command = $commandMap.Values | Where-Object ToolName -eq $tool.name | Select-Object -First 1
    if (-not $command) { continue }

    $hasTransaction = $command.Content -match 'Transaction\s*\('
    if (($tool.risk -eq 'medium' -or $tool.risk -eq 'high') -and
        -not $hasTransaction -and
        $tool.name -notin $nonTransactionalTools) {
        $transactionIssues += "La tool '$($tool.name)' es risk=$($tool.risk) pero no contiene Transaction()."
    }
    if ($tool.risk -eq 'low' -and $hasTransaction) {
        $transactionIssues += "La tool '$($tool.name)' es risk=low y aun así contiene Transaction()."
    }
}

Write-Host "Catalog tools: $($catalogNames.Count)" -ForegroundColor DarkGray
Write-Host "Implemented tools: $($implementedTools.Count)" -ForegroundColor DarkGray
Write-Host "Registered tools: $($registeredTools.Count)" -ForegroundColor DarkGray

if ($missingImplementation.Count -gt 0) {
    Write-Host "`nFaltan implementaciones para:" -ForegroundColor Red
    $missingImplementation | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
}

if ($missingFromCatalog.Count -gt 0) {
    Write-Host "`nHay comandos implementados que no están en el catálogo:" -ForegroundColor Red
    $missingFromCatalog | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
}

if ($unregisteredTools.Count -gt 0) {
    Write-Host "`nHay tools del catálogo no registradas en App.cs:" -ForegroundColor Red
    $unregisteredTools | ForEach-Object { Write-Host " - $_" -ForegroundColor Red }
}

if ($transactionIssues.Count -gt 0) {
    Write-Host "`nProblemas de consistencia risk/Transaction:" -ForegroundColor Yellow
    $transactionIssues | ForEach-Object { Write-Host " - $_" -ForegroundColor Yellow }
}

if ($missingImplementation.Count -eq 0 -and
    $missingFromCatalog.Count -eq 0 -and
    $unregisteredTools.Count -eq 0 -and
    $transactionIssues.Count -eq 0) {
    Write-Host "`nAuditoría MCP OK." -ForegroundColor Green
    exit 0
}

throw "La auditoría MCP encontró inconsistencias."
