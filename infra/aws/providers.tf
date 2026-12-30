# The whole system for one session of a few hours: applied, shown and destroyed. The names start with the project's and
# everything carries the Project tag, because that is all the roles of infra/bootstrap can touch.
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

  public_url = "https://${aws_cloudfront_distribution.main.domain_name}"
}
