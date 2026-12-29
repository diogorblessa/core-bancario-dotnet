# They carry the account id: they go to the secrets of the GitHub environments, never to the repository.
output "deploy_role_arn" {
  description = "Value of the AWS_DEPLOY_ROLE_ARN secret."
  value       = aws_iam_role.deploy.arn
}

output "teardown_role_arn" {
  description = "Value of the AWS_TEARDOWN_ROLE_ARN secret."
  value       = aws_iam_role.teardown.arn
}

output "state_bucket" {
  description = "Value of the TF_STATE_BUCKET secret."
  value       = aws_s3_bucket.state.bucket
}
