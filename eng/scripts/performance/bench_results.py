"""Versioned result validation, summaries, and conservative comparisons."""

import hashlib
import json
import math
import random
import statistics
import tempfile
from datetime import datetime, timezone
from pathlib import Path

from jsonschema import Draft202012Validator

SCHEMA = Path(__file__).with_name("run-v1.schema.json")
SCENARIO = "android-minimal-startup"
COHORT_METRICS = ("launch_to_present", "process_pss", "managed_heap")
METRICS = {
    "launch_to_present": {
        "unit": "ns",
        "source": "Android ActivityMetricsLogger and Perfetto FrameTimeline",
        "boundary": "launchingActivity async begin to first verified visible activity buffer's actual display-frame end",
        "clock": "single Android Perfetto trace time, normalized by Trace Processor",
    },
    "launch_to_process_creation": {
        "unit": "ns",
        "source": "Android ActivityMetricsLogger and kernel task_newtask",
        "boundary": "launchingActivity async begin to verified creation of the target process task",
        "clock": "single Android Perfetto trace time, normalized by Trace Processor",
    },
    "process_pss": {
        "unit": "KiB",
        "source": "android.os.Debug.getMemoryInfo(MemoryInfo).getTotalPss() in the probe process",
        "boundary": "OS process PSS at the delayed first-window-focus checkpoint, after the managed read",
        "clock": "Android elapsedRealtimeNanos sampling interval",
    },
    "managed_heap": {
        "unit": "bytes",
        "source": "GC.GetTotalMemory(false) in the probe process",
        "boundary": "estimated managed heap excluding fragmentation, no forced GC, at the delayed first-window-focus checkpoint",
        "clock": "Android elapsedRealtimeNanos sampling interval",
    },
}


class BenchError(ValueError):
    """An actionable benchmark input or acquisition error."""


def utc_now():
    return datetime.now(timezone.utc).isoformat(timespec="microseconds")


