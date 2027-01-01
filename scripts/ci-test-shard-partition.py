#!/usr/bin/env python3
"""Create and verify a deterministic class-based partition from VSTest discovery."""

from __future__ import annotations

import argparse
import collections
import json
import os
import sys
from pathlib import Path

DEFAULT_SHARD_COUNT = int(os.environ.get("RETAILFLOW_SQL_SHARD_COUNT", "8"))
SHARD_COUNT = DEFAULT_SHARD_COUNT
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
    cls, separator, method_name = identity.rpartition(".")
    if not separator or not cls or not method_name:
        raise ValueError(f"Cannot derive a test class from discovered identity: {test_name!r}")
    return cls


def load_weights(weights_file: str | None) -> dict[str, float]:
    if not weights_file:
        return {}
    path = Path(weights_file)
    if not path.is_file():
        raise ValueError(f"Weights file not found: {weights_file}")
    raw = json.loads(path.read_text(encoding="utf-8"))
    if not isinstance(raw, dict):
        raise ValueError("Weights file must be a JSON object mapping class names to positive weights.")
    weights: dict[str, float] = {}
    for key, value in raw.items():
        if not isinstance(key, str) or not isinstance(value, (int, float)) or value <= 0:
            raise ValueError(f"Invalid weight entry: {key!r}={value!r}")
        weights[key] = float(value)
    return weights


def make_partition(
    tests: list[str],
    shard_count: int = DEFAULT_SHARD_COUNT,
    weights: dict[str, float] | None = None,
) -> list[set[str]]:
    if shard_count < 1:
        raise ValueError("Shard count must be positive.")
    classes: dict[str, int] = collections.Counter(class_name(test) for test in tests)
    if len(classes) < shard_count:
        raise ValueError(f"Need at least {shard_count} discovered test classes; found {len(classes)}.")

    weight_map = weights or {}
    partitions: list[set[str]] = [set() for _ in range(shard_count)]
    loads: list[float] = [0.0] * shard_count

    def class_weight(name: str, count: int) -> float:
        return weight_map.get(name, float(count))

    ordered = sorted(
        classes.items(),
        key=lambda item: (-class_weight(item[0], item[1]), -item[1], item[0]),
    )
    for name, count in ordered:
        shard = min(range(shard_count), key=lambda index: (loads[index], index))
        partitions[shard].add(name)
        loads[shard] += class_weight(name, count)
    return partitions


def make_filter(class_names: set[str]) -> str:
    if not class_names:
        raise ValueError("A shard cannot have an empty filter.")
    class_filter = "|".join(
        f"FullyQualifiedName~{name}." for name in sorted(class_names)
    )
    return f"({class_filter})&{EXCLUSIONS}"


def verify_partition(
    all_tests: list[str],
    shard_tests: list[list[str]],
    expected_shard_count: int | None = None,
) -> None:
    required_count = expected_shard_count if expected_shard_count is not None else len(shard_tests)
    if required_count < 1:
        raise ValueError("Expected shard count must be positive.")
    if len(shard_tests) != required_count:
        raise ValueError(f"Expected {required_count} shard lists; found {len(shard_tests)}.")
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
    parser.add_argument("--shard", type=int, help="1-based shard index.")
    parser.add_argument("--shard-count", type=int, default=DEFAULT_SHARD_COUNT)
    parser.add_argument("--weights-file", help="Optional JSON file mapping test class names to duration weights.")
    parser.add_argument("--tests-file")
    parser.add_argument("--emit-matrix-filters", metavar="OUTPUT_DIR", help="Write shard-{1..N}.filter files.")
    parser.add_argument("--verify", nargs="+", metavar="PATH", help="ALL SHARD1 [SHARD2 ...]")
    args = parser.parse_args()

    if args.shard_count < 1:
        raise ValueError("--shard-count must be positive.")

    if args.verify:
        if len(args.verify) < 2:
            parser.error("--verify requires ALL and at least one shard file.")
        all_tests = read_list(args.verify[0])
        shards = [read_list(path) for path in args.verify[1:]]
        verify_partition(all_tests, shards, expected_shard_count=len(shards))
        print(
            "Verified complete, non-overlapping discovery partition: "
            f"all={len(all_tests)}, shards={[len(shard) for shard in shards]}"
        )
        return 0

    weights = load_weights(args.weights_file)
    tests = read_list(args.tests_file) if args.tests_file else parse_discovered_tests(sys.stdin.read())
    partitions = make_partition(tests, shard_count=args.shard_count, weights=weights)

    if args.emit_matrix_filters:
        out_dir = Path(args.emit_matrix_filters)
        out_dir.mkdir(parents=True, exist_ok=True)
        for index, classes in enumerate(partitions, start=1):
            (out_dir / f"shard-{index}.filter").write_text(make_filter(classes) + "\n", encoding="utf-8")
        print(f"Emitted {args.shard_count} shard filter files into {out_dir}")
        return 0

    if args.shard is None:
        parser.error("--shard, --emit-matrix-filters, or --verify is required")
    if args.shard < 1 or args.shard > args.shard_count:
        raise ValueError(f"--shard must be between 1 and {args.shard_count}; got {args.shard}.")

    classes = partitions[args.shard - 1]
    print(make_filter(classes))
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except ValueError as error:
        print(f"Shard partition failed: {error}", file=sys.stderr)
        raise SystemExit(1)
