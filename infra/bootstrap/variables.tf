variable "budget_email" {
  description = "Address that receives the budget alerts. Kept out of the repository, in terraform.tfvars."
  type        = string
  sensitive   = true
}
