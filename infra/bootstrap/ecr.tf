# An empty repository costs nothing, so the repositories stay and the destroy of the deploy deletes only the images.
resource "aws_ecr_repository" "image" {
  for_each = toset([
    "api",
    "credit-migrator",
    "db-init",
    "keycloak",
    "ledger-migrator",
    "reconciliation",
    "reconciliation-migrator",
    "regulatory-worker",
  ])

  name                 = "${local.project}/${each.key}"
  image_tag_mutability = "IMMUTABLE"

  depends_on = [aws_budgets_budget.monthly]
}

# Looks for known vulnerabilities in every image pushed. The basic scan is free, and the setting is the registry's: the
# one of each repository is deprecated.
resource "aws_ecr_registry_scanning_configuration" "this" {
  scan_type = "BASIC"

  rule {
    scan_frequency = "SCAN_ON_PUSH"

    repository_filter {
      filter      = "${local.project}/*"
      filter_type = "WILDCARD"
    }
  }
}

resource "aws_ecr_lifecycle_policy" "untagged" {
  for_each = aws_ecr_repository.image

  repository = each.value.name

  policy = jsonencode({
    rules = [{
      rulePriority = 1
      description  = "Expire untagged images after 1 day"
      selection = {
        tagStatus   = "untagged"
        countType   = "sinceImagePushed"
        countUnit   = "days"
        countNumber = 1
      }
      action = { type = "expire" }
    }]
  })

  depends_on = [aws_budgets_budget.monthly]
}
