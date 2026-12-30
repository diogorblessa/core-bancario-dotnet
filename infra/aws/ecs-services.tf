resource "aws_ecs_cluster" "main" {
  name = local.project
}

# Created with no task: the workflow prepares the databases first and only then starts one of each.
resource "aws_ecs_service" "this" {
  for_each = local.services

  name            = "${local.project}-${each.key}"
  cluster         = aws_ecs_cluster.main.id
  task_definition = aws_ecs_task_definition.this[each.key].arn
  launch_type     = "FARGATE"
  desired_count   = 0
  force_delete    = true

  # Keycloak creates its tables on the first start.
  health_check_grace_period_seconds = 600

  network_configuration {
    subnets          = [for subnet in aws_subnet.public : subnet.id]
    security_groups  = [aws_security_group.this["tasks"].id]
    assign_public_ip = true
  }

  load_balancer {
    target_group_arn = aws_lb_target_group.this[each.key].arn
    container_name   = each.key
    container_port   = 8080
  }

  lifecycle {
    ignore_changes = [desired_count]
  }

  depends_on = [aws_lb_listener_rule.this, aws_iam_role_policy.execution]
}
