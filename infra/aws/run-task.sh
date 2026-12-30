#!/usr/bin/env bash
# Runs one of the jobs of ecs-tasks.tf to the end, and fails if it fails.
# Usage: TASK_NETWORK=<output task_network> run-task.sh <name> [arguments of the container, without spaces inside]
set -euo pipefail

name=$1
shift

overrides=$(jq -cn --arg name "$name" --arg arguments "$*" \
    '{containerOverrides: [{name: $name} + if $arguments == "" then {} else {command: ($arguments | split(" "))} end]}')

task=$(aws ecs run-task --cluster core-bancario --task-definition "core-bancario-$name" --launch-type FARGATE \
    --network-configuration "$TASK_NETWORK" --overrides "$overrides" --query 'tasks[0].taskArn' --output text)

aws ecs wait tasks-stopped --cluster core-bancario --tasks "$task"

read -r exit_code reason < <(aws ecs describe-tasks --cluster core-bancario --tasks "$task" \
    --query 'tasks[0].[containers[0].exitCode, stoppedReason]' --output text)
echo "$name: exit code $exit_code ($reason)"

# The log of the container stays in CloudWatch: the log of this repository's workflows is public.
[[ $exit_code == 0 ]]
