# Run from the codex/windows-development-setup branch using an authenticated Azure CLI.
[CmdletBinding()]
param([switch]$Deploy)
$ErrorActionPreference = 'Stop'
$subscription = az account show --query id -o tsv
if ($LASTEXITCODE -ne 0 -or !$subscription) { throw 'Sign in with az login first.' }
$group = 'rg-keeper-prod'
$app = 'keeper-pms-kavinda'
function Assert-Exit([string]$step) {
    if ($LASTEXITCODE -ne 0) { throw "$step failed. Check the output above." }
}
function Get-LatestDeployment([switch]$Active) {
    $query = if ($Active) { '[?active] | [0]' } else { '[0]' }
    $row = az webapp log deployment list --subscription $subscription -g $group -n $app --query $query -o json
    Assert-Exit 'Deployment lookup'
    return ($row | ConvertFrom-Json)
}
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $branch = 'codex/windows-development-setup'
    if ((git branch --show-current) -ne $branch) { throw "Switch to $branch first." }
    git fetch origin $branch
    Assert-Exit 'Fetch branch'
    if ((git rev-parse HEAD) -ne (git rev-parse FETCH_HEAD)) { throw 'Update to the remote branch tip first.' }
    $revision = git rev-parse --short HEAD
    Assert-Exit 'Git revision'
    if (git status --porcelain) { throw 'Build from a clean Git checkout.' }
    $site = az webapp show --subscription $subscription -g $group -n $app --query '{domain:defaultHostName,linux:reserved,state:state}' -o json
    Assert-Exit 'Azure lookup'
    $site = $site | ConvertFrom-Json
    if (!$site.linux -or $site.state -ne 'Running' -or $site.domain -notlike 'keeper-pms-kavinda-*.centralindia-01.azurewebsites.net') { throw 'Unexpected deployment target.' }
    $base = "https://$($site.domain)"
    $before = Get-LatestDeployment -Active
    if (!$before.id -or !$before.active -or $before.status -ne 4) { throw 'Check the existing deployment in Azure before continuing.' }
    Write-Host "Current deployment $($before.id) on $base"
    $dir = Join-Path $env:TEMP ("KEEPER-$revision-" + [guid]::NewGuid())
    $publish = Join-Path $dir 'publish'
    $zip = Join-Path $dir "keeper-$revision.zip"
    Push-Location orchid
    try {
        npm.cmd ci
        Assert-Exit 'Frontend install'
        npm.cmd run build
        Assert-Exit 'Frontend build'
    } finally { Pop-Location }
    dotnet publish RazorPagesMovie/RazorPagesMovie.csproj -c Release -o $publish
    Assert-Exit 'Publish'
    $marker = "keeper-release-$revision.txt"
    [IO.File]::WriteAllText((Join-Path $publish "wwwroot/$marker"), $revision)
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $outZip = [IO.Compression.ZipFile]::Open($zip, 'Create')
    try {
        Get-ChildItem -LiteralPath $publish -Recurse -File -Force | ForEach-Object {
            $entry = $_.FullName.Substring($publish.Length + 1).Replace('\','/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($outZip, $_.FullName, $entry)
        }
    } finally { $outZip.Dispose() }
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        $paths = @($archive.Entries.FullName -replace '^\./','')
        if ($paths -match '\\' -or $paths -match '^(App_Data/|appsettings.Development.json$)') { throw 'Unsafe ZIP contents.' }
        foreach ($file in 'RazorPagesMovie.dll','wwwroot/orchid/navigation.js','wwwroot/orchid/navigation.css','wwwroot/js/extension-price.js') {
            if ($paths -cnotcontains $file) { throw "Missing $file" }
        }
    } finally { $archive.Dispose() }
    Write-Host "$zip SHA256 $((Get-FileHash $zip).Hash)"
    if (!$Deploy) { Write-Host 'Build only. Use -Deploy to publish.'; return }
    if ((Get-LatestDeployment -Active).id -ne $before.id) { throw 'Deployment changed during build.' }
    az webapp deploy --subscription $subscription -g $group -n $app --type zip --src-path $zip --async true
    Assert-Exit 'Azure deployment request'
    for ($i=0; $i -lt 60; $i++) {
        Start-Sleep -Seconds 10
        $latest = Get-LatestDeployment
        if ($latest.id -eq $before.id) { continue }
        if ($latest.status -eq 3) { throw "Deployment $($latest.id) failed. Inspect Azure deployment logs." }
        if ($latest.status -ne 4 -or !$latest.active -or !$latest.complete) { continue }
        try {
            foreach ($path in '/health/live','/health/ready','/js/extension-price.js') {
                $code = curl.exe -sS --max-time 12 -o NUL -w '%{http_code}' "$base$path"
                if ($code -ne '200') { throw "$path HTTP $code" }
            }
            $liveRevision = curl.exe -fsS --max-time 12 "$base/$marker"
            if ($LASTEXITCODE -ne 0 -or $liveRevision -ne $revision) { throw 'Waiting for the new version.' }
            Write-Host "Active deployment $($latest.id) verified at $base"
            return
        } catch { Write-Host $_.Exception.Message }
    }
    throw 'Unable to verify release. Check Azure before retrying.'
} finally { Pop-Location }
