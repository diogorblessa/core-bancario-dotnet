# The role of the deploy workflow. Where the service accepts a name in the ARN, the limit is the project's prefix; where
# the ARN only has a generated id (network, CloudFront), the limit is the Project tag, required on creation and on every
# later change. "*" is left for reads and for the few actions that accept neither.
resource "aws_iam_role" "deploy" {
  name                 = "${local.project}-deploy"
  assume_role_policy   = data.aws_iam_policy_document.github_trust["aws"].json
  max_session_duration = 7200

  depends_on = [aws_budgets_budget.monthly]
}

# Three policies because each managed policy holds at most 6,144 characters.
resource "aws_iam_policy" "deploy" {
  for_each = {
    network  = data.aws_iam_policy_document.deploy_network.json
    services = data.aws_iam_policy_document.deploy_services.json
    delivery = data.aws_iam_policy_document.deploy_delivery.json
  }

  name   = "${local.project}-deploy-${each.key}"
  policy = each.value

  depends_on = [aws_budgets_budget.monthly]
}

resource "aws_iam_role_policy_attachment" "deploy" {
  for_each = aws_iam_policy.deploy

  role       = aws_iam_role.deploy.name
  policy_arn = each.value.arn

  depends_on = [aws_budgets_budget.monthly]
}

