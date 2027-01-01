import importlib.util
import json
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).parents[1] / "ci-test-shard-partition.py"
SPEC = importlib.util.spec_from_file_location("ci_test_shard_partition", SCRIPT)
assert SPEC and SPEC.loader
PARTITION = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(PARTITION)


class CiTestShardPartitionTests(unittest.TestCase):
    def test_parse_discovery_preserves_parameterized_cases(self):
        output = """Test run for test.dll
The following Tests are available:
    RetailFlow.Tests.AlphaTests.HasValue(value: 1)
    RetailFlow.Tests.AlphaTests.HasValue(value: 2)
    RetailFlow.Tests.BetaTests.Saves
"""

        tests = PARTITION.parse_discovered_tests(output)

        self.assertEqual(3, len(tests))
        self.assertEqual("RetailFlow.Tests.AlphaTests", PARTITION.class_name(tests[0]))
        self.assertNotEqual(tests[0], tests[1])

    def test_partition_is_stable_and_keeps_each_class_together_for_three_and_eight_shards(self):
        tests = [f"Tests.Class{i}Tests.Case1" for i in range(12)]
        tests.extend(["Tests.Class0Tests.Case2", "Tests.Class0Tests.Case3"])

        for shard_count in (3, 8):
            first = PARTITION.make_partition(tests, shard_count=shard_count)
            second = PARTITION.make_partition(tests, shard_count=shard_count)

            self.assertEqual(first, second)
            self.assertEqual(shard_count, len(first))
            self.assertTrue(all(first))
            all_classes = set().union(*first)
            self.assertEqual({PARTITION.class_name(test) for test in tests}, all_classes)
            self.assertEqual(sum(map(len, first)), len(all_classes))

    def test_partition_balances_by_duration_weights(self):
        tests = [
            "Tests.SlowTests.One",
            "Tests.FastATests.One",
            "Tests.FastBTests.One",
            "Tests.FastCTests.One",
        ]
        weights = {
            "Tests.SlowTests": 100.0,
            "Tests.FastATests": 40.0,
            "Tests.FastBTests": 35.0,
            "Tests.FastCTests": 25.0,
        }

        partitions = PARTITION.make_partition(tests, shard_count=2, weights=weights)

        self.assertEqual({"Tests.SlowTests"}, partitions[0])
        self.assertEqual({"Tests.FastATests", "Tests.FastBTests", "Tests.FastCTests"}, partitions[1])

    def test_load_weights_reads_json_and_rejects_invalid_values(self):
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "weights.json"
            path.write_text(json.dumps({"Tests.ATests": 12.5}), encoding="utf-8")
            self.assertEqual({"Tests.ATests": 12.5}, PARTITION.load_weights(str(path)))

            path.write_text(json.dumps({"Tests.ATests": 0}), encoding="utf-8")
            with self.assertRaisesRegex(ValueError, "Invalid weight entry"):
                PARTITION.load_weights(str(path))

    def test_partition_verification_detects_missing_and_duplicate_cases(self):
        all_tests = ["Tests.ATests.One", "Tests.BTests.One", "Tests.CTests.One"]

        with self.assertRaisesRegex(ValueError, "exactly match"):
            PARTITION.verify_partition(all_tests, [[all_tests[0]], [all_tests[0]], [all_tests[2]]])

    def test_partition_verification_rejects_empty_shard(self):
        with self.assertRaisesRegex(ValueError, "Every configured shard"):
            PARTITION.verify_partition(["Tests.ATests.One"], [["Tests.ATests.One"], [], ["Tests.ATests.One"]])

    def test_filter_keeps_dedicated_test_suites_excluded(self):
        filter_value = PARTITION.make_filter({"Tests.ATests"})

        self.assertIn("FullyQualifiedName!~PublishedArtifactIntegrationTests", filter_value)
        self.assertIn("Category!=LiveRedis", filter_value)


if __name__ == "__main__":
    unittest.main()
