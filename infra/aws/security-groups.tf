# Each group only accepts the one before it: CloudFront, load balancer, tasks, database and broker.
resource "aws_security_group" "this" {
  for_each = {
    alb   = "Load balancer"
    tasks = "ECS tasks"
    rds   = "Database"
    mq    = "Broker"
  }

  name        = "${local.project}-${each.key}"
  description = each.value
  vpc_id      = aws_vpc.main.id

  tags = { Name = "${local.project}-${each.key}" }
}

# The addresses CloudFront calls the origins from.
data "aws_ec2_managed_prefix_list" "cloudfront" {
  name = "com.amazonaws.global.cloudfront.origin-facing"
}

resource "aws_vpc_security_group_ingress_rule" "alb_from_cloudfront" {
  security_group_id = aws_security_group.this["alb"].id
  prefix_list_id    = data.aws_ec2_managed_prefix_list.cloudfront.id
  ip_protocol       = "tcp"
  from_port         = 80
  to_port           = 80
}

locals {
  internal_rules = {
    app      = { from = "alb", to = "tasks", port = 8080 }
    health   = { from = "alb", to = "tasks", port = 9000 } # Keycloak's management port
    database = { from = "tasks", to = "rds", port = 1433 }
    broker   = { from = "tasks", to = "mq", port = 5671 }
  }
}

resource "aws_vpc_security_group_ingress_rule" "internal" {
  for_each = local.internal_rules

  security_group_id            = aws_security_group.this[each.value.to].id
  referenced_security_group_id = aws_security_group.this[each.value.from].id
  ip_protocol                  = "tcp"
  from_port                    = each.value.port
  to_port                      = each.value.port
}

resource "aws_vpc_security_group_egress_rule" "internal" {
  for_each = local.internal_rules

  security_group_id            = aws_security_group.this[each.value.from].id
  referenced_security_group_id = aws_security_group.this[each.value.to].id
  ip_protocol                  = "tcp"
  from_port                    = each.value.port
  to_port                      = each.value.port
}

# ECR, Secrets Manager, CloudWatch, S3 and the public address of the system, which the APIs and the worker call.
resource "aws_vpc_security_group_egress_rule" "tasks_https" {
  security_group_id = aws_security_group.this["tasks"].id
  cidr_ipv4         = "0.0.0.0/0"
  ip_protocol       = "tcp"
  from_port         = 443
  to_port           = 443
}
