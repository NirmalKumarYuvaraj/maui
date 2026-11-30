"""Host-only tests. Fixture traces are not benchmark evidence."""

import subprocess
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

from bench_android import ASSEMBLIES, accept_presentation, ingest_capture, ingest_trace, new_attempt
from bench_results import (METRICS, SCENARIO, BenchError, bootstrap, compare, load_run, reading,
                           refresh, save_run, sha256, summarize)
from maui_perf import CommandError, command

DAY = "2026-01-01"
BASE_VALUES = [99, 101, 104, 101, 98, 102, 99, 103, 99, 100, 103, 98, 102, 100, 101, 97]
HASH = "a" * 64
BUILD = dict(id="a" * 32, commit="b" * 40, branch="main", dirty=False, repositoryVersion="11.0.30",
             sdk="11.0.100", workloadSha256=HASH, apkSha256=HASH, probeSha256=HASH, runtimeSha256=HASH, rid="android-arm64",
             settings=dict(configuration="Release", tfm="net11.0-android", runtime="CoreCLR",
                           fastDeployment=False, hotReload=False, readyToRun=True, trimmed=True, monoAot="not applicable"))
POLICY = dict(version=1, minSamples=10, maxLag1=0.5, maxGapSeconds=60, resamples=2000, seed=100,
              independenceEvidence="synthetic host test only",
              metrics={"process_pss": dict(direction="higher", scale="absolute", threshold=10,
                                           maxDrift=4, maxIntervalWidth=12)})


def fixture(identifier, values):
    start = f"{DAY}T00:0{identifier}:00Z"
    end = f"{DAY}T00:0{identifier}:10Z"
    items = []
    for ordinal, value in enumerate(values, 1):
        item = new_attempt(ordinal, False)
        item.update(startedUtc=start, endedUtc=start, captureStatus="captured", captureReason=None,
                    traceSha256=f"{identifier * 1000 + ordinal:064x}", buildVerified=True,
                    pid=123, checkpointTriggerNs=5)
        item["metrics"]["process_pss"] = reading("measured", value=value, start_ns=20, end_ns=21)
        items.append(item)
    return refresh(dict(
        schemaVersion=1, id=f"{identifier:032x}", scenario=SCENARIO, scenarioVersion=1,
        startedUtc=start, endedUtc=end, startedMonotonicNs=60_000_000_000 * identifier,
        endedMonotonicNs=60_000_000_000 * identifier + 10_000_000_000, hostClockId=HASH,
        options=dict(iterations=len(values), warmups=0, checkpointDelayMs=2000,
            betweenAttemptsMs=1000, attemptTimeoutSeconds=90, launchState="cold-process; OS and app caches not reset"),
        build=BUILD.copy(),
        device=dict(id="test-fixture", kind="physical", model="fixture", abi="arm64-v8a",
                    apiLevel=37, fingerprint="fixture-build", display="fixture-display"),
        collector=dict(mode="perfetto-winscope-active-v1", sourceSha256=HASH, traceProcessor="fixture",
                       perfetto="fixture", adb="fixture", python="fixture", schemaValidator="fixture",
                       diagnosticAttach=False, runtimeSuspended=False),
        runtime=dict(framework=".NET 11.0.0", arch="Arm64", debuggerAttached=False),
        conditions=dict(protocol="fixture", deployment="adb install -r once per run; app data retained",
                        compilation="Android defaults; profiles not reset or manually compiled",
                        thermalStart="0", thermalEnd="0", powerStart="usb", powerEnd="usb"),
        policy={**POLICY, "metrics": {"process_pss": POLICY["metrics"]["process_pss"].copy()}},
        setup=dict(status="ready", reason=None), metricDefinitions=METRICS, iterations=items))


