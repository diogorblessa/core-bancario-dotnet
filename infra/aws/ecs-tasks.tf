# What each container receives: "environment" has the addresses and "secrets" the keys of the two secrets in secrets.tf.
locals {
  issuer = "${local.public_url}/auth/realms/core-banking"

  s3_reports = {
    AWS_REGION     = local.region
    S3__BucketName = aws_s3_bucket.this["reports"].bucket
  }

  # Behind the load balancer. The paths are the ones CloudFront receives; nothing removes the prefix.
  services = {
    api = {
      cpu         = 512
      memory      = 1024
      paths       = ["/api/ledger/*"]
      health_port = 8080
      health_path = "/health/ready"
      environment = merge(local.s3_reports, {
        PathBase        = "/api/ledger"
        Auth__Authority = local.issuer
      })
      secrets = {
        ConnectionStrings__Ledger   = "connections:ledger-api"
        ConnectionStrings__Credit   = "connections:ledger-api"
        ConnectionStrings__RabbitMq = "connections:rabbitmq"
      }
    }

    reconciliation = {
      cpu         = 512
      memory      = 1024
      paths       = ["/api/reconciliation/*"]
      health_port = 8080
      health_path = "/health/ready"
      environment = {
        PathBase        = "/api/reconciliation"
        Auth__Authority = local.issuer
      }
      secrets = {
        ConnectionStrings__Reconciliation = "connections:reconciliation-service"
        ConnectionStrings__RabbitMq       = "connections:rabbitmq"
      }
    }

    # No administrator: the realm comes from the image, and the console is not public.
    keycloak = {
      cpu         = 1024
      memory      = 2048
      paths       = ["/auth/realms/core-banking/*", "/auth/resources/*"]
      health_port = 9000
      health_path = "/auth/health/ready"
      environment = {
        KC_DB_URL       = "jdbc:sqlserver://${aws_db_instance.main.address}:1433;databaseName=keycloak;encrypt=true;trustServerCertificate=false;sendStringParametersAsUnicode=false"
        KC_DB_USERNAME  = "keycloak"
        KC_HOSTNAME     = "${local.public_url}/auth"
        KC_HTTP_ENABLED = "true"

        PUBLIC_WEB_ORIGIN             = local.public_url
        DEV_WEB_ORIGIN                = local.public_url
        LEDGER_SWAGGER_ORIGIN         = local.public_url
        RECONCILIATION_SWAGGER_ORIGIN = local.public_url
      }
      secrets = {
        KC_DB_PASSWORD                            = "passwords:keycloak-db"
        CORE_BANKING_OPERATIONS_CLIENT_SECRET     = "passwords:operations-client"
        REGULATORY_REPORTING_WORKER_CLIENT_SECRET = "passwords:worker-client"
        ANA_LIMA_PASSWORD                         = "passwords:ana-lima"
        BRUNO_COSTA_PASSWORD                      = "passwords:bruno-costa"
      }
    }
  }

  # Run once each by the workflow, in this order, and finish.
  jobs = {
    db-init = {
      environment = {
        DB_SERVER               = aws_db_instance.main.address
        DB_ADMIN_USER           = aws_db_instance.main.username
        LEDGER_DATABASE         = "CoreBanking"
        RECONCILIATION_DATABASE = "CoreBankingReconciliation"
      }
      secrets = {
        DB_ADMIN_PASSWORD                = "passwords:db-master"
        CORE_BANKING_MIGRATOR_PASSWORD   = "passwords:core-banking-migrator"
        CORE_BANKING_API_PASSWORD        = "passwords:core-banking-api"
        RECONCILIATION_MIGRATOR_PASSWORD = "passwords:reconciliation-migrator"
        RECONCILIATION_SERVICE_PASSWORD  = "passwords:reconciliation-service"
        KEYCLOAK_DB_PASSWORD             = "passwords:keycloak-db"
      }
    }

    ledger-migrator = {
      environment = {}
      secrets     = { ConnectionStrings__Ledger = "connections:ledger-migrator" }
    }

    credit-migrator = {
      environment = {}
      secrets     = { ConnectionStrings__Credit = "connections:ledger-migrator" }
    }

    reconciliation-migrator = {
      environment = {}
      secrets     = { ConnectionStrings__Reconciliation = "connections:reconciliation-migrator" }
    }

    # After the data is loaded, with --reference-date.
    regulatory-worker = {
      environment = merge(local.s3_reports, {
        CoreBankingApi__BaseUrl = "${local.public_url}/api/ledger"
        Auth__TokenEndpoint     = "${local.issuer}/protocol/openid-connect/token"
      })
      secrets = { Auth__ClientSecret = "passwords:worker-client" }
    }
  }

  containers = merge(
    { for name, service in local.services : name => {
      cpu = service.cpu, memory = service.memory, environment = service.environment, secrets = service.secrets
    } },
    { for name, job in local.jobs : name => {
      cpu = 256, memory = 512, environment = job.environment, secrets = job.secrets
    } },
  )
}

resource "aws_cloudwatch_log_group" "this" {
  for_each = local.containers

  name              = "/${local.project}/${each.key}"
  retention_in_days = 1
}

resource "aws_ecs_task_definition" "this" {
  for_each = local.containers

  family                   = "${local.project}-${each.key}"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = each.value.cpu
  memory                   = each.value.memory
  execution_role_arn       = aws_iam_role.task["execution"].arn
  task_role_arn            = contains(keys(local.report_actions), each.key) ? aws_iam_role.task[each.key].arn : null

  container_definitions = jsonencode([{
    name      = each.key
    image     = "${local.account_id}.dkr.ecr.${local.region}.amazonaws.com/${local.project}/${each.key}:${var.image_tag}"
    essential = true

    portMappings = [for port in try(distinct([8080, local.services[each.key].health_port]), []) : { containerPort = port }]

    environment = [for name, value in each.value.environment : { name = name, value = value }]
    secrets = [for name, source in each.value.secrets : {
      name      = name
      valueFrom = "${aws_secretsmanager_secret.this[split(":", source)[0]].arn}:${split(":", source)[1]}::"
    }]

    logConfiguration = {
      logDriver = "awslogs"
      options = {
        awslogs-group         = aws_cloudwatch_log_group.this[each.key].name
        awslogs-region        = local.region
        awslogs-stream-prefix = "ecs"
      }
    }
  }])
}
