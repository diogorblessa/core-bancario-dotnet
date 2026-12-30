# Read by the workflow.
output "url" {
  description = "Public address of the system."
  value       = local.public_url
}

output "distribution_id" {
  description = "CloudFront distribution whose cache is cleared after each upload of the page."
  value       = aws_cloudfront_distribution.main.id
}

output "web_bucket" {
  description = "Bucket of the page's files."
  value       = aws_s3_bucket.this["web"].bucket
}

output "task_network" {
  description = "Network of the tasks run once, in the format of aws ecs run-task."
  value = jsonencode({
    awsvpcConfiguration = {
      subnets        = [for subnet in aws_subnet.public : subnet.id]
      securityGroups = [aws_security_group.this["tasks"].id]
      assignPublicIp = "ENABLED"
    }
  })
}
