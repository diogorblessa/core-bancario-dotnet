# The Terraform state of this configuration and of the deploy, under a key for each one.
resource "aws_s3_bucket" "state" {
  bucket = "${local.project}-tfstate-${local.account_id}"

  lifecycle {
    prevent_destroy = true
  }

  depends_on = [aws_budgets_budget.monthly]
}

resource "aws_s3_bucket_versioning" "state" {
  bucket = aws_s3_bucket.state.id

  versioning_configuration {
    status = "Enabled"
  }

  depends_on = [aws_budgets_budget.monthly]
}

# The state of the deploy has two passwords (see teardown-role.tf), so its old versions do not stay forever.
resource "aws_s3_bucket_lifecycle_configuration" "state" {
  bucket = aws_s3_bucket.state.id

  rule {
    id     = "expire-old-deploy-states"
    status = "Enabled"

    filter {
      prefix = "aws/"
    }

    noncurrent_version_expiration {
      noncurrent_days = 7
    }
  }

  depends_on = [aws_s3_bucket_versioning.state]
}

resource "aws_s3_bucket_server_side_encryption_configuration" "state" {
  bucket = aws_s3_bucket.state.id

  rule {
    apply_server_side_encryption_by_default {
      sse_algorithm = "AES256"
    }
  }

  depends_on = [aws_budgets_budget.monthly]
}

resource "aws_s3_bucket_public_access_block" "state" {
  bucket = aws_s3_bucket.state.id

  block_public_acls       = true
  block_public_policy     = true
  ignore_public_acls      = true
  restrict_public_buckets = true

  depends_on = [aws_budgets_budget.monthly]
}
