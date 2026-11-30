"""Android trace and checkpoint ingestion. No device I/O is performed here."""

import csv
import re
from pathlib import Path

from bench_results import BenchError, empty_metrics, reading, sha256, utc_now

ASSEMBLIES = {"Maui.Controls.Sample.StartupProbe", "Microsoft.Maui", "Microsoft.Maui.Controls", "Microsoft.Maui.Controls.Xaml"}
NO_RUNTIME = dict(framework=None, arch=None, debuggerAttached=None)


def text(path):
    return path.read_text(encoding="utf-8", errors="replace") if path.is_file() else ""


def metadata(path):
    return dict(line.split("=", 1) for line in text(path).splitlines() if "=" in line)


def number(value):
    if value is None or not re.fullmatch(r"[0-9]{1,19}", value):
        return None
    parsed = int(value)
    return parsed if parsed <= (1 << 63) - 1 else None


def number_fields(line):
    return dict(re.findall(r"([a-z_]+)=([^ ]+)", line))


def new_attempt(ordinal, warmup):
    return dict(ordinal=ordinal, phase="warmup" if warmup else "measured", directory=f"attempt-{ordinal:04}",
                startedUtc=None, endedUtc=None, captureStatus="not_run", captureReason="not attempted",
                captureId=None, pid=None, buildVerified=False, checkpointTriggerNs=None, runtime=NO_RUNTIME.copy(),
                assemblies={}, traceSha256=None, querySha256=None, review=None,
                metrics=empty_metrics("not_run", "not attempted"))


def _for_process(log, kind, capture_id, pid):
    prefix = f"{kind} run={capture_id} pid={pid} "
    return [line.split(prefix, 1)[1] for line in log.splitlines() if prefix in line]


def _ingest_checkpoint(attempt, log, delay):
    metrics = attempt["metrics"]
    lines = _for_process(log, "checkpoint", attempt["captureId"], attempt["pid"])
    if len(lines) != 1:
        failures = [line.partition("reason=")[2] for line in log.splitlines()
                    if f"checkpoint_failed run={attempt['captureId']} " in line]
        reason = (failures[0] if len(failures) == 1 and failures[0]
                  else "no uniquely correlated checkpoint for the observed process")
        for name in ("managed_heap", "process_pss"):
            metrics[name] = reading("failed", reason)
        return
    fields = number_fields(lines[0])
    keys = ("trigger_ns", "managed_start_ns", "managed_end_ns", "pss_start_ns", "pss_end_ns")
    bounds = [number(fields.get(key)) for key in keys]
    if (None in bounds or bounds != sorted(bounds) or number(fields.get("delay_ms")) != delay):
        for name in ("managed_heap", "process_pss"):
            metrics[name] = reading("failed", "invalid monotonic checkpoint timestamps or delay")
        return

    trigger, gc_start, gc_end, os_start, os_end = bounds
    attempt["checkpointTriggerNs"] = trigger
    managed = number(fields.get("managed_bytes"))
    metrics["managed_heap"] = (reading("measured", value=managed, start_ns=gc_start, end_ns=gc_end)
                               if managed is not None else reading("failed", "invalid managed heap value"))
    pss = number(fields.get("pss_kib"))
    pss_reason = fields.get("pss_reason")
    if pss is not None and pss > 0 and pss_reason == "none":
        metrics["process_pss"] = reading("measured", value=pss, start_ns=os_start, end_ns=os_end)
    elif pss_reason in ("permission_denied", "no_process_pss"):
        metrics["process_pss"] = reading("unavailable", pss_reason, start_ns=os_start, end_ns=os_end)
    else:
        metrics["process_pss"] = reading("failed", "invalid process PSS value")


