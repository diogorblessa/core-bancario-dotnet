# The role names and the boundary are the ones infra/bootstrap requires: without them, the deploy cannot create a role.
locals {
  # What each task does in the reports bucket. The other tasks call no AWS service, so they have no role of their own.
  report_actions = {
    api               = ["s3:GetObject", "s3:ListBucket"]
    regulatory-worker = ["s3:ListBucket", "s3:PutObject"]
  }
}

data "aws_iam_policy_document" "task_trust" {
  statement {
    actions = ["sts:AssumeRole"]

    principals {
      type        = "Service"
      identifiers = ["ecs-tasks.amazonaws.com"]
    }

    condition {
      test     = "StringEquals"
      variable = "aws:SourceAccount"
      values   = [local.account_id]
    }
  }
}

resource "aws_iam_role" "task" {
  for_each = toset(concat(["execution"], keys(local.report_actions)))

  name                 = "${local.project}-task-${each.key}"
  assume_role_policy   = data.aws_iam_policy_document.task_trust.json
  permissions_boundary = "arn:aws:iam::${local.account_id}:policy/${local.project}-task-boundary"
}

data "aws_iam_policy_document" "reports" {
  for_each = local.report_actions

  statement {
    actions   = each.value
    resources = [aws_s3_bucket.this["reports"].arn, "${aws_s3_bucket.this["reports"].arn}/*"]
  }
}

resource "aws_iam_role_policy" "reports" {
  for_each = local.report_actions

  name   = "reports"
  role   = aws_iam_role.task[each.key].id
  policy = data.aws_iam_policy_document.reports[each.key].json
}

# Used by ECS to start a container, never by the code inside it: pulls the image, reads its secrets and writes its log.
data "aws_iam_policy_document" "execution" {
  statement {
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    actions = [
      "ecr:BatchCheckLayerAvailability",
      "ecr:BatchGetImage",
      "ecr:GetDownloadUrlForLayer",
    ]
    resources = ["arn:aws:ecr:${local.region}:${local.account_id}:repository/${local.project}/*"]
  }

  statement {
    actions   = ["secretsmanager:GetSecretValue"]
    resources = [for secret in aws_secretsmanager_secret.this : secret.arn]
  }

  statement {
    actions   = ["logs:CreateLogStream", "logs:PutLogEvents"]
    resources = [for group in aws_cloudwatch_log_group.this : "${group.arn}:*"]
  }
}

resource "aws_iam_role_policy" "execution" {
  name   = "execution"
  role   = aws_iam_role.task["execution"].id
  policy = data.aws_iam_policy_document.execution.json
}
