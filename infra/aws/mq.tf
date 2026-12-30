# The provider has no write-only argument for this password, so it is in the state.
resource "random_password" "mq" {
  length  = 32
  special = false
}

resource "aws_mq_broker" "main" {
  broker_name                = "${local.project}-mq"
  engine_type                = "RabbitMQ"
  engine_version             = "4.3"
  auto_minor_version_upgrade = true # required by the service for RabbitMQ
  host_instance_type         = "mq.m7g.medium"
  deployment_mode            = "SINGLE_INSTANCE"

  publicly_accessible = false
  subnet_ids          = [aws_subnet.private["a"].id]
  security_groups     = [aws_security_group.this["mq"].id]

  user {
    username = "corebanking"
    password = random_password.mq.result
  }

  # The service may give the name back in capitals, which would replace the broker on the next apply.
  lifecycle {
    ignore_changes = [engine_type]
  }
}
