resource "aws_db_subnet_group" "main" {
  name       = "${local.project}-db"
  subnet_ids = [for subnet in aws_subnet.private : subnet.id]
}

# The four databases are created by the db-init task. No backup and no final snapshot: the data is generated again.
resource "aws_db_instance" "main" {
  identifier     = "${local.project}-db"
  engine         = "sqlserver-ex"
  engine_version = "17.00.5065.9.v1"
  license_model  = "license-included"
  instance_class = "db.t3.micro"

  allocated_storage = 20
  storage_type      = "gp3"
  storage_encrypted = true

  username            = "dbadmin"
  password_wo         = local.passwords["db-master"]
  password_wo_version = 1

  db_subnet_group_name   = aws_db_subnet_group.main.name
  vpc_security_group_ids = [aws_security_group.this["rds"].id]
  publicly_accessible    = false

  auto_minor_version_upgrade = false
  backup_retention_period    = 0
  skip_final_snapshot        = true
}
