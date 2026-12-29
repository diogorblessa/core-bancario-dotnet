provider "aws" {
  region = "us-east-1"

  default_tags {
    tags = {
      Project = local.project
    }
  }
}

data "aws_caller_identity" "current" {}

data "aws_region" "current" {}

locals {
  project    = "core-bancario"
  account_id = data.aws_caller_identity.current.account_id
  region     = data.aws_region.current.region
}
