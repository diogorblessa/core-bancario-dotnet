#!/bin/bash
# Entry point of the init image (db/Dockerfile): runs init.sql once against the server and exits with sqlcmd's code.
# Everything comes from the environment, and set -u stops at the first variable that is missing. -b ends with an error
# code at the first failing batch; -C trusts the server's self-signed certificate.
set -eu

exec /opt/mssql-tools18/bin/sqlcmd \
    -S "$DB_SERVER" -U "$DB_ADMIN_USER" -P "$DB_ADMIN_PASSWORD" -C -b \
    -i /db-init/init.sql \
    -v LedgerDatabase="$LEDGER_DATABASE" \
       ReconciliationDatabase="$RECONCILIATION_DATABASE" \
       CoreBankingMigratorPassword="$CORE_BANKING_MIGRATOR_PASSWORD" \
       CoreBankingApiPassword="$CORE_BANKING_API_PASSWORD" \
       ReconciliationMigratorPassword="$RECONCILIATION_MIGRATOR_PASSWORD" \
       ReconciliationServicePassword="$RECONCILIATION_SERVICE_PASSWORD" \
       KeycloakPassword="$KEYCLOAK_DB_PASSWORD"
