# Run in Windows Developer PowerShell. Uses only disposable LocalDB test databases.
$ErrorActionPreference = 'Stop'
function Invoke-KeeperCheck {
    param([string]$Executable)
    & $Executable @args
    if ($LASTEXITCODE -ne 0) { throw "$Executable failed with exit code $LASTEXITCODE." }
}
$oldSql = $env:HOTEL_TEST_SQLSERVER
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $env:HOTEL_TEST_SQLSERVER = 'Server=(localdb)\MSSQLLocalDB;Integrated Security=True'
    Invoke-KeeperCheck SqlLocalDB.exe start MSSQLLocalDB
    Invoke-KeeperCheck npm.cmd --prefix orchid ci
    Invoke-KeeperCheck npm.cmd --prefix orchid run build
    Invoke-KeeperCheck dotnet build RazorPagesMovie.sln
    $results = Join-Path $env:TEMP ("keeper-stability-" + [guid]::NewGuid())
    Invoke-KeeperCheck dotnet test tests/HotelManagementSystem.Tests --results-directory $results --logger 'trx;LogFileName=run.trx'
    [xml]$report = Get-Content (Join-Path $results 'run.trx') -Raw
    $counts = $report.TestRun.ResultSummary.Counters
    if ([int]$counts.total -lt 317 -or [int]$counts.total -ne [int]$counts.passed) {
        throw "Missing, skipped or failed tests. Review $results."
    }
    Invoke-KeeperCheck dotnet run --project tests/FinanceChecks
    Invoke-KeeperCheck dotnet run --project tools/AuditArchive '--' self-test
    Invoke-KeeperCheck npm.cmd --prefix tests/browser ci
    Push-Location tests/browser
    try { Invoke-KeeperCheck npx.cmd playwright install chromium }
    finally { Pop-Location }
    Invoke-KeeperCheck node --test tests/browser/voucher-parser.mjs
    Invoke-KeeperCheck node --test tests/browser/scoped-ui.test.mjs
    foreach ($file in Get-ChildItem tests/browser/*.cjs) {
        Invoke-KeeperCheck node $file.FullName
    }
    Invoke-KeeperCheck node tests/browser/quick-external-total.cjs --scheduled-move
    Invoke-KeeperCheck node tests/browser/run-localdb.mjs
    Invoke-KeeperCheck node tests/browser/run-localdb.mjs --scoped
    Invoke-KeeperCheck node tests/browser/run-localdb.mjs --workload
    Write-Host "Stability checks passed. Test report in $results"
} finally {
    $env:HOTEL_TEST_SQLSERVER = $oldSql
    Pop-Location
}
