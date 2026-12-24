# Custom domains

Owners use Property settings → Website → Domain & hosting. Save a hostname and add its TXT record. Check DNS through Cloudflare DNS over HTTPS. Replacing the hostname rotates the token. Results are snapshots and grant no routing permissions.

For each deployment, verify hotel ownership and the property mapping independently. Bind the hostname to Keeper.PublicApi in Azure App Service, follow Azure's exact DNS verification and CNAME or apex instructions, bind a trusted certificate and enforce HTTPS. Configure Public__Domain, the database host mapping, website flags and challenge hostname for this deployment. Never point guest traffic to the staff application.

Set WebsiteHosts__<tenant-guid>__<hotel-guid> in the staff host to the approved bare hostname. After TXT verification KEEPER checks HTTPS with a HEAD request, without following redirects. A successful connection establishes certificate trust only. Test the actual published content and booking flow separately. Withdrawing content or removing the saved domain does not change DNS. Remove DNS aliases before decommissioning hosting.

Acceptance checks cover invalid hosts, token isolation, owner save, persistence through draft edits, preview, publish, withdrawal and restore. No schema migration. Domain setup is stored only in the scoped staff document. Back up that document before downgrading because older writers may discard unknown fields.
