#!/bin/sh
# Writes the config.json the application reads at startup, from the container's environment. The nginx image runs this
# before the server; a missing variable stops the container here instead of breaking the login later.
set -eu

: "${OIDC_AUTHORITY:?}" "${OIDC_CLIENT_ID:?}" "${LEDGER_API_URL:?}" "${RECONCILIATION_API_URL:?}"

# In /tmp because the server does not run as root and cannot write next to the site's files.
envsubst < /etc/nginx/config.template.json > /tmp/config.json
