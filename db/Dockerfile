# The database init step: sqlcmd and the script. The SQL Server image already brings sqlcmd (mssql-tools18) and shares
# its layers with the sqlserver service, so the compose downloads nothing more.
FROM mcr.microsoft.com/mssql/server:2025-latest
COPY init/ /db-init/
# Through bash, so the script needs no execute bit (it may lose it on a Windows checkout).
ENTRYPOINT ["/bin/bash", "/db-init/run.sh"]
