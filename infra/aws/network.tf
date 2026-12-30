# Two public subnets, for the load balancer and the tasks, and two private ones, for the database and the broker. No NAT
# gateway, which costs more than the tasks: they have a public address to go out, and only the load balancer gets in.
resource "aws_vpc" "main" {
  cidr_block           = "10.40.0.0/16"
  enable_dns_hostnames = true

  tags = { Name = local.project }
}

resource "aws_internet_gateway" "main" {
  vpc_id = aws_vpc.main.id

  tags = { Name = local.project }
}

resource "aws_subnet" "public" {
  for_each = { a = "10.40.0.0/24", b = "10.40.1.0/24" }

  vpc_id            = aws_vpc.main.id
  availability_zone = "${local.region}${each.key}"
  cidr_block        = each.value

  tags = { Name = "${local.project}-public-${each.key}" }
}

# They stay in the VPC's main route table, which only has the local route.
resource "aws_subnet" "private" {
  for_each = { a = "10.40.10.0/24", b = "10.40.11.0/24" }

  vpc_id            = aws_vpc.main.id
  availability_zone = "${local.region}${each.key}"
  cidr_block        = each.value

  tags = { Name = "${local.project}-private-${each.key}" }
}

resource "aws_route_table" "public" {
  vpc_id = aws_vpc.main.id

  tags = { Name = "${local.project}-public" }
}

resource "aws_route" "internet" {
  route_table_id         = aws_route_table.public.id
  destination_cidr_block = "0.0.0.0/0"
  gateway_id             = aws_internet_gateway.main.id
}

resource "aws_route_table_association" "public" {
  for_each = aws_subnet.public

  subnet_id      = each.value.id
  route_table_id = aws_route_table.public.id
}