def ingest_capture(attempt, directory, build, checkpoint_delay, exit_code, command_error=None):
    props = metadata(directory / "capture.txt")
    phase = props.get("status")
    status = phase if phase in ("unavailable", "unsupported", "failed") else "failed"
    if phase == "captured_for_review" and exit_code == 0:
        status = "captured"
    elif command_error is not None:
        status = command_error[0]
    reason = None if status == "captured" else (
        props.get("reason") or (command_error[1] if command_error else f"capture command exited {exit_code}"))
    attempt["captureStatus"], attempt["captureReason"] = status, reason
    attempt["metrics"] = empty_metrics("unavailable" if status == "captured" else status,
                                      reason or "no usable measurement found")
    trace = directory / "startup.pftrace"
    if trace.is_file() and trace.stat().st_size:
        attempt["traceSha256"] = sha256(trace)
    capture_id = props.get("run_id")
    pid = number(props.get("observed_pid"))
    if capture_id is None or not re.fullmatch(r"[0-9a-f]{32}", capture_id):
        return
    attempt["captureId"], attempt["pid"] = capture_id, pid
    if status in ("unavailable", "unsupported") and props.get("launch_exit") is None:
        attempt["metrics"]["process_pss"] = reading("not_run", "activity was not launched")
        attempt["metrics"]["managed_heap"] = reading("not_run", "activity was not launched")
    if not pid or props.get("installed_apk_sha256") != build["apkSha256"] or props.get("launch_exit") != "0":
        return
    launch = text(directory / "launch.txt").splitlines()
    if "before_launch_pid=none" not in launch or "Status: ok" not in [line.strip() for line in launch]:
        return

    log = text(directory / "checkpoint.log")
    build_ids = _for_process(log, "build", capture_id, pid)
    assembly_lines = _for_process(log, "assembly", capture_id, pid)
    assemblies = {}
    for line in assembly_lines:
        match = re.fullmatch(r"name=(\S+) version=(\S+) mvid=([a-fA-F0-9-]{36}) informational_version=(.+)", line)
        if match:
            name, version, mvid, info = match.groups()
            assemblies[name] = f"{version}; {mvid}; {info}"
    if build_ids != [f"id={build['id']}"] or assemblies.keys() != ASSEMBLIES or len(assembly_lines) != len(ASSEMBLIES):
        attempt["metrics"] = empty_metrics("failed", "installed APK or loaded MAUI identity could not be verified")
        return
    attempt["buildVerified"], attempt["assemblies"] = True, assemblies
    runtime = _for_process(log, "runtime", capture_id, pid)
    if len(runtime) == 1:
        match = re.fullmatch(r"framework=(.+) arch=(\w+) debugger_attached=(True|False)", runtime[0])
        if match:
            framework, arch, debugger = match.groups()
            attempt["runtime"] = dict(framework=framework, arch=arch, debuggerAttached=debugger == "True")
    _ingest_checkpoint(attempt, log, checkpoint_delay)


def trace_rows(path):
    sections = {}
    header = None
    with path.open(encoding="utf-8", newline="") as stream:
        for row in csv.reader(stream, strict=True):
            if not row:
                header = None
                continue
            if header is None:
                header = row
                if header[0] in sections:
                    raise BenchError(f"duplicate trace query result set {header[0]}")
                sections[header[0]] = []
            elif len(row) == len(header):
                sections[header[0]].append(dict(zip(header, row)))
            else:
                raise BenchError("malformed Trace Processor CSV")
    if len(sections.get("window_snapshots", [])) != 1:
        raise BenchError("trace query did not report capture-source evidence")
    return sections


def _starts(sections, pid):
    rows = sections.get("startup_id", [])
    launches = {(number(row.get("startup_id")), number(row.get("launch_ts_ns")), number(row.get("pid")),
                 number(row.get("upid")), row.get("startup_type")) for row in rows}
    if len(launches) != 1:
        raise BenchError("expected exactly one launch and one correlated process in the trace")
    launch_id, start, trace_pid, upid, launch_type = launches.pop()
    if None in (launch_id, start, trace_pid, upid) or pid != trace_pid or launch_type != "cold":
        raise BenchError("the trace did not verify a cold launch of the observed process")
    return launch_id, start, upid


