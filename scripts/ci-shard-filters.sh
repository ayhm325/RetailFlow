#!/usr/bin/env bash
set -euo pipefail

PROJECT=${1:-tests/RetailFlow.Api.IntegrationTests/RetailFlow.Api.IntegrationTests.csproj}
SHARD=${2:-}

if [[ ! "$SHARD" =~ ^[123]$ ]]; then
  echo "Usage: $0 <integration-test-project> <shard: 1|2|3>" >&2
  exit 2
fi

dotnet test "$PROJECT" --configuration Release --no-build --list-tests \
  --filter "FullyQualifiedName!~PublishedArtifactIntegrationTests&Category!=LiveRedis" \
  | python3 scripts/ci-test-shard-partition.py --shard "$SHARD"
