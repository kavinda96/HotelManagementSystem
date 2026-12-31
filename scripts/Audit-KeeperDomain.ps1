# Read-only. No app settings, connection strings, account tokens or private keys.
[CmdletBinding()]
param([string]$AppId)
$ErrorActionPreference='Stop'
function Read-Azure {
    $result = az @args --only-show-errors -o json
    if ($LASTEXITCODE -ne 0) { throw 'Azure read failed. Check subscription and Reader access.' }
    $result | ConvertFrom-Json
}
if (!$AppId) {
    foreach ($sub in (Read-Azure account list --query "[?state=='Enabled'].id")) {
        Read-Azure webapp list --subscription $sub --query '[].{app:name,host:defaultHostName,id:id}' | Format-List
    }
    return
}
if ($AppId -notmatch '^/subscriptions/([a-f0-9-]+)/resourceGroups/([^/]+)/providers/Microsoft.Web/sites/([a-z0-9-]+)$') { throw 'Use a site resource ID from the inventory.' }
$sub=$Matches[1]
$rg=$Matches[2]
$name=$Matches[3]
$site=Read-Azure webapp show --ids $AppId --query '{host:defaultHostName,plan:serverFarmId,ip:inboundIpAddress,https:httpsOnly,state:state,bindings:hostNameSslStates[].{host:name,tls:sslState,thumbprint:thumbprint}}'
$plan=Read-Azure appservice plan show --ids $site.plan --query '{tier:sku.tier,sku:sku.name,region:location}'
$tls=Read-Azure webapp config show --ids $AppId --query '{min:minTlsVersion,scm:scmMinTlsVersion,stack:linuxFxVersion}'
$certs=Read-Azure webapp config ssl list --subscription $sub -g $rg --query '[].{domains:hostNames,expires:expirationDate,thumbprint:thumbprint}'
$dbs=Read-Azure resource list --subscription $sub --resource-type Microsoft.Sql/servers/databases --query '[].{candidate:name,group:resourceGroup}'
$release=Read-Azure webapp log deployment list --subscription $sub -g $rg -n $name --query '[?active].{id:id,status:status,complete:complete}'
$report=[ordered]@{app=$AppId;site=$site;plan=$plan;tls=$tls;certs=$certs;sqlCandidates=$dbs;release=$release}
$file=Join-Path $env:TEMP ("keeper-audit-"+[guid]::NewGuid()+".json")
$report|ConvertTo-Json -Depth 8|Set-Content -Encoding UTF8 $file
Write-Host "Private inventory saved to $file"
$site.host
$plan
$tls
$site.bindings
$certs
$release
if (!$site.ip) { throw 'Use the inbound IP shown by App Service > Custom domains. Do not use outbound IPs.' }
$verify=Read-Azure webapp show --ids $AppId --query customDomainVerificationId
if (!$verify) { throw 'Read verification ID in the Add custom domain dialog.' }
Write-Host 'Private DNS worksheet. Do not share verification IDs. Check against Azure before use.'
@(
    [pscustomobject]@{Name='keeper.lk.';Type='A';Value=$site.ip}
    [pscustomobject]@{Name='www.keeper.lk.';Type='CNAME';Value="$($site.host)."}
    [pscustomobject]@{Name='*.keeper.lk.';Type='CNAME';Value="$($site.host)."}
    [pscustomobject]@{Name='asuid.keeper.lk.';Type='TXT';Value=$verify}
    [pscustomobject]@{Name='asuid.www.keeper.lk.';Type='TXT';Value=$verify}
) | Format-List
