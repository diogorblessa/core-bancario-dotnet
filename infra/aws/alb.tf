# CloudFront sends this header and the rules below require it: the prefix list lets in any distribution, not only ours.
# It has to be in the state, because it is part of the configuration of both sides.
resource "random_password" "origin_header" {
  length  = 48
  special = false
}

resource "aws_lb" "main" {
  name                       = "${local.project}-alb"
  load_balancer_type         = "application"
  subnets                    = [for subnet in aws_subnet.public : subnet.id]
  security_groups            = [aws_security_group.this["alb"].id]
  drop_invalid_header_fields = true

  depends_on = [aws_route.internet]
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

# Plain HTTP between CloudFront and here: a certificate would need a domain of our own.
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

  condition {
    http_header {
      http_header_name = "X-Origin-Verify"
      values           = [random_password.origin_header.result]
    }
  }

  action {
    type             = "forward"
    target_group_arn = aws_lb_target_group.this[each.key].arn
  }
}