def sha256(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def fingerprint(paths, root):
    entries = [(path.relative_to(root).as_posix(), sha256(path)) for path in sorted(paths)]
    return hashlib.sha256(json.dumps(entries, separators=(",", ":")).encode()).hexdigest()


def _unique_pairs(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise BenchError(f"duplicate JSON key {key!r}")
        result[key] = value
    return result


def _invalid_constant(value):
    raise BenchError(f"invalid JSON number {value}")


def read_json(path):
    try:
        return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=_unique_pairs,
                          parse_constant=_invalid_constant)
    except (UnicodeError, ValueError) as error:
        raise BenchError(f"{path}: {error}") from error


def validate(value, definition=None):
    schema = read_json(SCHEMA)
    if definition is not None:
        schema = {"$ref": f"#/$defs/{definition}", "$defs": schema["$defs"]}
    validator = Draft202012Validator(schema, format_checker=Draft202012Validator.FORMAT_CHECKER)
    error = next(validator.iter_errors(value), None)
    if error is not None:
        raise BenchError(f"{error.json_path}: {error.message}")
    if definition == "policy":
        for rule in value["metrics"].values():
            if not all(math.isfinite(rule[key]) for key in ("threshold", "maxDrift", "maxIntervalWidth")):
                raise BenchError("threshold, drift limit, and interval width must be finite")


def write_json(path, value):
    temp = None
    try:
        with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", dir=path.parent, delete=False) as stream:
            temp = Path(stream.name)
            json.dump(value, stream, indent=2, allow_nan=False)
            stream.write("\n")
        temp.replace(path)
    finally:
        if temp is not None:
            temp.unlink(missing_ok=True)


def reading(status, reason=None, value=None, start_ns=None, end_ns=None):
    return dict(status=status, reason=reason, value=value, startNs=start_ns, endNs=end_ns)


def empty_metrics(status, reason):
    return {name: reading(status, reason) for name in METRICS}


def attempts(result, metric):
    return [(item["ordinal"], item["metrics"][metric]["value"])
            for item in result["iterations"]
            if item["phase"] == "measured" and item["metrics"][metric]["status"] == "measured"]


def summarize(samples, attempted):
    # Quantiles use nearest rank. Require at least five expected observations above a tail.
    ordered = sorted(value for _, value in samples)
    count = len(ordered)
    outliers = []
    if count >= 8:
        lo, _, hi = statistics.quantiles(ordered, n=4, method="inclusive")
        spread = hi - lo
        outliers = [index for index, value in samples if value < lo - 1.5 * spread or value > hi + 1.5 * spread]
    tails = {f"p{p}": ordered[(p * count + 99) // 100 - 1] if (100 - p) * count >= 500 else None
             for p in (90, 95, 99)}
    return dict(valid=count, invalid=attempted - count,
                median=statistics.median(ordered) if count else None,
                mean=statistics.mean(ordered) if count else None,
                min=ordered[0] if count else None,
                max=ordered[-1] if count else None,
                sampleStdDev=statistics.stdev(ordered) if count >= 2 else None,
                flaggedOutliers=outliers, **tails)


def refresh(result):
    result["summaries"] = {name: summarize(attempts(result, name), result["options"]["iterations"])
                           for name in METRICS}
    return result


def _validate_run(result):
    validate(result)
    if result["metricDefinitions"] != METRICS:
        raise BenchError("metric definitions do not match the v1 measurement contract")
    _time(result["startedUtc"])
    options = result["options"]
    if len(result["iterations"]) != options["warmups"] + options["iterations"]:
        raise BenchError("attempt count does not match the predeclared run options")
    if result["policy"] is not None:
        validate(result["policy"], "policy")
    traces = set()
    for index, item in enumerate(result["iterations"], 1):
        phase = "warmup" if index <= options["warmups"] else "measured"
        if item["ordinal"] != index or item["phase"] != phase or item["directory"] != f"attempt-{index:04}":
            raise BenchError("attempt ordinals, phases, and artifact paths must match execution order")
        start, end = item["startedUtc"], item["endedUtc"]
        if (start is None) != (end is None):
            raise BenchError(f"attempt {index} must have both acquisition timestamps or neither")
        if start is not None:
            _time(start)
            _time(end)
        trace = item["traceSha256"]
        if trace is not None and trace in traces:
            raise BenchError("a trace cannot be reused for another attempt")
        traces.add(trace)
        reviewed = item["review"]
        if reviewed is not None and (trace is None or reviewed["traceSha256"] != trace
                                     or item["querySha256"] is None or end is None):
            raise BenchError(f"attempt {index} has an invalid presentation review")
        if reviewed is not None:
            _time(reviewed["reviewedUtc"])
        if item["metrics"]["launch_to_present"]["status"] == "measured" and reviewed is None:
            raise BenchError(f"attempt {index} has no review tied to the measured trace")
        for name, sample in item["metrics"].items():
            start_ns, end_ns = sample["startNs"], sample["endNs"]
            if sample["status"] == "measured":
                if (start is None or not item["buildVerified"] or not item["pid"]
                        or start_ns is None or end_ns is None or end_ns < start_ns):
                    raise BenchError(f"attempt {index} {name} has no valid sampling interval")
                if name.startswith("launch_to_") and sample["value"] != end_ns - start_ns:
                    raise BenchError(f"attempt {index} {name} does not match its endpoints")
                if name in ("managed_heap", "process_pss") and (
                        item["checkpointTriggerNs"] is None or start_ns < item["checkpointTriggerNs"]):
                    raise BenchError(f"attempt {index} {name} precedes its checkpoint trigger")
    if result["endedUtc"] is not None:
        _time(result["endedUtc"])
    start_tick, end_tick = result["startedMonotonicNs"], result["endedMonotonicNs"]
    if (result["endedUtc"] is None) != (end_tick is None) or (end_tick is not None and end_tick < start_tick):
        raise BenchError("run monotonic timestamps are not ordered")
    summaries = refresh({**result})["summaries"]
    if result["summaries"] != summaries:
        raise BenchError("stored summaries do not match the raw attempts")


def _time(value):
    try:
        parsed = datetime.fromisoformat(value)
    except ValueError as error:
        raise BenchError(f"invalid timestamp {value!r}") from error
    if parsed.utcoffset() != timezone.utc.utcoffset(None):
        raise BenchError(f"expected a UTC timestamp: {value!r}")
    return parsed


def load_run(path):
    result = read_json(path)
    _validate_run(result)
    return result


def save_run(path, result):
    refresh(result)
    _validate_run(result)
    write_json(path, result)


def _context(result):
    build = result["build"]
    return {
        "scenario": result["scenario"],
        "scenarioVersion": result["scenarioVersion"],
        "metricDefinitions": result["metricDefinitions"],
        "workload": {key: value for key, value in result["options"].items() if key != "iterations"},
        **{f"device.{key}": result["device"].get(key)
           for key in ("id", "kind", "model", "abi", "apiLevel", "fingerprint", "display")},
        **{f"collector.{key}": result["collector"].get(key)
           for key in ("mode", "sourceSha256", "traceProcessor", "perfetto", "adb", "python",
                       "schemaValidator", "diagnosticAttach", "runtimeSuspended")},
        **{f"build.{key}": build[key] for key in ("probeSha256", "sdk", "workloadSha256", "runtimeSha256", "rid")},
        **{f"build.settings.{key}": value for key, value in build["settings"].items()},
        **{f"runtime.{key}": result["runtime"].get(key) for key in ("framework", "arch", "debuggerAttached")},
        **{f"conditions.{key}": result["conditions"].get(key)
           for key in ("protocol", "deployment", "compilation", "thermalStart", "thermalEnd", "powerStart", "powerEnd")},
    }


def compatibility(left, right):
    known, unknown = [], []
    a, b = _context(left), _context(right)
    for key in sorted(a.keys() | b.keys()):
        x, y = a.get(key), b.get(key)
        if any(value is None or value in ("unknown", "") for value in (x, y)):
            unknown.append(f"{key} is unknown")
        elif x != y:
            if isinstance(x, (dict, list)):
                known.append(f"{key} differs")
            else:
                known.append(f"{key} differs ({x!r} vs {y!r})")
    return known, unknown


def _lag_one(values):
    if len(set(values)) < 2:
        return None
    try:
        return statistics.correlation(values[:-1], values[1:])
    except statistics.StatisticsError:
        return None


def bootstrap(baseline, current, seed, resamples, relative):
    """Independent percentile bootstrap of median differences, with a pinned Python PRNG API."""
    generator = random.Random(seed)
    output = []
    for _ in range(resamples):
        a = statistics.median(generator.choices(baseline, k=len(baseline)))
        b = statistics.median(generator.choices(current, k=len(current)))
        if relative and a == 0:
            return None
        output.append(100 * (b - a) / a if relative else b - a)
    output.sort()
    return output[math.floor(0.025 * (resamples - 1))], output[math.ceil(0.975 * (resamples - 1))]


def compare(baseline, current, control=None):
    incompatible, unknown = compatibility(baseline, current)
    policy = baseline["policy"]
    design = []
    if baseline["id"] == current["id"]:
        design.append("baseline and current must be separately captured")
    if baseline["build"]["dirty"] or current["build"]["dirty"]:
        design.append("dirty checkout prevents attribution to a committed revision")
    if baseline["runtime"]["debuggerAttached"] or current["runtime"]["debuggerAttached"]:
        design.append("a debugger was attached")
    if policy is None or policy != current["policy"]:
        design.append("both runs must declare the same decision policy before capture")
    if control is None:
        design.append("a trailing same-APK baseline control is required to assess temporal drift")
    else:
        control_known, control_unknown = compatibility(baseline, control)
        design.extend(f"control: {reason}" for reason in control_known + control_unknown)
        if (control["id"] in (baseline["id"], current["id"]) or control["policy"] != policy
                or control["build"]["apkSha256"] != baseline["build"]["apkSha256"]
                or control["build"]["commit"] != baseline["build"]["commit"]):
            design.append("control must be a separate run of the baseline APK under the same policy")
        all_runs = baseline, current, control
        if any(run["conditions"]["thermalStart"] != run["conditions"]["thermalEnd"]
               or run["conditions"]["powerStart"] != run["conditions"]["powerEnd"] for run in all_runs):
            design.append("thermal or charging state changed within a run")
        if any(run["conditions"]["thermalStart"] != "0" or run["conditions"]["thermalEnd"] != "0" for run in all_runs):
            design.append("no-throttle thermal status was not verified in all runs")
        clock_ids = {run["hostClockId"] for run in all_runs}
        if any(run["endedMonotonicNs"] is None for run in all_runs):
            design.append("all captures must have finished")
        elif len(clock_ids) != 1 or None in clock_ids:
            design.append("run gaps require one verified host boot clock")
        else:
            gaps = [b["startedMonotonicNs"] - a["endedMonotonicNs"]
                    for a, b in zip(all_runs, all_runs[1:])]
            if any(gap < 0 or (policy is not None and gap > policy["maxGapSeconds"] * 1_000_000_000) for gap in gaps):
                design.append("runs did not follow the required baseline/current/control order and gap")
        groups = [set(item["traceSha256"] for item in run["iterations"] if item["traceSha256"] is not None)
                  for run in all_runs]
        if any(groups[a] & groups[b] for a, b in ((0, 1), (0, 2), (1, 2))):
            design.append("runs share raw traces")

    compared = {}
    for metric, definition in METRICS.items():
        b = baseline["summaries"][metric]
        c = current["summaries"][metric]
        result = dict(unit=definition["unit"], baseline=b, current=c, delta=None, percent=None, interval=None,
                      status="incompatible" if incompatible else "inconclusive",
                      reasons=incompatible + unknown)
        compared[metric] = result
        if incompatible or unknown:
            continue
        if b["median"] is not None and c["median"] is not None:
            result["delta"] = c["median"] - b["median"]
            result["percent"] = None if b["median"] == 0 else 100 * result["delta"] / b["median"]
        result["reasons"].extend(design)
        rule = policy["metrics"].get(metric) if policy is not None else None
        if rule is None:
            result["reasons"].append("metric has no predeclared decision threshold")
        if result["reasons"]:
            continue

        assert control is not None
        samples = [[value for _, value in attempts(run, metric)] for run in (baseline, current, control)]
        if any(len(values) < policy["minSamples"] for values in samples):
            result["reasons"].append("insufficient valid measurements in baseline, current, or control")
        if any(run["summaries"][metric]["invalid"] for run in (baseline, current, control)):
            result["reasons"].append("invalid attempts may bias the comparison")
        if result["reasons"]:
            continue
        for values in samples:
            half = len(values) // 2
            if abs(statistics.median(values[:half]) - statistics.median(values[-half:])) > rule["maxDrift"]:
                result["reasons"].append("within-run median drift exceeds the predeclared limit")
                break
        if abs(statistics.median(samples[0]) - statistics.median(samples[2])) > rule["maxDrift"]:
            result["reasons"].append("same-APK control drift exceeds the predeclared limit")
        correlations = [_lag_one(values) for values in samples]
        if any(value is None or abs(value) > policy["maxLag1"] for value in correlations):
            result["reasons"].append("serial-dependence check failed or was undefined")
        if result["reasons"]:
            continue

        relative = rule["scale"] == "percent"
        interval = bootstrap(*samples[:2], policy["seed"], policy["resamples"], relative)
        if interval is None:
            result["reasons"].append("percentage interval is undefined for a zero resampled baseline")
            continue
        lo, hi = interval if rule["direction"] == "higher" else (-interval[1], -interval[0])
        result["interval"] = dict(lower=lo, upper=hi, scale=rule["scale"], coverage=0.95)
        if hi <= lo or hi - lo > rule["maxIntervalWidth"]:
            result["reasons"].append("uncertainty interval is degenerate or wider than the predeclared precision limit")
        elif lo > rule["threshold"]:
            result["status"] = "regression"
        elif hi < rule["threshold"]:
            result["status"] = "no material regression"
        else:
            result["reasons"].append("uncertainty interval reaches or crosses the adverse threshold")
    return compared
