terraform {
  required_version = "~> 1.17"

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.75"
    }
  }

  # The bucket is created by this same configuration: the first apply uses a local state (see docs/aws/README.md), which then
  # moves here. The bucket name carries the account id, so it comes from -backend-config and never from the repository.
  backend "s3" {
    key          = "bootstrap/terraform.tfstate"
    region       = "us-east-1"
    encrypt      = true
    use_lockfile = true
  }
}
