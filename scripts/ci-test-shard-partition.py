#!/usr/bin/env python3
"""Create and verify a deterministic class-based partition from VSTest discovery."""

from __future__ import annotations

import argparse
import collections
import sys
from pathlib import Path

SHARD_COUNT = 3
EXCLUSIONS = "FullyQualifiedName!~PublishedArtifactIntegrationTests&Category!=LiveRedis"


def parse_discovered_tests(output: str) -> list[str]:
    marker = "The following Tests are available:"
    lines = output.splitlines()
    try:
        start = lines.index(marker) + 1
    except ValueError as exc:
        raise ValueError("VSTest discovery did not return its test list header.") from exc

    tests: list[str] = []
    for line in lines[start:]:
        if not line[:1].isspace():
            break
        test_name = line.strip()
        if test_name:
            tests.append(test_name)
    if not tests:
        raise ValueError("VSTest discovery returned no eligible tests.")
    return tests


def class_name(test_name: str) -> str:
    # xUnit appends parameter values to display names. The class/method identity
    # is the fully qualified name before that display-only suffix.
    identity = test_name.split("(", 1)[0].strip()
    class_name, separator, method_name = identity.rpartition(".")
    if not separator or not class_name or not method_name:
        raise ValueError(f"Cannot derive a test class from discovered identity: {test_name!r}")
    return class_name


def make_partition(tests: list[str], shard_count: int = SHARD_COUNT) -> list[set[str]]:
    if shard_count < 1:
        raise ValueError("Shard count must be positive.")
    classes: dict[str, int] = collections.Counter(class_name(test) for test in tests)
    if len(classes) < shard_count:
        raise ValueError(f"Need at least {shard_count} discovered test classes; found {len(classes)}.")

    partitions = [set() for _ in range(shard_count)]
    loads = [0] * shard_count
    for name, count in sorted(classes.items(), key=lambda item: (-item[1], item[0])):
        shard = min(range(shard_count), key=lambda index: (loads[index], index))
        partitions[shard].add(name)
        loads[shard] += count
    return partitions


def make_filter(class_names: set[str]) -> str:
    if not class_names:
        raise ValueError("A shard cannot have an empty filter.")
    class_filter = "|".join(
        f"FullyQualifiedName~{name}." for name in sorted(class_names)
    )
    return f"({class_filter})&{EXCLUSIONS}"


def verify_partition(all_tests: list[str], shard_tests: list[list[str]]) -> None:
    if len(shard_tests) != SHARD_COUNT:
        raise ValueError(f"Expected {SHARD_COUNT} shard lists; found {len(shard_tests)}.")
    if any(not shard for shard in shard_tests):
        raise ValueError("Every configured shard must contain discovered tests.")
    expected = collections.Counter(all_tests)
    actual = collections.Counter(test for shard in shard_tests for test in shard)
    if actual != expected:
        missing = list((expected - actual).elements())
        unexpected_or_duplicated = list((actual - expected).elements())
        raise ValueError(
            "Shard discovery does not exactly match the eligible population; "
            f"missing={missing[:10]!r}, duplicate_or_unexpected={unexpected_or_duplicated[:10]!r}."
        )


def read_list(path: str) -> list[str]:
    return [line.strip() for line in Path(path).read_text(encoding="utf-8").splitlines() if line.strip()]


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--shard", choices=("1", "2", "3"))
    parser.add_argument("--tests-file")
    parser.add_argument("--verify", nargs=4, metavar=("ALL", "SHARD1", "SHARD2", "SHARD3"))
    args = parser.parse_args()

    if args.verify:
        all_tests = read_list(args.verify[0])
        shards = [read_list(path) for path in args.verify[1:]]
        verify_partition(all_tests, shards)
        print(
            "Verified complete, non-overlapping discovery partition: "
            f"all={len(all_tests)}, shards={[len(shard) for shard in shards]}"
        )
        return 0

    if not args.shard:
        parser.error("--shard or --verify is required")

    tests = read_list(args.tests_file) if args.tests_file else parse_discovered_tests(sys.stdin.read())
    partitions = make_partition(tests)
    classes = partitions[int(args.shard) - 1]
    print(make_filter(classes))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except ValueError as error:
        print(f"Shard partition failed: {error}", file=sys.stderr)
        raise SystemExit(1)