# VPC, security groups, load balancer and CloudFront.
data "aws_iam_policy_document" "deploy_network" {
  statement {
    sid = "Read"
    actions = [
      "cloudfront:Get*",
      "cloudfront:List*",
      "ec2:Describe*",
      "ec2:GetManagedPrefixListEntries",
      # The load balancer service checks both when creating one: Terraform itself never calls them.
      "ec2:GetSecurityGroupsForVpc",
      "ec2:ValidateSecurityGroupQuotasForInterface",
      "elasticloadbalancing:Describe*",
    ]
    resources = ["*"]
  }

  statement {
    sid = "CreateTaggedNetwork"
    actions = [
      "ec2:AuthorizeSecurityGroupEgress",
      "ec2:AuthorizeSecurityGroupIngress",
      "ec2:CreateInternetGateway",
      "ec2:CreateRouteTable",
      "ec2:CreateSecurityGroup",
      "ec2:CreateSubnet",
      "ec2:CreateVpc",
    ]
    resources = [for type in ["internet-gateway", "route-table", "security-group", "security-group-rule", "subnet", "vpc"] :
      "arn:aws:ec2:${local.region}:${local.account_id}:${type}/*"
    ]

    condition {
      test     = "StringEquals"
      variable = "aws:RequestTag/Project"
      values   = [local.project]
    }
  }

  # Tags only as part of a creation: tagging an existing resource would bring it inside the limit below.
  statement {
    sid       = "TagOnCreate"
    actions   = ["ec2:CreateTags"]
    resources = ["arn:aws:ec2:${local.region}:${local.account_id}:*/*"]

    condition {
      test     = "StringEquals"
      variable = "ec2:CreateAction"
      values = [
        "AuthorizeSecurityGroupEgress",
        "AuthorizeSecurityGroupIngress",
        "CreateInternetGateway",
        "CreateRouteTable",
        "CreateSecurityGroup",
        "CreateSubnet",
        "CreateVpc",
      ]
    }
  }

  # The creations appear again because they are also authorized on the parent, such as the VPC of a subnet.
  statement {
    sid = "ChangeOwnNetwork"
    actions = [
      "ec2:AssociateRouteTable",
      "ec2:AttachInternetGateway",
      "ec2:AuthorizeSecurityGroupEgress",
      "ec2:AuthorizeSecurityGroupIngress",
      "ec2:CreateRoute",
      "ec2:CreateRouteTable",
      "ec2:CreateSecurityGroup",
      "ec2:CreateSubnet",
      "ec2:DeleteInternetGateway",
      "ec2:DeleteRoute",
      "ec2:DeleteRouteTable",
      "ec2:DeleteSecurityGroup",
      "ec2:DeleteSubnet",
      "ec2:DeleteVpc",
      "ec2:DetachInternetGateway",
      "ec2:DisassociateRouteTable",
      "ec2:ModifySecurityGroupRules",
      "ec2:ModifySubnetAttribute",
      "ec2:ModifyVpcAttribute",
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

  # Amazon MQ creates and deletes its network interface and endpoint with the permissions of who creates or deletes the
  # broker. Before deleting, it tests each action on "*/*" and without conditions, so these cannot be limited further.
  statement {
    sid = "BrokerNetworkInterface"
    actions = [
      "ec2:CreateNetworkInterface",
      "ec2:DeleteNetworkInterface",
      "ec2:DeleteNetworkInterfacePermission",
      "ec2:DeleteVpcEndpoints",
      "ec2:DetachNetworkInterface",
    ]
    resources = ["arn:aws:ec2:${local.region}:${local.account_id}:*/*"]
  }

  statement {
    sid       = "BrokerNetworkInterfacePermission"
    actions   = ["ec2:CreateNetworkInterfacePermission"]
    resources = ["arn:aws:ec2:${local.region}:${local.account_id}:*/*"]

    condition {
      test     = "StringEquals"
      variable = "ec2:AuthorizedService"
      values   = ["mq.amazonaws.com"]
    }
  }

  statement {
    sid     = "LoadBalancer"
    actions = ["elasticloadbalancing:*"]
    resources = [for path in ["loadbalancer/app", "listener/app", "listener-rule/app", "targetgroup"] :
      "arn:aws:elasticloadbalancing:${local.region}:${local.account_id}:${path}/${local.project}-*"
    ]
  }

  statement {
    sid = "CreateTaggedDistribution"
    actions = [
      "cloudfront:CreateDistribution",
      "cloudfront:CreateFunction",
      "cloudfront:CreateVpcOrigin",
    ]
    resources = ["*"]

    condition {
      test     = "StringEquals"
      variable = "aws:RequestTag/Project"
      values   = [local.project]
    }
  }

  # Creating a distribution or a VPC origin with tags is also authorized as TagResource, on an ARN that ends in a literal asterisk,
  # because the id does not exist yet. "&{*}" matches only that asterisk: with "*", the role could tag any existing
  # distribution and so bring it inside the limit below.
  statement {
    sid     = "TagDistributionOnCreate"
    actions = ["cloudfront:TagResource"]
    resources = [for type in ["distribution", "vpcorigin"] :
      "arn:aws:cloudfront::${local.account_id}:${type}/&{*}"
    ]

    condition {
      test     = "StringEquals"
      variable = "aws:RequestTag/Project"
      values   = [local.project]
    }
  }

  statement {
    sid = "ChangeOwnDistribution"
    actions = [
      "cloudfront:CreateInvalidation",
      "cloudfront:DeleteDistribution",
      "cloudfront:DeleteVpcOrigin",
      "cloudfront:UpdateDistribution",
      "cloudfront:UpdateVpcOrigin",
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
    sid = "OriginAccessControl"
    actions = [
      "cloudfront:CreateOriginAccessControl",
      "cloudfront:DeleteOriginAccessControl",
      "cloudfront:UpdateOriginAccessControl",
    ]
    resources = ["*"]
  }

  statement {
    sid = "CloudFrontFunctions"
    actions = [
      "cloudfront:DeleteFunction",
      "cloudfront:DescribeFunction",
      "cloudfront:PublishFunction",
      "cloudfront:TagResource",
      "cloudfront:UpdateFunction",
    ]
    resources = ["arn:aws:cloudfront::${local.account_id}:function/${local.project}-*"]
  }
}

# ECS, RDS, Amazon MQ, Secrets Manager and logs.
data "aws_iam_policy_document" "deploy_services" {
  statement {
    sid = "Read"
    actions = [
      "ecs:DescribeTaskDefinition",
      "ecs:ListTaskDefinitions",
      "ecs:ListTasks",
      "logs:DescribeLogGroups",
      "mq:DescribeBrokerEngineTypes",
      "mq:DescribeBrokerInstanceOptions",
      "mq:ListBrokers",
      "rds:Describe*",
      "tag:GetResources",
    ]
    resources = ["*"]
  }

  statement {
    sid     = "Ecs"
    actions = ["ecs:*"]
    resources = [for type in ["cluster", "service", "service-deployment", "service-revision", "task", "task-definition"] :
      "arn:aws:ecs:${local.region}:${local.account_id}:${type}/${local.project}*"
    ]
  }

  # Accepts no resource in the policy.
  statement {
    sid       = "DeregisterTaskDefinition"
    actions   = ["ecs:DeregisterTaskDefinition"]
    resources = ["*"]
  }

  statement {
    sid     = "Rds"
    actions = ["rds:*"]
    resources = concat(
      [for type in ["db", "pg", "subgrp"] : "arn:aws:rds:${local.region}:${local.account_id}:${type}:${local.project}-*"],
      # The default option and parameter groups, only named when the instance is created.
      [for type in ["og", "pg"] : "arn:aws:rds:${local.region}:${local.account_id}:${type}:default*"],
    )
  }

  statement {
    sid       = "CreateTaggedBroker"
    actions   = ["mq:CreateBroker"]
    resources = ["*"]

    condition {
      test     = "StringEquals"
      variable = "aws:RequestTag/Project"
      values   = [local.project]
    }
  }

  statement {
    sid       = "Broker"
    actions   = ["mq:*"]
    resources = ["arn:aws:mq:${local.region}:${local.account_id}:broker:${local.project}-*"]
  }

  statement {
    sid       = "Secrets"
    actions   = ["secretsmanager:*"]
    resources = ["arn:aws:secretsmanager:${local.region}:${local.account_id}:secret:${local.project}/*"]
  }

  statement {
    sid       = "Logs"
    actions   = ["logs:*"]
    resources = ["arn:aws:logs:${local.region}:${local.account_id}:log-group:/${local.project}/*"]
  }
}

# State, images, the buckets of the deploy and the roles of the tasks.
data "aws_iam_policy_document" "deploy_delivery" {
  statement {
    sid       = "ListState"
    actions   = ["s3:ListBucket"]
    resources = [aws_s3_bucket.state.arn]
  }

  # Only the state of the deploy: the one of this configuration describes this role.
  statement {
    sid = "DeployState"
    actions = [
      "s3:DeleteObject",
      "s3:GetObject",
      "s3:PutObject",
    ]
    resources = ["${aws_s3_bucket.state.arn}/aws/*"]
  }

  statement {
    sid     = "Buckets"
    actions = ["s3:*"]
    resources = flatten([for name in ["reports", "web"] : [
      "arn:aws:s3:::${local.project}-${name}-${local.account_id}",
      "arn:aws:s3:::${local.project}-${name}-${local.account_id}/*",
    ]])
  }

  statement {
    sid       = "RegistryLogin"
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    sid = "Images"
    actions = [
      "ecr:BatchCheckLayerAvailability",
      "ecr:BatchDeleteImage",
      "ecr:BatchGetImage",
      "ecr:CompleteLayerUpload",
      "ecr:DescribeImages",
      "ecr:DescribeRepositories",
      "ecr:GetDownloadUrlForLayer",
      "ecr:InitiateLayerUpload",
      "ecr:ListImages",
      "ecr:PutImage",
      "ecr:UploadLayerPart",
    ]
    resources = [for repository in aws_ecr_repository.image : repository.arn]
  }

  # A role that creates roles could give itself anything. It only writes to roles that carry the boundary below, and the
  # name prefix leaves this role itself out.
  statement {
    sid = "WriteTaskRoles"
    actions = [
      "iam:AttachRolePolicy",
      "iam:CreateRole",
      "iam:DeleteRolePolicy",
      "iam:DetachRolePolicy",
      "iam:PutRolePolicy",
    ]
    resources = [local.task_roles_arn]

    condition {
      test     = "StringEquals"
      variable = "iam:PermissionsBoundary"
      values   = [aws_iam_policy.task_boundary.arn]
    }
  }

  statement {
    sid = "ManageTaskRoles"
    actions = [
      "iam:DeleteRole",
      "iam:GetRole",
      "iam:GetRolePolicy",
      "iam:ListAttachedRolePolicies",
      "iam:ListInstanceProfilesForRole",
      "iam:ListRolePolicies",
      "iam:TagRole",
      "iam:UpdateAssumeRolePolicy",
    ]
    resources = [local.task_roles_arn]
  }

  statement {
    sid       = "PassTaskRoles"
    actions   = ["iam:PassRole"]
    resources = [local.task_roles_arn]

    condition {
      test     = "StringEquals"
      variable = "iam:PassedToService"
      values   = ["ecs-tasks.amazonaws.com"]
    }
  }

  # In a new account, the first use of each service creates its own role.
  statement {
    sid       = "ServiceLinkedRoles"
    actions   = ["iam:CreateServiceLinkedRole"]
    resources = ["arn:aws:iam::${local.account_id}:role/aws-service-role/*"]

    condition {
      test     = "StringEquals"
      variable = "iam:AWSServiceName"
      values = [
        "ecs.amazonaws.com",
        "elasticloadbalancing.amazonaws.com",
        "mq.amazonaws.com",
        "rds.amazonaws.com",
        "vpcorigin.cloudfront.amazonaws.com",
      ]
    }
  }
}

locals {
  task_roles_arn = "arn:aws:iam::${local.account_id}:role/${local.project}-task-*"
}

# The most a task role can do, whatever the deploy writes in it.
resource "aws_iam_policy" "task_boundary" {
  name   = "${local.project}-task-boundary"
  policy = data.aws_iam_policy_document.task_boundary.json

  depends_on = [aws_budgets_budget.monthly]
}

data "aws_iam_policy_document" "task_boundary" {
  statement {
    sid = "Reports"
    actions = [
      "s3:GetObject",
      "s3:ListBucket",
      "s3:PutObject",
    ]
    resources = [
      "arn:aws:s3:::${local.project}-reports-${local.account_id}",
      "arn:aws:s3:::${local.project}-reports-${local.account_id}/*",
    ]
  }

  statement {
    sid       = "Secrets"
    actions   = ["secretsmanager:GetSecretValue"]
    resources = ["arn:aws:secretsmanager:${local.region}:${local.account_id}:secret:${local.project}/*"]
  }

  statement {
    sid = "Logs"
    actions = [
      "logs:CreateLogStream",
      "logs:PutLogEvents",
    ]
    resources = ["arn:aws:logs:${local.region}:${local.account_id}:log-group:/${local.project}/*"]
  }

  statement {
    sid       = "RegistryLogin"
    actions   = ["ecr:GetAuthorizationToken"]
    resources = ["*"]
  }

  statement {
    sid = "PullImages"
    actions = [
      "ecr:BatchCheckLayerAvailability",
      "ecr:BatchGetImage",
      "ecr:GetDownloadUrlForLayer",
    ]
    resources = [for repository in aws_ecr_repository.image : repository.arn]
  }
}
