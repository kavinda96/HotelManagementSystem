# First production owner (Phase 17)

This Windows console application is separate from the staff host. Never publish it with the site. No migration, development seeding, public registration route, email delivery or startup bypass is involved. Use the tested branch revision. Do not use the LocalDB owner script on Azure.

## Before running

- Confirm a restorable database backup, approved operator and verified mailbox ownership. The operator must be the intended owner or enrol together in person. This flow does not send mail or mark the mailbox verified.
- Use a private Windows terminal with .NET 10 Desktop Runtime and SDK without transcription, screen sharing, recording, redirected streams or clipboard synchronisation. Use an encrypted password manager. Set the phone clock to automatic. Have a separate encrypted place ready for recovery codes.
- Use the Azure SQL administrative identity with access to the configured server and database. Never grant the web app administrator rights. Sign in to Azure CLI and ensure the default credential chain has the intended account. Check the displayed database and both codes against the property register.
- From the repository root run `dotnet run --project tools/KeeperOwner -- TENANTCODE HOTELCODE`. Substitute the two existing codes. The tool pins the pilot server and database. Codes are not credentials.

## Enrol

Enter the owner email twice and confirm the target. Enter a unique password twice (16+ characters with uppercase, lowercase, number and symbol). Weak or mismatched passwords prompt again. In Microsoft Authenticator choose + → Other account, then scan the private KEEPER window. The QR contains the secret. Never save it. Select I scanned it and enter a fresh six-digit code at the console. The utility allows three attempts on that key, including format errors. Cancel or exhaustion requires discarding that new entry and restarting with a fresh QR. A database error stops setup. Check membership before retrying. No one should request the key or code in chat.

The utility creates an Identity user and verifies the authenticator before committing membership, scoped claims, control, audit and recovery codes in one serializable transaction. It refuses a previously staffed property. The terminal shows ten single-use recovery codes once after commit. Store them separately from the phone, press Enter and close the entire terminal to discard scrollback.

## Verification and recovery

Run as the database operator, replacing the codes for the target.

```sql
SELECT h.Code, m.IsActive, u.TwoFactorEnabled,
    (SELECT COUNT(*) FROM dbo.HotelMemberships x WHERE x.UserId=u.Id AND x.IsActive=1) AS ActiveHotels,
    (SELECT COUNT(*) FROM dbo.StaffControl c WHERE c.HotelId=h.Id AND c.TenantId=t.Id) AS ControlRows
FROM dbo.Hotels h JOIN dbo.Tenants t ON t.Id=h.TenantId
JOIN dbo.HotelMemberships m ON m.HotelId=h.Id AND m.TenantId=t.Id
JOIN dbo.AspNetUsers u ON u.Id=m.UserId
JOIN dbo.AspNetUserClaims a ON a.UserId=u.Id AND a.ClaimType='hotel:owner'
  AND a.ClaimValue=LOWER(CONVERT(nvarchar(36),h.Id))
WHERE h.Code='HOTELCODE' AND t.Code='TENANTCODE';
```

Expect one row and four ones. Verify a password-only login cannot complete, then verify owner access to the correct property with a fresh code after staff deployment. Keep workers and mail off during rehearsal.

If enrolment stops, check for committed membership before retrying. A disconnect during commit has an ambiguous outcome. If committed, retain the phone entry, do not rerun and regenerate missing codes through authenticated recovery management after sign-in. If no membership, users or control records were committed, discard the unused phone entry before retrying. For inconsistent state or a lost authenticator without recovery codes halt cutover and use supervised recovery. Never toggle MFA in SQL, remove audit records or reuse another property's owner.