def ingest_trace(attempt, directory):
    metrics = attempt["metrics"]
    candidate_path = directory / "candidates.csv"
    if not attempt["buildVerified"]:
        return
    if not candidate_path.is_file():
        return
    sections = trace_rows(candidate_path)
    attempt["querySha256"] = sha256(candidate_path)
    source = sections["window_snapshots"][0]
    if number(source.get("trace_problems")) != 0 or sections.get("name"):
        for name in ("launch_to_present", "launch_to_process_creation"):
            metrics[name] = reading("failed", "Trace Processor did not verify an error- and loss-free trace")
        return
    try:
        launch_id, start, upid = _starts(sections, attempt["pid"])
    except BenchError as error:
        for name in ("launch_to_present", "launch_to_process_creation"):
            metrics[name] = reading("failed", str(error))
        return
    births = [number(row.get("process_start_ts_ns")) for row in sections.get("process_launch_id", [])
              if number(row.get("process_launch_id")) == launch_id and number(row.get("upid")) == upid
              and number(row.get("pid")) == attempt["pid"]]
    if len(births) == 1 and births[0] is not None and births[0] >= start:
        metrics["launch_to_process_creation"] = reading("measured", value=births[0] - start,
                                                       start_ns=start, end_ns=births[0])
    else:
        metrics["launch_to_process_creation"] = reading("unavailable", "no unique corroborated task_newtask event")
    if any((number(source.get(key)) or 0) == 0 for key in ("window_snapshots", "layer_snapshots")):
        metrics["launch_to_present"] = reading("unavailable", "missing WindowManager or SurfaceFlinger layer snapshots")
    elif not any(row.get("candidate_status") == "needs_visibility_review" for row in sections.get("startup_id", [])):
        metrics["launch_to_present"] = reading("unavailable", "no valid app/display-frame candidate")
    else:
        metrics["launch_to_present"] = reading("unavailable", "first visible presentation requires trace review")


def _memory_relation(attempt, sections, upid, present):
    samples = [attempt["metrics"][name] for name in ("managed_heap", "process_pss")]
    if any(sample["status"] != "measured" for sample in samples):
        return None
    markers = [(number(row.get("ts_ns")), number(row.get("dur_ns"))) for row in sections.get("pid", [])
               if number(row.get("upid")) == upid and number(row.get("pid")) == attempt["pid"]
               and row.get("name") == "MauiStartupProbe.MemoryCheckpoint"]
    if len(markers) != 1 or None in markers[0] or markers[0][1] == 0:
        return None
    begin, duration = markers[0]
    managed, os_sample = samples
    if not begin <= managed["startNs"] <= managed["endNs"] <= os_sample["startNs"] <= os_sample["endNs"] <= begin + duration:
        return None
    # Order the frame and checkpoint marker in trace time, not across the two clocks.
    if present <= begin:
        return True
    return False if present >= begin + duration else None


def accept_presentation(attempt, directory, app_slice, display_slice, evidence):
    trace, candidates = directory / "startup.pftrace", directory / "candidates.csv"
    if not attempt["buildVerified"] or attempt["traceSha256"] is None or attempt["querySha256"] is None:
        raise BenchError("there is no verified build and analyzed trace for this attempt")
    if sha256(trace) != attempt["traceSha256"] or sha256(candidates) != attempt["querySha256"]:
        raise BenchError("trace or query output changed after capture")
    if (attempt["metrics"]["launch_to_present"]["status"] != "unavailable"
            or attempt["metrics"]["launch_to_present"]["reason"] != "first visible presentation requires trace review"):
        raise BenchError("attempt has no pending presentation candidate")
    sections = trace_rows(candidates)
    launch_id, start, upid = _starts(sections, attempt["pid"])
    matches = [row for row in sections.get("startup_id", []) if number(row.get("app_slice_id")) == app_slice
               and number(row.get("display_slice_id")) == display_slice
               and row.get("candidate_status") == "needs_visibility_review"
               and Path(row.get("display_process", "")).name == "surfaceflinger"]
    if len(matches) != 1:
        raise BenchError("the selected app/display pair is not a unique valid SurfaceFlinger candidate")
    end = number(matches[0].get("display_end_ts_ns"))
    if end is None or end < start:
        raise BenchError("invalid display-frame endpoint")
    attempt["review"] = dict(traceSha256=attempt["traceSha256"], launchId=launch_id,
                             appSlice=app_slice, displaySlice=display_slice,
                             reviewedUtc=utc_now(), evidence=evidence,
                             checkpointAfterPresentation=_memory_relation(attempt, sections, upid, end))
    attempt["metrics"]["launch_to_present"] = reading("measured", value=end - start, start_ns=start, end_ns=end)
