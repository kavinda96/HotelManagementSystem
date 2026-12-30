# KEEPER staff domains · change and recovery guide

This is a review branch. Nothing in this guide authorizes a production release. Keep the current independent Azure URL and the existing MyMail records. Do not repoint DNS before the app and binding plan is reviewed.

## Evidence and boundaries

The previous release was 2ce032e. Check again before cutover. The staff app uses a managed identity with one configured Azure SQL database and scoped EF data, active membership and hotel-bound grants. Hotels.Code is unique inside a tenant only. Startup rejects multiple active memberships per user. Keep this constraint. Phase 10 administration is property scoped. The offline owner workflow is for initial provisioning. A hotel owner must never be able to claim another property's URL. Phase 11 Keeper.PublicApi uses its own restricted booking contract and rate limits. Phase 12 guest domains do not become staff origins. Leave api, booking and all other reserved labels unavailable. Never proxy public requests to staff Identity.

The Windows workflow runs for selected branches and manually. It does not deploy these changes. Publish-Keeper.ps1 is pinned to the development setup branch and prior Azure target. Do not bypass it or deploy this PR. Review the target separately against the inventory after merge.

## Inventory before any changes

1. On the signed-in Windows PC run az account show. If needed run az login and choose the subscription. From this review branch run the commands below. Use the exact ID of the site matching the known working application, never an approximate name.

~~~powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Audit-KeeperDomain.ps1
$siteId = Read-Host 'Paste the complete matching app resource ID'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Audit-KeeperDomain.ps1 -AppId $siteId
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\Test-KeeperDomain.ps1
~~~

2. Keep the generated JSON outside Git in private storage. It includes app, plan, SQL candidates, current deployment, bindings, TLS and certificate metadata. Do not share the private worksheet. In Azure Portal → App Services → matching app → Settings → Environment variables privately compare Production__SqlServer and Production__Database to SQL databases in inventory. Check AllowedHosts is the independent verified default host. Never export the full settings. Confirm the managed identity, active deployment, backup ZIP hash and availability of a tested point-in-time restore. Check capacity and CPU before adding hotels. Existing B1 is a single-plan starting point, not a high availability guarantee.
3. In LK Domain Registry → My Domains → keeper.lk → DNS records take a private snapshot of every record including DKIM selectors, TTLs and priorities. Compare the delegation and SOA. Google Public DNS observed pns101 through pns104.cloudns.net, SOA primary pns101.cloudns.net, serial 2026122913. Apex MX priority 0 mail.mymailportal.lk., SPF v=spf1 mx ~all, mail CNAME mail.mymailportal.lk., DMARC present. No apex A, AAAA, CNAME or CAA. www, bluesky, ritas, asuid, asuid.www, _acme-challenge and two random hosts were absent. Recheck before editing. These observations are not a zone export. No evidence of reserved.domains.lk in the responses.
4. Confirm control via the zone operator or add a harmless unique TXT at keeper-zone-check with a random non-secret value, verify using Resolve-DnsName keeper-zone-check.keeper.lk -Type TXT -Server pns101.cloudns.net and the other three servers, then remove only that test TXT. Stop if the panel and public zone disagree. ClouDNS nameservers do not prove direct API access. Ask LK support whether this exact MyMail account permits wildcard CNAME, automatic DNS-01 via scoped API or a persistent _acme-challenge CNAME. Never share keys.

## DNS and App Service

