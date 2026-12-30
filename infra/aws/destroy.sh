#!/usr/bin/env bash
# Destroys everything of the session, deletes the images and looks for what still costs money. The safeguard and the
# manual destroy run this same script. -refresh=false because the role of the safeguard does not read the secrets.
# Usage, after terraform init: TF_VAR_image_tag=<any> infra/aws/destroy.sh
set -euo pipefail
# Without this, a query that fails inside $( ) below would count as "nothing left".
shopt -s inherit_errexit
cd "$(dirname "$0")"

# In two steps because the plan shows every attribute, among them the unique id of each role (AROA...), which encodes the
# account id, and the log is public. Applying a saved plan only shows the progress.
plan=$(mktemp)
destroy() {
    terraform plan -destroy -refresh=false -lock-timeout=10m -out="$plan" > /dev/null && terraform apply "$plan"
}

# A network interface may take minutes to be released, and then what depends on it fails the first time.
# If it fails twice, the images and the check below still go ahead, and the script fails at the end.
failed=0
destroy || { sleep 120; destroy; } || failed=1

# By name, as the queries below: the roles cannot list what is not the project's.
for name in api credit-migrator db-init keycloak ledger-migrator reconciliation reconciliation-migrator regulatory-worker; do
    repository=core-bancario/$name
    images=$(aws ecr list-images --repository-name "$repository" --query 'imageIds[:100]' --output json)
    if [[ $images != "[]" ]]; then
        aws ecr batch-delete-image --repository-name "$repository" --image-ids "$images" \
            --query 'length(imageIds)' --output text
    fi
done

# Straight from each service, and not from the state: a creation that was cut short may be missing there.
left=$(
    aws rds describe-db-instances --query 'DBInstances[].DBInstanceIdentifier' --output text
    aws mq list-brokers --query 'BrokerSummaries[].BrokerName' --output text
    aws elbv2 describe-load-balancers --query 'LoadBalancers[].LoadBalancerName' --output text
    aws ecs describe-clusters --clusters core-bancario --query "clusters[?status=='ACTIVE'].clusterName" --output text
    aws cloudfront list-distributions --query 'DistributionList.Items[].Id' --output text
)
left=$(grep -vxE 'None|\s*' <<< "$left" || true)

if [[ -n $left ]]; then
    printf 'Still in the account, and may cost money:\n%s\n' "$left"
    exit 1
fi

echo "Nothing left that costs money."

if [[ $failed == 1 ]]; then
    echo "But the destroy did not finish: run it again to remove the rest."
    exit 1
fi
