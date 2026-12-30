# Build context: the repository root (see docker-compose.yml).
# The database init step: sqlcmd and the script. The SQL Server image already brings sqlcmd (mssql-tools18) and shares
# its layers with the sqlserver service, so the compose downloads nothing more.
FROM mcr.microsoft.com/mssql/server:2025-CU11-GDR1-ubuntu-24.04@sha256:8b39805405ae65bd6342cc9e848ee8fe33f7af819b85899654610c368ebfb901
# The CAs of Amazon RDS, so the connection to it can check the certificate. No effect on other servers.
USER root
COPY certs/rds-us-east-1.crt /usr/local/share/ca-certificates/
RUN update-ca-certificates
USER mssql
COPY db/init/ /db-init/
# Through bash, so the script needs no execute bit (it may lose it on a Windows checkout).
ENTRYPOINT ["/bin/bash", "/db-init/run.sh"]
