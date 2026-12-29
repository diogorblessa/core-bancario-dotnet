# The workflow trades a GitHub token for temporary credentials: no access key is stored anywhere.
resource "aws_iam_openid_connect_provider" "github" {
  url            = "https://token.actions.githubusercontent.com"
  client_id_list = ["sts.amazonaws.com"]

  depends_on = [aws_budgets_budget.monthly]
}

locals {
  # GitHub's immutable subject: the numbers are the public ids of the owner and of the repository, so another account
  # that takes over the same names gets a different subject. Printed by:
  # gh api repos/diogorblessa/core-bancario-dotnet/actions/oidc/customization/sub
  github_subject = "repo:diogorblessa@255435846/core-bancario-dotnet@1470993825"
}

# The environment, and not the branch, is what is trusted: it asks for an approval and limits the branches.
data "aws_iam_policy_document" "deploy_trust" {
  statement {
    actions = ["sts:AssumeRoleWithWebIdentity"]

    principals {
      type        = "Federated"
      identifiers = [aws_iam_openid_connect_provider.github.arn]
    }

    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:aud"
      values   = ["sts.amazonaws.com"]
    }

    condition {
      test     = "StringEquals"
      variable = "token.actions.githubusercontent.com:sub"
      values = [
        "${local.github_subject}:environment:aws",
        "${local.github_subject}:environment:aws-teardown",
      ]
    }
  }
}
