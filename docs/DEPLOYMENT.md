# Deployment plan

Phase 03 has a local-only baseline. No Azure services are provisioned. Use [Windows setup](../README.md) and the [testing strategy](TESTING_STRATEGY.md) for owner verification.

## Proposed first hosted topology

Use isolated development, staging and production environments. Prefer a managed Azure App Service for the PMS and a separate public booking host after Phase 11. Run initial shared storage in Azure SQL Database with private connectivity where supported by the approved budget and threat model. Use managed identities and database grants per host. Store secret references in Key Vault and use Blob Storage only when hotel media and documents require it. Give worker and API identities only their required data operations. Configure HTTPS, custom property-domain verification, scoped storage paths, and short-lived signed links where needed.

Instrument the hosts and worker with OpenTelemetry. Monitor request latency, errors, SQL waits, booking conflicts, job lag, stale inventory and unsettled payment exceptions. Keep identifiers in scoped audit stores where necessary, with redaction and limits in general telemetry. Set service objectives and support ownership before onboarding the pilot.

## Release flow

1. GitHub Actions builds and tests the pinned .NET runtime and publishes versioned artifacts. Review database scripts and advisory results in PRs. Use federated Azure identity for deployments.
2. Deploy to staging from the reviewed artifact. Rehearse migrations against a sanitized copy with compatible app versions. Validate permissions, restore, booking and finance smoke tests, and reconnect to approved sandbox providers.
3. Obtain owner approval before production or paid provisioning. Verify backups, point-in-time restore and an agreed recovery objective. Apply additive changes as a controlled operation using a dedicated migration principal, then deploy compatible hosts and observe health.
4. Roll back the app to the last compatible artifact on failure. For data and migration failures, stop relevant writers, preserve evidence and follow the tested restore or forward-fix plan. Do not roll back a live database by dropping data.
5. Pilot Hotel Blue Sky with scoped staff, configuration and support access. Verify reporting and business timezone, and rehearse booking and financial reconciliation before widening rollout.

LocalDB remains a Windows developer/test option. Hosted tests use disposable SQL Server or Azure SQL resources dedicated to testing, subject to approval. Equipment and network failures must be testable without live guest data.

## Proposed G16–17 operating envelope

Do not bypass the existing LocalDB safety guard to host the app. Build a separately reviewed hosting configuration with mandatory scope, managed identity, private secrets, persistent protected data-protection keys, restricted migration access and separate environments. Start with measured App Service and SQL tiers, capped telemetry retention and budget alerts at 50/80/100 percent of an owner-approved monthly ceiling. Defer always-on replicas and extra services until load or recovery requirements justify their cost.

Proposed targets pending business approval are 99.9% monthly availability, at most 15 minutes lost committed data (RPO) and service recovery within four hours (RTO). Confirm backup retention, region limitations and recovery cost against those targets. Run quarterly isolated restores and a pre-pilot regional outage exercise. Measure actual elapsed time and latest reconciled transaction.

On incident the duty lead freezes affected writes and outbound workers, records the last safe checkpoint and opens the manual arrivals log. Restore SQL, keys, configuration and documents to isolation. Reconcile resource nights, sequences, open balances, provider receipts and manual activity before replaying deduplicated messages. Finance and operations approve reopening. Alert on booking failures, abnormal auth failures, persistent queue age, unbalanced journals and backup failure. A double sale or unexplained posting stops rollout. Rehearse handover and rollback with Blue Sky before first live stay.
