# Security setup

## Immediate response to previously committed SMTP credentials

- Treat all previously committed SMTP passwords as compromised if they were real. Revoke or rotate them with the email provider before deploying.
- Restrict repository visibility if appropriate. Private visibility does not revoke exposed credentials or remove existing clones or forks.
- Review provider access logs and discuss Git history cleanup separately with repository collaborators. Do not rewrite shared history without coordination.

## Runtime configuration

Passwords are intentionally empty in tracked appsettings.json. Supply newly rotated credentials using deployment secrets or environment variables. ASP.NET Core maps double underscores to configuration section separators.

- `EmailSettings__Default__SenderPassword`
- `EmailSettings__HotelSpecific__<hotel name>__SenderPassword` (replace the placeholder with the exact HOTELNAME value; configure via the hosting environment's secret settings, including spaces if supported).
- `ConnectionStrings__RazorPagesMovieContext` for deployment-specific database connection strings.

For local development, use .NET user secrets (`dotnet user-secrets init` in the RazorPagesMovie project, then `dotnet user-secrets set` with the relevant colon-separated configuration key) or another local secret store. Never commit actual credentials, including in development settings.

## Deployment checklist

- Verify each hotel's mail configuration with its newly rotated credential and test sending an email in a controlled environment.
- Confirm SQL Server connectivity.
- Review user registration authorization, password policies, and reservation/billing integrity in subsequent changes.
- Do not merge or deploy until configuration and smoke tests have been completed.
