# The role of the safeguard, which destroys the deploy without anyone's approval. It reads and deletes what the deploy
# created, with the same limits by name and by tag, and creates nothing: no role, task, secret or image.
resource "aws_iam_role" "teardown" {
  name                 = "${local.project}-teardown"
  assume_role_policy   = data.aws_iam_policy_document.github_trust["aws-teardown"].json
  max_session_duration = 7200

  depends_on = [aws_budgets_budget.monthly]
}

resource "aws_iam_policy" "teardown" {
  name   = "${local.project}-teardown"
  policy = data.aws_iam_policy_document.teardown.json

  depends_on = [aws_budgets_budget.monthly]
}

resource "aws_iam_role_policy_attachment" "teardown" {
  role       = aws_iam_role.teardown.name
  policy_arn = aws_iam_policy.teardown.arn

  depends_on = [aws_budgets_budget.monthly]
}

data "aws_iam_policy_document" "teardown" {
  # terraform destroy reads every resource before deleting it.
  statement {
    sid = "Read"
    actions = [
      "cloudfront:DescribeFunction",
      "cloudfront:Get*",
      "cloudfront:List*",
      "ec2:Describe*",
      "ec2:GetManagedPrefixListEntries",
      "ecs:Describe*",
      "ecs:List*",
      "elasticloadbalancing:Describe*",
      "logs:DescribeLogGroups",
      "mq:ListBrokers",
      "rds:Describe*",
      "rds:ListTagsForResource",
      "tag:GetResources",
    ]
    resources = ["*"]
  }

  statement {
    sid = "DeleteOwnNetwork"
    actions = [
      "ec2:DeleteInternetGateway",
      "ec2:DeleteRoute",
      "ec2:DeleteRouteTable",
      "ec2:DeleteSecurityGroup",
      "ec2:DeleteSubnet",
      "ec2:DeleteVpc",
      "ec2:DetachInternetGateway",
      "ec2:DisassociateRouteTable",
      "ec2:RevokeSecurityGroupEgress",
      "ec2:RevokeSecurityGroupIngress",
    ]
    resources = ["arn:aws:ec2:${local.region}:${local.account_id}:*/*"]

    condition {
      test     = "StringEquals"
      variable = "aws:ResourceTag/Project"
      values   = [local.project]
    }
  }

  # A distribution must be disabled, which is an update, before it is deleted.
  statement {
    sid = "DeleteOwnDistribution"
    actions = [
      "cloudfront:DeleteDistribution",
      "cloudfront:DeleteVpcOrigin",
      "cloudfront:UpdateDistribution",
    ]
    resources = [for type in ["distribution", "vpcorigin"] :
      "arn:aws:cloudfront::${local.account_id}:${type}/*"
    ]

    condition {
      test     = "StringEquals"
      variable = "aws:ResourceTag/Project"
      values   = [local.project]
    }
  }

  # An origin access control has neither a name in the ARN nor tags.
  statement {
    sid       = "DeleteOriginAccessControl"
    actions   = ["cloudfront:DeleteOriginAccessControl"]
    resources = ["*"]
  }

  # Accepts no resource in the policy.
  statement {
    sid       = "DeregisterTaskDefinition"
    actions   = ["ecs:DeregisterTaskDefinition"]
    resources = ["*"]
  }

  # Amazon MQ removes its network interface and endpoint with the permissions of who deletes the broker. Before that, it
  # tests each action on "*/*" and without conditions, so these cannot be limited further.
  statement {
    sid = "BrokerNetworkInterface"
    actions = [
      "ec2:DeleteNetworkInterface",
      "ec2:DeleteNetworkInterfacePermission",
      "ec2:DeleteVpcEndpoints",
      "ec2:DetachNetworkInterface",
    ]
    resources = ["arn:aws:ec2:${local.region}:${local.account_id}:*/*"]
  }

  # Everything whose ARN carries the project's name. No permission to change an ECS service (they need force_delete) nor to
  # read a secret (the destroy runs with -refresh=false). The state, which it does read, has only the broker's
  # password.
  statement {
    sid = "DeleteByName"
    actions = [
      "cloudfront:DeleteFunction",
      "ecs:DeleteCluster",
      "ecs:DeleteService",
      "ecs:DeleteTaskDefinitions",
      "ecs:StopTask",
      "elasticloadbalancing:Delete*",
      "logs:DeleteLogGroup",
      "logs:ListTagsForResource",
      "mq:DeleteBroker",
      "mq:DescribeBroker",
      "mq:DescribeUser",
      "mq:ListTags",
      "rds:DeleteDBInstance",
      "rds:DeleteDBParameterGroup",
      "rds:DeleteDBSubnetGroup",
      "secretsmanager:DeleteSecret",
      "secretsmanager:DescribeSecret",
      "secretsmanager:GetResourcePolicy",
      "secretsmanager:ListSecretVersionIds",
    ]
    resources = concat(
      ["arn:aws:cloudfront::${local.account_id}:function/${local.project}-*"],
      [for type in ["cluster", "service", "task", "task-definition"] :
        "arn:aws:ecs:${local.region}:${local.account_id}:${type}/${local.project}*"
      ],
      [for path in ["loadbalancer/app", "listener/app", "listener-rule/app", "targetgroup"] :
        "arn:aws:elasticloadbalancing:${local.region}:${local.account_id}:${path}/${local.project}-*"
      ],
      ["arn:aws:logs:${local.region}:${local.account_id}:log-group:/${local.project}/*"],
      ["arn:aws:mq:${local.region}:${local.account_id}:broker:${local.project}-*"],
      [for type in ["db", "pg", "subgrp"] :
        "arn:aws:rds:${local.region}:${local.account_id}:${type}:${local.project}-*"
      ],
      ["arn:aws:secretsmanager:${local.region}:${local.account_id}:secret:${local.project}/*"],
    )
  }

  # S3 has no separate permission to remove the public access block, the encryption or the ownership controls. The
  # objects can be deleted, not read.
  statement {
    sid = "DeleteBuckets"
    actions = [
      "s3:DeleteBucket",
      "s3:DeleteBucketPolicy",
      "s3:DeleteObject",
      "s3:DeleteObjectVersion",
      "s3:GetAccelerateConfiguration",
      "s3:GetBucket*",
      "s3:GetEncryptionConfiguration",
      "s3:GetLifecycleConfiguration",
      "s3:GetReplicationConfiguration",
      "s3:ListBucket",
      "s3:ListBucketVersions",
      "s3:PutBucketOwnershipControls",
      "s3:PutBucketPublicAccessBlock",
      "s3:PutEncryptionConfiguration",
    ]
    resources = flatten([for name in ["reports", "web"] : [
      "arn:aws:s3:::${local.project}-${name}-${local.account_id}",
      "arn:aws:s3:::${local.project}-${name}-${local.account_id}/*",
    ]])
  }

  statement {
    sid = "DeleteTaskRoles"
    actions = [
      "iam:DeleteRole",
      "iam:DeleteRolePolicy",
      "iam:DetachRolePolicy",
      "iam:GetRole",
      "iam:GetRolePolicy",
      "iam:ListAttachedRolePolicies",
      "iam:ListInstanceProfilesForRole",
      "iam:ListRolePolicies",
    ]
    resources = [local.task_roles_arn]
  }

  statement {
    sid = "DeleteImages"
    actions = [
      "ecr:BatchDeleteImage",
      "ecr:DescribeImages",
      "ecr:DescribeRepositories",
      "ecr:ListImages",
    ]
    resources = [for repository in aws_ecr_repository.image : repository.arn]
  }

  statement {
    sid       = "ListState"
    actions   = ["s3:ListBucket"]
    resources = [aws_s3_bucket.state.arn]
  }

  # The destroy rewrites the state as it goes, and creates and deletes the lock file next to it.
  statement {
    sid = "DeployState"
    actions = [
      "s3:DeleteObject",
      "s3:GetObject",
      "s3:PutObject",
    ]
    resources = [
      "${aws_s3_bucket.state.arn}/aws/terraform.tfstate",
      "${aws_s3_bucket.state.arn}/aws/terraform.tfstate.tflock",
    ]
  }
}
