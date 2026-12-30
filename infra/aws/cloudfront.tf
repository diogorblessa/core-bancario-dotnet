# The only public address: the page at the root and, under their prefixes, the APIs and Keycloak.
resource "aws_cloudfront_origin_access_control" "web" {
  name                              = "${local.project}-web"
  origin_access_control_origin_type = "s3"
  signing_behavior                  = "always"
  signing_protocol                  = "sigv4"
}

# The private connection from CloudFront to the load balancer. The service only accepts a VPC with an internet gateway,
# although this traffic does not use it.
resource "aws_cloudfront_vpc_origin" "services" {
  vpc_origin_endpoint_config {
    name                   = "${local.project}-services"
    arn                    = aws_lb.main.arn
    http_port              = 80
    https_port             = 443
    origin_protocol_policy = "http-only"

    origin_ssl_protocols {
      items    = ["TLSv1.2"]
      quantity = 1
    }
  }

  # The default, 15 minutes, is also the longest that AWS says it can take.
  timeouts {
    create = "30m"
    delete = "30m"
  }

  depends_on = [aws_internet_gateway.main]
}

resource "aws_cloudfront_function" "this" {
  for_each = toset(["login-paths-only", "page-headers", "page-routes"])

  name    = "${local.project}-${each.key}"
  runtime = "cloudfront-js-2.0"
  code    = file("${path.module}/cloudfront-functions/${each.key}.js")
}

data "aws_cloudfront_cache_policy" "this" {
  for_each = toset(["CachingOptimized", "CachingDisabled"])

  name = "Managed-${each.key}"
}

# Without the Host header, so the load balancer receives its own name.
data "aws_cloudfront_origin_request_policy" "all_but_host" {
  name = "Managed-AllViewerExceptHostHeader"
}

resource "aws_cloudfront_distribution" "main" {
  comment             = local.project
  enabled             = true
  price_class         = "PriceClass_100"
  default_root_object = "index.html"

  origin {
    origin_id                = "web"
    domain_name              = aws_s3_bucket.this["web"].bucket_regional_domain_name
    origin_access_control_id = aws_cloudfront_origin_access_control.web.id
  }

  origin {
    origin_id   = "services"
    domain_name = aws_lb.main.dns_name

    vpc_origin_config {
      vpc_origin_id = aws_cloudfront_vpc_origin.services.id
    }
  }

  default_cache_behavior {
    target_origin_id       = "web"
    viewer_protocol_policy = "redirect-to-https"
    allowed_methods        = ["GET", "HEAD"]
    cached_methods         = ["GET", "HEAD"]
    cache_policy_id        = data.aws_cloudfront_cache_policy.this["CachingOptimized"].id
    compress               = true

    function_association {
      event_type   = "viewer-request"
      function_arn = aws_cloudfront_function.this["page-routes"].arn
    }

    function_association {
      event_type   = "viewer-response"
      function_arn = aws_cloudfront_function.this["page-headers"].arn
    }
  }

  dynamic "ordered_cache_behavior" {
    for_each = ["/api/*", "/auth/*"]

    content {
      path_pattern             = ordered_cache_behavior.value
      target_origin_id         = "services"
      viewer_protocol_policy   = "redirect-to-https"
      allowed_methods          = ["DELETE", "GET", "HEAD", "OPTIONS", "PATCH", "POST", "PUT"]
      cached_methods           = ["GET", "HEAD"]
      cache_policy_id          = data.aws_cloudfront_cache_policy.this["CachingDisabled"].id
      origin_request_policy_id = data.aws_cloudfront_origin_request_policy.all_but_host.id

      dynamic "function_association" {
        for_each = ordered_cache_behavior.value == "/auth/*" ? ["login-paths-only"] : []

        content {
          event_type   = "viewer-request"
          function_arn = aws_cloudfront_function.this[function_association.value].arn
        }
      }
    }
  }

  restrictions {
    geo_restriction {
      restriction_type = "none"
    }
  }

  viewer_certificate {
    cloudfront_default_certificate = true
  }
}
