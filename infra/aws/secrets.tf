# The passwords are created on the first apply, go straight to Secrets Manager and are read from there afterwards. They
# never reach the state or the plan: the resources are ephemeral and the arguments that receive them are write-only.
# Letters and digits only: they go into connection strings, into init.sql and into a URI.
ephemeral "random_password" "generated" {
  for_each = toset([
    "db-master",
    "core-banking-migrator",
    "core-banking-api",
    "reconciliation-migrator",
    "reconciliation-service",
    "keycloak-db",
    "operations-client",
    "worker-client",
    "ana-lima",
    "bruno-costa",
  ])

  length      = 32
  special     = false
  min_lower   = 1
  min_numeric = 1
  min_upper   = 1
}

# Deleted at once, or the name would stay taken for the next session.
resource "aws_secretsmanager_secret" "this" {
  for_each = toset(["passwords", "connections"])

  name                    = "${local.project}/${each.key}"
  recovery_window_in_days = 0
}

resource "aws_secretsmanager_secret_version" "passwords" {
  secret_id                = aws_secretsmanager_secret.this["passwords"].id
  secret_string_wo         = jsonencode({ for name, password in ephemeral.random_password.generated : name => password.result })
  secret_string_wo_version = 1
}

# What was stored, and not what was generated: each run of Terraform generates other values.
ephemeral "aws_secretsmanager_secret_version" "passwords" {
  secret_id  = aws_secretsmanager_secret_version.passwords.secret_id
  version_id = aws_secretsmanager_secret_version.passwords.version_id
}

locals {
  passwords = jsondecode(ephemeral.aws_secretsmanager_secret_version.passwords.secret_string)

  sql_server = "Server=${aws_db_instance.main.address},1433;Encrypt=True;TrustServerCertificate=False"
}

resource "aws_secretsmanager_secret_version" "connections" {
  secret_id = aws_secretsmanager_secret.this["connections"].id
  secret_string_wo = jsonencode({
    ledger-migrator         = "${local.sql_server};Database=CoreBanking;User Id=core_banking_migrator;Password=${local.passwords["core-banking-migrator"]}"
    ledger-api              = "${local.sql_server};Database=CoreBanking;User Id=core_banking_api;Password=${local.passwords["core-banking-api"]}"
    reconciliation-migrator = "${local.sql_server};Database=CoreBankingReconciliation;User Id=reconciliation_migrator;Password=${local.passwords["reconciliation-migrator"]}"
    reconciliation-service  = "${local.sql_server};Database=CoreBankingReconciliation;User Id=reconciliation_service;Password=${local.passwords["reconciliation-service"]}"
    rabbitmq = replace(
      "${aws_mq_broker.main.instances[0].endpoints[0]}/", "amqps://", "amqps://corebanking:${random_password.mq.result}@"
    )
  })
  secret_string_wo_version = 1

  # Terraform does not see a change in a write-only value.
  lifecycle {
    replace_triggered_by = [aws_db_instance.main.address, aws_mq_broker.main.id]
  }
}
