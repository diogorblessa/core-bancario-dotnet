-- Creates the databases, the logins and their users, as the server admin (sa in the compose). The compose runs it on
-- every start (db-init service, through run.sh), and the integration tests run the same file. Idempotent: it creates
-- what is missing, and sets the password again on logins that already exist, so the password follows the environment.
--
-- What each login may do is not here. The permissions belong to database roles that the migrations create, with GRANT
-- and DENY, so the same migrations hold wherever the logins and passwords are other. Here each user only joins its role.
--
-- sqlcmd variables: LedgerDatabase, ReconciliationDatabase and the five passwords below. A password goes inside N'...',
-- so it cannot contain a single quote.

-- The databases. READ_COMMITTED_SNAPSHOT only when creating, as EF Core did when the migrators created them (ADR 0008).
-- Turning it on later waits until no one else is connected.
IF DB_ID(N'$(LedgerDatabase)') IS NULL
BEGIN
    CREATE DATABASE [$(LedgerDatabase)];
    ALTER DATABASE [$(LedgerDatabase)] SET READ_COMMITTED_SNAPSHOT ON;
END;

IF DB_ID(N'$(ReconciliationDatabase)') IS NULL
BEGIN
    CREATE DATABASE [$(ReconciliationDatabase)];
    ALTER DATABASE [$(ReconciliationDatabase)] SET READ_COMMITTED_SNAPSHOT ON;
END;

-- The UTF-8 collation is the one Keycloak's documentation recommends: most of its text columns are varchar.
IF DB_ID(N'keycloak') IS NULL
BEGIN
    CREATE DATABASE [keycloak] COLLATE Latin1_General_100_CI_AS_SC_UTF8;
    ALTER DATABASE [keycloak] SET READ_COMMITTED_SNAPSHOT ON;
END;
GO

-- Two logins per database: the migrator's, with DDL in its own database only, and the application's, with data only.
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'core_banking_migrator')
    CREATE LOGIN [core_banking_migrator] WITH PASSWORD = N'$(CoreBankingMigratorPassword)';
ELSE
    ALTER LOGIN [core_banking_migrator] WITH PASSWORD = N'$(CoreBankingMigratorPassword)';

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'core_banking_api')
    CREATE LOGIN [core_banking_api] WITH PASSWORD = N'$(CoreBankingApiPassword)';
ELSE
    ALTER LOGIN [core_banking_api] WITH PASSWORD = N'$(CoreBankingApiPassword)';

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'reconciliation_migrator')
    CREATE LOGIN [reconciliation_migrator] WITH PASSWORD = N'$(ReconciliationMigratorPassword)';
ELSE
    ALTER LOGIN [reconciliation_migrator] WITH PASSWORD = N'$(ReconciliationMigratorPassword)';

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'reconciliation_service')
    CREATE LOGIN [reconciliation_service] WITH PASSWORD = N'$(ReconciliationServicePassword)';
ELSE
    ALTER LOGIN [reconciliation_service] WITH PASSWORD = N'$(ReconciliationServicePassword)';

-- Keycloak has a single login: it creates and migrates its own tables when it starts.
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'keycloak')
    CREATE LOGIN [keycloak] WITH PASSWORD = N'$(KeycloakPassword)';
ELSE
    ALTER LOGIN [keycloak] WITH PASSWORD = N'$(KeycloakPassword)';
GO

-- The ledger's database, shared by the ledger and the credit modules, each in its own schema. The roles are created
-- here too, so the API can join them before the migrations that grant their permissions run.
USE [$(LedgerDatabase)];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'core_banking_migrator')
    CREATE USER [core_banking_migrator] FOR LOGIN [core_banking_migrator];

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'core_banking_api')
    CREATE USER [core_banking_api] FOR LOGIN [core_banking_api];

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'ledger_writer')
    CREATE ROLE [ledger_writer];

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'credit_writer')
    CREATE ROLE [credit_writer];

ALTER ROLE [db_owner] ADD MEMBER [core_banking_migrator];
ALTER ROLE [ledger_writer] ADD MEMBER [core_banking_api];
ALTER ROLE [credit_writer] ADD MEMBER [core_banking_api];
GO

-- The reconciliation service's own database (ADR 0011).
USE [$(ReconciliationDatabase)];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'reconciliation_migrator')
    CREATE USER [reconciliation_migrator] FOR LOGIN [reconciliation_migrator];

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'reconciliation_service')
    CREATE USER [reconciliation_service] FOR LOGIN [reconciliation_service];

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'reconciliation_writer')
    CREATE ROLE [reconciliation_writer];

ALTER ROLE [db_owner] ADD MEMBER [reconciliation_migrator];
ALTER ROLE [reconciliation_writer] ADD MEMBER [reconciliation_service];
GO

-- Keycloak's own database: the users, the clients and the sessions, away from the banking data.
USE [keycloak];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'keycloak')
    CREATE USER [keycloak] FOR LOGIN [keycloak];

ALTER ROLE [db_owner] ADD MEMBER [keycloak];
GO
