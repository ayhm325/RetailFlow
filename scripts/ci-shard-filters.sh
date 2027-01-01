#!/usr/bin/env bash
set -euo pipefail

PROJECT=${1:-tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj}
SHARD=${2:-}
SHARD_COUNT=${3:-${RETAILFLOW_SQL_SHARD_COUNT:-8}}

if [[ ! "$SHARD_COUNT" =~ ^[1-9][0-9]*$ ]]; then
  echo "Invalid shard count: $SHARD_COUNT" >&2
  exit 2
fi

if [[ ! "$SHARD" =~ ^[1-9][0-9]*$ ]] || (( SHARD < 1 || SHARD > SHARD_COUNT )); then
  echo "Usage: $0 <integration-test-project> <shard: 1..$SHARD_COUNT> [shard-count]" >&2
  exit 2
fi

dotnet test "$PROJECT" --configuration Release --no-build --list-tests \
  --filter "FullyQualifiedName!~PublishedArtifactIntegrationTests&Category!=LiveRedis" \
  | python3 scripts/ci-test-shard-partition.py --shard "$SHARD" --shard-count "$SHARD_COUNT"
