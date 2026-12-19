-- Run once per environment, connected to the EARS database as the Entra SQL admin
-- (Azure Data Studio / SSMS / sqlcmd with "Microsoft Entra – Universal with MFA").
-- Replace ears-dev-app-xxxx with the webAppName output of deploy/main.bicep.
--
-- The app's managed identity gets read/write only. It cannot change tables, security policies or the
-- report-snapshot trigger; schema changes are applied by the deployment pipeline (migrations bundle).
-- Row-level security still applies to it: every connection is stamped with the signed-in user's companies.

CREATE USER [ears-dev-app-xxxx] FROM EXTERNAL PROVIDER;
ALTER ROLE db_datareader ADD MEMBER [ears-dev-app-xxxx];
ALTER ROLE db_datawriter ADD MEMBER [ears-dev-app-xxxx];

-- Issued monthly reports are never changed or removed, not even by the app:
DENY UPDATE, DELETE ON dbo.ReportSnapshots TO [ears-dev-app-xxxx];
-- The audit trail is append-only for the app:
DENY UPDATE, DELETE ON dbo.AuditEvents TO [ears-dev-app-xxxx];