class BenchResultsTests(unittest.TestCase):
    def test_round_trip_and_reject_unmeasured_number(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "run.json"
            run = fixture(1, [0, 7])
            save_run(path, run)
            self.assertEqual(load_run(path), run)
            self.assertEqual(run["summaries"]["process_pss"]["min"], 0)
            run["iterations"][0]["metrics"]["managed_heap"]["value"] = 0
            with self.assertRaises(BenchError):
                save_run(path, run)

    def test_rejects_present_measurement_without_trace_review(self):
        with tempfile.TemporaryDirectory() as folder:
            run = fixture(1, [12])
            run["iterations"][0]["metrics"]["launch_to_present"] = reading("measured", value=2, start_ns=5, end_ns=7)
            with self.assertRaisesRegex(BenchError, "no review"):
                save_run(Path(folder) / "run.json", run)

    def test_flags_outlier_without_excluding_and_omits_small_sample_tails(self):
        summary = summarize(list(enumerate([2, 2, 3, 3, 4, 4, 5, 6, 100])), 10)
        self.assertEqual((summary["valid"], summary["invalid"], summary["median"], summary["max"]), (9, 1, 4, 100))
        self.assertEqual(summary["flaggedOutliers"], [8])
        self.assertIsNone(summary["p90"])

    def test_adverse_direction_and_interval_decisions(self):
        baseline, control = fixture(1, BASE_VALUES), fixture(3, BASE_VALUES)
        high = fixture(2, [value + 20 for value in BASE_VALUES])
        small = fixture(2, [value + 2 for value in BASE_VALUES])
        self.assertEqual(compare(baseline, high, control)["process_pss"]["status"], "regression")
        self.assertEqual(compare(baseline, small, control)["process_pss"]["status"], "no material regression")
        low = fixture(2, [value - 20 for value in BASE_VALUES])
        for run in (baseline, low, control):
            run["policy"]["metrics"]["process_pss"]["direction"] = "lower"
        result = compare(baseline, low, control)["process_pss"]
        self.assertEqual((result["status"], result["delta"]), ("regression", -20))

    def test_zero_baseline_or_too_few_samples_is_not_a_decision(self):
        baseline, current, control = fixture(1, [0, 0]), fixture(2, [2, 4]), fixture(3, [0, 0])
        result = compare(baseline, current, control)["process_pss"]
        self.assertIsNone(result["percent"])
        self.assertEqual((result["delta"], result["status"]), (3, "inconclusive"))
        self.assertIsNone(bootstrap([0, 0], [1, 1], 100, 2000, relative=True))

    def test_missing_context_and_known_mismatch_stay_distinct(self):
        baseline, current = fixture(1, BASE_VALUES), fixture(2, BASE_VALUES)
        current["device"]["fingerprint"] = None
        self.assertEqual(compare(baseline, current)["process_pss"]["status"], "inconclusive")
        current["device"]["kind"] = "emulator"
        result = compare(baseline, current)["process_pss"]
        self.assertEqual(result["status"], "incompatible")
        self.assertTrue(any("device.fingerprint" in reason for reason in result["reasons"]))
        self.assertTrue(any("device.kind" in reason for reason in result["reasons"]))

    def test_same_apk_control_drift_blocks_a_regression_call(self):
        baseline = fixture(1, BASE_VALUES)
        current = fixture(2, [value + 30 for value in BASE_VALUES])
        control = fixture(3, [value + 15 for value in BASE_VALUES])
        result = compare(baseline, current, control)["process_pss"]
        self.assertEqual(result["status"], "inconclusive")
        self.assertTrue(any("control drift" in reason for reason in result["reasons"]))


class AndroidEvidenceTests(unittest.TestCase):
    def setUp(self):
        self.workspace = tempfile.TemporaryDirectory()
        self.addCleanup(self.workspace.cleanup)
        self.directory = Path(self.workspace.name)
        self.capture_id = "1" * 32
        self.attempt = new_attempt(1, False)

    def put(self, name, content):
        (self.directory / name).write_text(content, encoding="utf-8")

    def prepare_capture(self, pss="1280", reason="none"):
        self.put("capture.txt", f"status=captured_for_review\nlaunch_exit=0\nobserved_pid=123\n"
                 f"run_id={self.capture_id}\ninstalled_apk_sha256={HASH}\n")
        self.put("launch.txt", "before_launch_pid=none\nStatus: ok\n")
        process = f"run={self.capture_id} pid=123"
        assemblies = [f"assembly {process} name={name} version=1.0 mvid=00000000-0000-0000-0000-000000000001 "
                      "informational_version=fixture" for name in sorted(ASSEMBLIES)]
        checkpoint = (f"checkpoint {process} trigger_ns=10 delay_ms=2000 managed_start_ns=30 managed_end_ns=31 "
                      f"managed_bytes=0 pss_start_ns=32 pss_end_ns=33 pss_reason={reason} pss_kib={pss}")
        self.put("checkpoint.log", "\n".join([checkpoint, f"build {process} id={BUILD['id']}", *assemblies]))
        self.put("startup.pftrace", "fixture only")
        ingest_capture(self.attempt, self.directory, BUILD, 2000, 0)

    def put_query(self, candidate="needs_visibility_review", checkpoint=29, losses=""):
        self.put("candidates.csv",
                 "startup_id,startup_type,launch_ts_ns,pid,upid,app_slice_id,display_slice_id,"
                 "display_process,display_end_ts_ns,candidate_status\n"
                 f"1,cold,1,123,6,2,3,surfaceflinger,20,{candidate}\n\n"
                 f"pid,upid,ts_ns,dur_ns,name\n123,6,{checkpoint},5,MauiStartupProbe.MemoryCheckpoint\n\n"
                 f"name,idx,severity,value\n{losses}\n"
                 f"window_snapshots,layer_snapshots,trace_problems\n1,1,{int(bool(losses))}\n\n"
                 "process_launch_id,pid,upid,process_start_ts_ns\n1,123,6,3\n")

    def test_os_unsupported_does_not_erase_zero_managed_sample(self):
        self.prepare_capture("null", "permission_denied")
        sample = self.attempt["metrics"]
        self.assertEqual(sample["process_pss"]["status"], "unavailable")
        self.assertEqual((sample["managed_heap"]["status"], sample["managed_heap"]["value"]), ("measured", 0))

    def test_verified_selection_derives_duration_not_renderer_or_host_time(self):
        self.prepare_capture()
        self.put_query()
        ingest_trace(self.attempt, self.directory)
        self.assertIsNone(self.attempt["metrics"]["launch_to_present"]["value"])
        self.assertEqual(self.attempt["metrics"]["launch_to_process_creation"]["value"], 2)
        accept_presentation(self.attempt, self.directory, 2, 3, "Fixture: visible app layer on display")
        self.assertEqual(self.attempt["metrics"]["launch_to_present"]["value"], 19)
        self.assertIs(self.attempt["review"]["checkpointAfterPresentation"], True)

    def test_unaligned_memory_clock_remains_unknown(self):
        self.prepare_capture()
        self.put_query(checkpoint=40)
        ingest_trace(self.attempt, self.directory)
        accept_presentation(self.attempt, self.directory, 2, 3, "Fixture: visible app layer on display")
        self.assertIsNone(self.attempt["review"]["checkpointAfterPresentation"])

    def test_dropped_frame_and_trace_loss_never_produce_startup_time(self):
        self.prepare_capture()
        self.put_query(candidate="dropped")
        ingest_trace(self.attempt, self.directory)
        with self.assertRaises(BenchError):
            accept_presentation(self.attempt, self.directory, 2, 3, "Fixture: visible app layer on display")
        self.put_query(losses="event_loss,0,data_loss,1\n")
        ingest_trace(self.attempt, self.directory)
        self.assertEqual(self.attempt["metrics"]["launch_to_present"]["status"], "failed")

    def test_review_rejects_changed_trace(self):
        self.prepare_capture()
        self.put_query()
        ingest_trace(self.attempt, self.directory)
        self.put("startup.pftrace", "modified fixture")
        self.assertNotEqual(sha256(self.directory / "startup.pftrace"), self.attempt["traceSha256"])
        with self.assertRaisesRegex(BenchError, "changed"):
            accept_presentation(self.attempt, self.directory, 2, 3, "Fixture: visible app layer on display")

    def test_missing_device_and_collector_status_are_explicit(self):
        self.put("capture.txt", f"status=unavailable\nreason=ADB disconnected\nrun_id={self.capture_id}\n")
        ingest_capture(self.attempt, self.directory, BUILD, 2000, 1)
        self.assertEqual(self.attempt["metrics"]["launch_to_present"]["status"], "unavailable")
        self.assertEqual(self.attempt["metrics"]["managed_heap"]["status"], "not_run")
        with patch("maui_perf.subprocess.run", side_effect=FileNotFoundError):
            with self.assertRaises(CommandError) as error:
                command(["trace_processor"], self.directory / "command.log")
            self.assertEqual(error.exception.status, "unavailable")
        with patch("maui_perf.subprocess.run", side_effect=subprocess.TimeoutExpired("bash", 90)):
            with self.assertRaises(CommandError) as error:
                command(["bash"], self.directory / "command.log", timeout=90)
            self.assertEqual(error.exception.status, "failed")
