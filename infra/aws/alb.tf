# Without a public address: only CloudFront reaches it, through the VPC origin in cloudfront.tf.
resource "aws_lb" "main" {
  name                       = "${local.project}-alb"
  load_balancer_type         = "application"
  internal                   = true
  subnets                    = [for subnet in aws_subnet.private : subnet.id]
  security_groups            = [aws_security_group.this["alb"].id]
  drop_invalid_header_fields = true
}

resource "aws_lb_target_group" "this" {
  for_each = local.services

  name                 = "${local.project}-${each.key}"
  vpc_id               = aws_vpc.main.id
  target_type          = "ip"
  protocol             = "HTTP"
  port                 = 8080
  deregistration_delay = 10

  health_check {
    port    = each.value.health_port
    path    = each.value.health_path
    matcher = "200"
  }
}

# HTTP, but inside AWS's private network. A certificate would need a domain of our own.
resource "aws_lb_listener" "http" {
  load_balancer_arn = aws_lb.main.arn
  protocol          = "HTTP"
  port              = 80

  default_action {
    type = "fixed-response"

    fixed_response {
      content_type = "text/plain"
      status_code  = "404"
    }
  }
}

resource "aws_lb_listener_rule" "this" {
  for_each = local.services

  listener_arn = aws_lb_listener.http.arn

  condition {
    path_pattern {
      values = each.value.paths
    }
  }

  action {
    type             = "forward"
    target_group_arn = aws_lb_target_group.this[each.key].arn
  }
}
