# Build context: the repository root (see docker-compose.yml).
# Keycloak with the build step already done (database vendor and health endpoints are build options), so the container
# only starts the server. The same image runs in the compose and elsewhere: addresses and secrets come from the
# environment, including the ${...} placeholders of the realm file.
FROM quay.io/keycloak/keycloak:26.8.4@sha256:d6fa62cdbf02f731d58ecc23d26dc90d3696a7bd839d6452189ad19b454bb165
# The path Keycloak answers under is a build option too: /auth where one address serves the whole system.
ARG KC_HTTP_RELATIVE_PATH=/
RUN /opt/keycloak/bin/kc.sh build --db=mssql --health-enabled=true
COPY keycloak/core-banking-realm.json /opt/keycloak/data/import/
# The CAs of Amazon RDS, so the connection to it can check the certificate. No effect on other servers.
COPY certs/rds-us-east-1.crt /opt/keycloak/conf/truststores/rds-us-east-1.pem
# By default only the failed logins reach the log. With this, the successful ones and the changes made by an admin too.
ENV KC_SPI_EVENTS_LISTENER__JBOSS_LOGGING__SUCCESS_LEVEL=info
# The import only creates the realm when it does not exist yet.
CMD ["start", "--optimized", "--import-realm"]
