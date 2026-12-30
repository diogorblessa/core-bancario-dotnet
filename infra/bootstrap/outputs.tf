# They carry the account id: they go to the secrets of the GitHub environments, never to the repository.
output "deploy_role_arn" {
  description = "Value of the AWS_DEPLOY_ROLE_ARN secret."
  value       = aws_iam_role.deploy.arn
}

# Not a secret by itself, but the account id can be computed from it, and the log of a public repository is public.
output "deploy_role_id" {
  description = "Value of the AWS_DEPLOY_ROLE_ID secret, which the workflow masks."
  value       = aws_iam_role.deploy.unique_id
}

output "teardown_role_arn" {
  description = "Value of the AWS_TEARDOWN_ROLE_ARN secret."
  value       = aws_iam_role.teardown.arn
}

output "teardown_role_id" {
  description = "Value of the AWS_TEARDOWN_ROLE_ID secret, which the workflow masks."
  value       = aws_iam_role.teardown.unique_id
}

output "state_bucket" {
  description = "Value of the TF_STATE_BUCKET secret."
  value       = aws_s3_bucket.state.bucket
}