[Microsoft custom domains](https://learn.microsoft.com/azure/app-service/app-service-web-tutorial-custom-domain) documents wildcard CNAME and asuid. Basic B1 supports custom hostname mapping and SNI. Verify actual SKU in the inventory. In App Service → Custom domains → Add custom domain → All other domain services enter each domain. Compare every private worksheet value with the portal. Use the app inbound IP, never an outbound address or an IP inferred from a regional alias.

|LK absolute owner|Relative field if .keeper.lk is appended|Type|Value from verified worksheet|Action and TTL in seconds|Purpose|
|---|---|---|---|---|---|
|asuid.keeper.lk.|asuid|TXT|App verification ID|Add once 3600|Apex and wildcard ownership|
|asuid.www.keeper.lk.|asuid.www|TXT|App verification ID|Add 3600|www ownership|
|keeper.lk.|blank or @ per UI|A|App inbound IPv4|Add 3600|Landing page|
|www.keeper.lk.|www|CNAME|Exact default host|Add 3600|Redirect after TLS|
|*.keeper.lk.|*|CNAME|Exact default host|Add 3600 only after wildcard approval|Hotel routing|

Use provider default TTL if fixed. Where the UI displays absolute names, use the left column and a terminal dot on CNAME targets if the editor accepts DNS presentation format. Where the UI appends the suffix, use the relative column. Check the saved preview for a doubled suffix. Exact input syntax is pending panel confirmation. Never append dots to IP or TXT data. If parking CNAMEs reappear, replace only verified web parking entries. Do not delete mail or unrelated TXT records. Do not publish AAAA without an assigned address. Existing explicit records including mail take precedence over wildcard. Wildcard DNS may route unused names to the app, which must reject them. Keep asuid records through the resource lifetime.

Start with TXT only. Confirm all authoritative servers and two recursive resolvers. Prevalidate and add each binding where Azure allows it. Azure may require live CNAME validation or a public mapping for managed issuance. Arrange a maintenance window or preissue DNS-01 certificates before switching traffic. Never leave an unbound alias. Use Validate then Add, then Add binding → SNI SSL. Keep the independent staff URL working throughout. Do not promote new addresses until all checks pass.

## HTTPS, cost and renewals

[Certificate requirements](https://learn.microsoft.com/azure/app-service/configure-ssl-certificate) and [binding guide](https://learn.microsoft.com/azure/app-service/configure-ssl-bindings). Free managed certificates renew automatically on eligible mapped individual names. They exclude wildcards. Keep public validation available, direct CNAMEs and required CAA authorization. Do not mix a wildcard certificate and conflicting bindings on the same host. An apex requires its own certificate or explicit SAN.

- Initial fallback if wildcard or automation unavailable: replace the star row with one CNAME for each verified hotel and add asuid.<slug> TXT, matching exact Azure hostname and free managed SNI certificate per hotel. Use managed certs for apex and www too. At 5–10 hotels this is manageable. Each onboarding needs DNS and Azure work. Incremental USD 0/month, 0/year assuming current DNS entitlements and existing plan capacity.
- Preferred dynamic path: use a wildcard binding with a [Let's Encrypt DNS-01](https://letsencrypt.org/docs/challenge-types/) certificate and separate managed apex. Use a dedicated existing trusted automation runner only after confirming access to [ClouDNS API](https://www.cloudns.net/wiki/article/41/) or delegated challenge zone. Check the ACME client follows CNAME delegation. Use a restricted challenge credential, staging rehearsal, daily renewal check, protected private key, upload renewed PFX and rebind all covered names via least-privilege Azure identity. Verify live thumbprints before deleting old certificates. Retain previous valid cert for rollback. Certificate cost USD 0. Incremental USD 0/month, 0/year only if runner and API are already included. No runner, challenge alias or paid resource is provisioned. No recurring manual wildcard renewals.
- Cloudflare Free DNS costs USD 0/month, 0/year for the free plan. DNS-only still needs origin TLS. Requires approved nameserver change, complete zone migration, DNSSEC coordination and MyMail testing. Proxying would also require separate origin validation and trusted proxy review. Alternative low-cost route is challenge-only CNAME delegation to an existing managed API zone, retaining LK authority. Obtain a quote before paid DNS, runner, vault or wildcard services. Existing hosting, registration and mail fees continue.

Set App Service → Configuration → General settings → HTTPS Only on and minimum inbound TLS and SCM TLS at least 1.2 after verifying impact. Azure must redirect HTTP before the app's fail-closed HTTPS check. Trust only the existing verified proxy hop, never X-Forwarded-Host. Check App Service forwarding in staging and avoid automatic broad trust. Verify www has its own working TLS before 301. Run Test-KeeperDomain.ps1 daily from existing monitoring and route warnings to operations. Check renewal at 30, 14 and 7 days. No scheduled alert exists yet. Enable Production__DomainsHsts only after stable TLS, leaving preload and includeSubDomains off.

## Schema, onboarding and access

Review scripts/database/staff-domains.sql in a restored staging database first. This is a one-time additive operator script with GO boundaries, separate from EF migrations. It creates two new tables, one filtered index, an operator role and two procedures. It neither seeds nor changes hotel rows. Check the composite Hotels key, existing objects, app grants and restore point. Run with stop-on-error. Grant the verified staff managed identity SELECT on dbo.KeeperStaffDomains only for this feature. No execute or direct DML to staff. Restrict KeeperDomainOperator to named trusted platform operators with individual sign-ins. An operator can manage all staff hostnames. Do not grant this role to property managers. Audit inherited SQL permissions before use.

Use a private SQL session against the verified application DB. Match hotel and tenant IDs to owner provisioning records and independently verify ownership. Do not copy query output to tickets.

~~~sql
SELECT t.Id TenantId,t.Code TenantCode,h.Id HotelId,h.Code HotelCode,h.Name
FROM dbo.Hotels h JOIN dbo.Tenants t ON t.Id=h.TenantId ORDER BY t.Code,h.Code;
~~~

If a name is missing or ambiguous, stop. Never create a second hotel as a routing fix. After existing offline owner provisioning, pass the two verified UUIDs as SQL parameters. Preview without @Requested for a suggestion or set it manually. A suggestion is advisory. The unique key makes a concurrent duplicate fail. A previously retired address cannot be assigned again.

~~~sql
EXEC dbo.PreviewKeeperStaffDomain @Tenant=@verifiedTenant, @Hotel=@verifiedHotel, @Requested=@requestedLabel;
-- Only after the operator checks the suggested URL, identity and DNS/TLS readiness
EXEC dbo.SetKeeperStaffDomain @Tenant=@verifiedTenant, @Hotel=@verifiedHotel,
 @Slug=@confirmedLabel, @Active=1, @Reason=@changeRecord, @ExpectedSlug=@previousLabel;
~~~

For initial mapping use NULL previous label. For suspension use the current slug for both and Active=0. For rename pass the current slug as previous label. The old slug is retired permanently. Verify a new DNS name and certificate before renaming. With working wildcard infrastructure this needs no redeploy. The online hotel-owner UI is deliberately not a global SaaS administration interface. A future separate platform authorization policy must precede exposing the operator workflow there.

After schema and deployment review, retain the one independent AllowedHosts setting. In App Service → Settings → Environment variables add Production__StaffDomains=true only on the reviewed hosted version. No configuration change is needed locally. Keep the original host until acceptance. Enabling changes authentication and session cookie names and requires fresh sign-in. Coordinate a quiet period. The middleware only accepts the configured legacy host, exact product hosts or one validated ASCII hotel label. It looks up an active address on each request without shared tenant caching. Identity tickets are host-bound. The existing one-active-membership policy and both tenant and hotel keys apply to login, authenticated pages, reset and invitations. The legacy host supports existing memberships but blocks suspended mappings. Session revocation for a permanent access ban still requires disabling membership and revoking existing sessions. Domain suspension is a staff access switch, not a stop for accounting workers, public bookings or outbound mail.

Use local redirects and validated request hosts. Keep disabled Identity routes disabled. Review any future absolute mail links against the active server address. No shared cookie domain, forwarded host trust or new CORS origins. Treat hostnames as routing input, never authorization. Existing EF scope, membership checks, audit and property-specific worker scopes remain necessary. No subdomain values are taken from a query parameter or custom tenant header.

## Acceptance and recovery

1. Inspect the App Service log stream, SQL availability and worker heartbeats. During discovery the previously supplied default hostname served the release marker and liveness, with one readiness 503 followed by three 200 responses. Readiness has a four-second database timeout and checks configured sweep freshness. Investigate recurring failures before cutover.
2. Verify apex 200, www 301 to the fixed HTTPS apex, HTTP upgrade, no loops, valid TLS, unknown/reserved/retired/suspended staff addresses 404. Test with two disposable staging accounts including MFA, wrong-host login, copied cookies, reset and invitation codes, Host/X-Forwarded-Host, denied direct IDs and writes across rooms, guests, reservations, payments, billing, invoices, reports, documents, settings and staff. Confirm no wrong branding. Exercise Phase 11 on its existing separate host, localhost and background jobs. Do not use live hotel data.
3. Compare before/after mail DNS and authorized send/receive tests. Preserve mail, MX, SPF, DKIM and DMARC. Confirm actual support/info mailboxes separately. Reserve notify for a later independently authenticated sender. Keep a single SPF record per owner, separate provider DKIM selectors and aligned DMARC. Do not add sender authorizations until service selection.
4. To back out, keep active hostname bindings and TLS until their DNS entries have been removed or restored and old TTLs expire. Restore web records only from the verified snapshot. Retain ownership TXT safeguards. Leave MyMail and delegation alone. Preserve HTTPS for cached HSTS clients. Remove unused bindings only after propagation. Before disabling domain routing, revoke memberships for any suspended property to prevent legacy bypass. Restore the saved app settings, previous verified application ZIP and independent URL. Leave additive tables and audit history in place. Never restore over live financial data. Recheck readiness, staff access, bookings and mail. Use a separate point-in-time copy for reconciliation under approved recovery procedures.
