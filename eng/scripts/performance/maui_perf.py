#!/usr/bin/env python3
"""Build, capture, review, and compare the Android MAUI startup scenario."""

import argparse
import csv
import fcntl
import hashlib
import importlib.metadata
import json
import os
import platform
import re
import shutil
import subprocess
import sys
import time
import uuid
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

from bench_android import (NO_RUNTIME, accept_presentation, ingest_capture, ingest_trace, new_attempt, number, text)
from bench_results import (COHORT_METRICS, METRICS, SCENARIO, BenchError, compare, fingerprint,
                           load_run, read_json, reading, save_run, sha256, utc_now, validate, write_json)

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[2]
APP = REPO / "src/Controls/samples/Controls.Sample.StartupProbe"
PROJECT = APP / "Maui.Controls.Sample.StartupProbe.csproj"
APK_NAME = "com.microsoft.maui.startupprobe-Signed.apk"
TARGET = "net11.0-android"
ANDROID_ONLY = [f"-p:Include{platform}TargetFrameworks=false" for platform in ("Ios", "MacCatalyst", "MacOS", "Windows")]
COLLECTOR_FILES = ("capture-android-startup.sh", "android-startup.pbtxt", "android-startup-candidates.sql")


class CommandError(BenchError):
    def __init__(self, status, message):
        super().__init__(message)
        self.status = status


def command(args, output, timeout=30, cwd=None):
    name = Path(args[0]).name
    with output.open("wb") as stdout, output.with_suffix(output.suffix + ".stderr").open("wb") as stderr:
        try:
            return subprocess.run(args, cwd=cwd, stdout=stdout, stderr=stderr, timeout=timeout, check=False,
                                  env={**os.environ, "LC_ALL": "C", "DOTNET_CLI_UI_LANGUAGE": "en"}).returncode
        except FileNotFoundError as error:
            raise CommandError("unavailable", f"{name} was not found or could not be started") from error
        except subprocess.TimeoutExpired as error:
            raise CommandError("failed", f"{name} timed out after {timeout} seconds; see {output.name}") from error
        except OSError as error:
            raise CommandError("failed", f"{name} could not be started: {error.strerror}") from error


def checked(args, output, timeout=30, cwd=None, status="failed"):
    code = command(args, output, timeout, cwd)
    if code != 0:
        raise CommandError(status, f"{Path(args[0]).name} exited {code}; see {output.name} and its stderr file")
    return text(output).strip()


def create_directory(path):
    path = path.resolve()
    path.mkdir(mode=0o700, parents=True, exist_ok=False)
    return path


def _probe_hash():
    files = [path for path in APP.rglob("*")
             if path.is_file() and not {"bin", "obj"}.intersection(path.relative_to(APP).parts)
             and path.suffix in (".cs", ".csproj", ".xml")]
    return fingerprint(files, APP)


def _runtime_hash(apk, rid):
    abi = "arm64-v8a" if rid == "android-arm64" else "x86_64"
    digests = []
    with zipfile.ZipFile(apk) as archive:
        for library in ("libcoreclr.so", "libclrjit.so"):
            try:
                with archive.open(f"lib/{abi}/{library}") as stream:
                    digests.append(hashlib.file_digest(stream, "sha256").digest())
            except KeyError as error:
                raise BenchError(f"the {rid} APK does not contain {library}") from error
    return hashlib.sha256(b"".join(digests)).hexdigest()


def run_build(args):
    out = create_directory(args.out)
    build_id = uuid.uuid4().hex

    def git(name, *arguments):
        return checked(["git", *arguments], out / name, cwd=REPO)

    def dotnet(name, *arguments, timeout=60):
        return checked(["dotnet", *arguments], out / name, timeout, REPO)

    commit = git("revision.txt", "rev-parse", "HEAD")
    branch = git("branch.txt", "branch", "--show-current") or "(detached)"
    dirty = git("worktree.txt", "status", "--porcelain=v1", "--untracked-files=all")
    probe_hash = _probe_hash()
    sdk = dotnet("sdk.txt", "--version")
    dotnet("workloads.txt", "workload", "list")
    version_props = ET.parse(REPO / "eng/Versions.props").getroot()
    version = [version_props.findtext(f"PropertyGroup/{part}") for part in ("MajorVersion", "MinorVersion", "PatchVersion")]
    dotnet("build-tasks.log", "build", "Microsoft.Maui.BuildTasks.slnf", "-p:BuildTaskOnlyBuild=true",
           *ANDROID_ONLY, f"-bl:{out / 'build-tasks.binlog'}", timeout=900)
    properties = ["-p:Configuration=Release", f"-p:TargetFramework={TARGET}", f"-p:RuntimeIdentifier={args.rid}",
                  "-p:UseMonoRuntime=false", f"-p:MauiStartupProbeBuildId={build_id}", *ANDROID_ONLY]
    dotnet("build.log", "build", str(PROJECT), *properties, f"-bl:{out / 'build.binlog'}", timeout=900)
    evaluation = json.loads(dotnet("build-settings.json", "msbuild", str(PROJECT), *properties, "-nologo",
                                   "-getProperty:OutputPath,PublishReadyToRun,PublishTrimmed"))
    evaluated = evaluation.get("Properties", {})
    if not evaluated.get("OutputPath"):
        raise BenchError("MSBuild did not report an APK output path")
    apk = (APP / evaluated["OutputPath"] / APK_NAME).resolve()
    if not apk.is_file():
        raise BenchError(f"signed APK not found at {apk}")
    if (commit != git("revision-after.txt", "rev-parse", "HEAD")
            or branch != (git("branch-after.txt", "branch", "--show-current") or "(detached)")
            or dirty != git("worktree-after.txt", "status", "--porcelain=v1", "--untracked-files=all")
            or probe_hash != _probe_hash()):
        raise BenchError("checkout changed during build; use a stable checkout and an ignored artifact directory")

    def boolean(setting):
        value = evaluated.get(setting, "").lower()
        return value == "true" if value in ("true", "false") else None

    shutil.copyfile(apk, out / APK_NAME)
    build = dict(id=build_id, commit=commit, branch=branch, dirty=bool(dirty),
                 repositoryVersion=".".join(version) if all(version) else None,
                 sdk=sdk, workloadSha256=sha256(out / "workloads.txt"), apkSha256=sha256(out / APK_NAME),
                 probeSha256=probe_hash, runtimeSha256=_runtime_hash(out / APK_NAME, args.rid), rid=args.rid,
                 settings=dict(configuration="Release", tfm=TARGET, runtime="CoreCLR", fastDeployment=False,
                               hotReload=False, readyToRun=boolean("PublishReadyToRun"),
                               trimmed=boolean("PublishTrimmed"), monoAot="not applicable"))
    validate(build, "build")
    write_json(out / "build.json", build)
    print(f"Built {out / APK_NAME}\nBuild identity: {out / 'build.json'}")
    return 0


def _device_command(adb, out, name, *args, optional=False, unavailable=False):
    try:
        return checked([*adb, *args], out / name, status="unavailable" if unavailable else "failed")
    except CommandError:
        if not optional:
            raise
        return None


def _conditions(adb, out, state, result):
    battery = _device_command(adb, out, f"battery-{state}.txt", "shell", "dumpsys", "battery", optional=True)
    power = re.findall(r"^\s*(AC|USB|Wireless|Dock) powered:\s*(true|false)\s*$", battery or "", re.M)
    thermal = _device_command(adb, out, f"thermal-{state}.txt", "shell", "dumpsys", "thermalservice", optional=True)
    thermal_status = re.search(r"^\s*Thermal Status:\s*(\d+)\s*$", thermal or "", re.M)
    result["conditions"][f"power{state.title()}"] = ",".join(f"{key}={value}" for key, value in power) or None
    result["conditions"][f"thermal{state.title()}"] = thermal_status[1] if thermal_status else None


def _setup(args, out, adb, result, apk):
    adb_version = checked([adb[0], "version"], out / "adb-version.txt")
    if not adb_version:
        raise CommandError("unavailable", "ADB reported no version")
    result["collector"]["adb"] = "\n".join(adb_version.splitlines()[:2])
    state = _device_command(adb, out, "device-state.txt", "get-state", unavailable=True)
    if state != "device":
        raise CommandError("unavailable", "ADB target is not in the ready device state")
    props = {}
    for prop in ("ro.build.version.sdk", "ro.build.fingerprint", "ro.product.model", "ro.product.cpu.abilist",
                 "ro.kernel.qemu", "ro.boot.qemu"):
        props[prop] = _device_command(adb, out, f"{prop}.txt", "shell", "getprop", prop) or None
    api = number(props["ro.build.version.sdk"])
    result["device"].update(model=props["ro.product.model"], abi=props["ro.product.cpu.abilist"],
                            apiLevel=api, fingerprint=props["ro.build.fingerprint"])
    if api is None:
        raise CommandError("unavailable", "Android API level could not be read")
    if api < 35:
        raise CommandError("unsupported", "combined FrameTimeline and Winscope capture requires Android API 35+")
    if args.device_kind == "physical" and "1" in (props["ro.kernel.qemu"], props["ro.boot.qemu"]):
        raise CommandError("failed", "device identifies as an emulator, not the declared physical device")
    want_abi = "arm64-v8a" if result["build"]["rid"] == "android-arm64" else "x86_64"
    if want_abi not in (result["device"]["abi"] or "").split(","):
        raise CommandError("unsupported", f"target ABI list does not contain {want_abi}")
    size = _device_command(adb, out, "display-size.txt", "shell", "wm", "size", optional=True)
    density = _device_command(adb, out, "display-density.txt", "shell", "wm", "density", optional=True)
    result["device"]["display"] = "; ".join([size, density]) if size and density else None
    _conditions(adb, out, "start", result)
    result["collector"]["perfetto"] = _device_command(
        adb, out, "perfetto-version.txt", "shell", "perfetto", "--version") or None
    try:
        result["collector"]["traceProcessor"] = checked(
            [args.trace_processor, "--version"], out / "trace-processor-version.txt") or None
    except CommandError as error:
        # An absent host parser must not erase memory and raw trace data.
        print(f"Trace Processor unavailable: {error}", file=sys.stderr)
    installed = _device_command(adb, out, "install.log", "install", "-r", str(apk))
    if "Success" not in installed.splitlines():
        raise CommandError("failed", "APK install did not report success; see install.log")


def _capture(args, out, collector, build, apk, attempt):
    directory = out / attempt["directory"]
    attempt["startedUtc"] = utc_now()
    exit_code, failure = None, None
    try:
        exit_code = command(["bash", str(collector / "capture-android-startup.sh"), args.serial, str(apk),
                             str(directory), str(args.checkpoint_ms)],
                            out / f"{attempt['directory']}.log", args.timeout_s)
    except CommandError as error:
        failure = error.status, str(error)
    attempt["endedUtc"] = utc_now()
    ingest_capture(attempt, directory, build, args.checkpoint_ms, exit_code, failure)
    if attempt["traceSha256"] is not None and attempt["buildVerified"]:
        try:
            checked([args.trace_processor, "query", "-f", str(directory / "android-startup-candidates.sql"),
                     str(directory / "startup.pftrace")], directory / "candidates.csv", args.timeout_s)
            ingest_trace(attempt, directory)
        except (BenchError, UnicodeError, csv.Error) as error:
            label = getattr(error, "status", "failed")
            for name in ("launch_to_present", "launch_to_process_creation"):
                attempt["metrics"][name] = reading(label, str(error))


def _complete_iterations(result):
    return sum(item["phase"] == "measured" and item["review"] is not None
               and item["review"]["checkpointAfterPresentation"] is True
               and all(item["metrics"][name]["status"] == "measured" for name in COHORT_METRICS)
               for item in result["iterations"])


def _report(result):
    print(f"{result['scenario']} ({result['id']}): setup {result['setup']['status']}")
    if result["setup"]["reason"]:
        print(f"  {result['setup']['reason']}")
    for name, summary in result["summaries"].items():
        print(f"  {name}: {summary['valid']} valid, {summary['invalid']} invalid, "
              f"median={_formatted(summary['median'])} {result['metricDefinitions'][name]['unit']}")
    print(f"  Complete reviewed startup + memory attempts: {_complete_iterations(result)}")


def _host_clock_id():
    try:
        if platform.system() == "Darwin":
            value = subprocess.check_output(["sysctl", "-n", "kern.bootsessionuuid"], timeout=5,
                                            stderr=subprocess.DEVNULL, text=True)
        else:
            value = Path("/proc/sys/kernel/random/boot_id").read_text(encoding="ascii")
        boot = uuid.UUID(value.strip())
    except (OSError, subprocess.SubprocessError, ValueError):
        return None
    return hashlib.sha256(boot.bytes).hexdigest()


def _finish(result):
    result["endedMonotonicNs"] = time.monotonic_ns()
    result["endedUtc"] = utc_now()


def run_capture(args):
    build_dir = args.build.resolve()
    build = read_json(build_dir / "build.json")
    validate(build, "build")
    apk = build_dir / APK_NAME
    if sha256(apk) != build["apkSha256"]:
        raise BenchError("build manifest does not describe the supplied APK")
    policy = read_json(args.policy) if args.policy is not None else None
    if policy is not None:
        validate(policy, "policy")
        if not args.protocol or args.iterations < policy["minSamples"]:
            raise BenchError("decision policy requires --protocol and at least minSamples measured attempts")
    out = create_directory(args.out)
    collector = out / "collector"
    collector.mkdir()
    for name in COLLECTOR_FILES:
        shutil.copyfile(HERE / name, collector / name)
    collector_source = [HERE / name for name in (*COLLECTOR_FILES, "maui_perf.py", "bench_android.py",
                                                 "bench_results.py", "run-v1.schema.json")]
    result = dict(schemaVersion=1, id=uuid.uuid4().hex, scenario=SCENARIO, scenarioVersion=1,
                  startedUtc=utc_now(), endedUtc=None, build=build, policy=policy,
                  startedMonotonicNs=time.monotonic_ns(), endedMonotonicNs=None, hostClockId=_host_clock_id(),
                  setup=dict(status="not_run", reason="setup not attempted"),
                  options=dict(iterations=args.iterations, warmups=args.warmups, checkpointDelayMs=args.checkpoint_ms,
                               betweenAttemptsMs=args.pause_ms, attemptTimeoutSeconds=args.timeout_s,
                               launchState="cold-process; OS and app caches not reset"),
                  device=dict(id=args.device_id, kind=args.device_kind, model=None, abi=None, apiLevel=None,
                              fingerprint=None, display=None),
                  collector=dict(mode="perfetto-winscope-active-v1", sourceSha256=fingerprint(collector_source, HERE),
                                 traceProcessor=None, perfetto=None, adb=None,
                                 python=f"{platform.python_implementation()} {platform.python_version()}",
                                 schemaValidator=importlib.metadata.version("jsonschema"),
                                 diagnosticAttach=False, runtimeSuspended=False),
                  runtime=NO_RUNTIME.copy(), metricDefinitions=METRICS,
                  conditions=dict(protocol=args.protocol, deployment="adb install -r once per run; app data retained",
                                  compilation="Android defaults; profiles not reset or manually compiled",
                                  thermalStart=None, thermalEnd=None, powerStart=None, powerEnd=None),
                  iterations=[new_attempt(i, i <= args.warmups) for i in range(1, args.warmups + args.iterations + 1)])
    result_file = out / "run.json"
    save_run(result_file, result)
    adb = [os.environ.get("ADB", "adb"), "-s", args.serial]
    try:
        _setup(args, out, adb, result, apk)
    except CommandError as error:
        result["setup"] = dict(status=error.status, reason=str(error))
        _finish(result)
        save_run(result_file, result)
        _report(result)
        return 2
    result["setup"] = dict(status="ready", reason=None)
    save_run(result_file, result)

    for index, attempt in enumerate(result["iterations"]):
        if index:
            time.sleep(args.pause_ms / 1000)
        _capture(args, out, collector, build, apk, attempt)
        save_run(result_file, result)
        print(f"Attempt {attempt['ordinal']} ({attempt['phase']}): {attempt['captureStatus']}", flush=True)

    _conditions(adb, out, "end", result)
    runtimes = [attempt["runtime"] for attempt in result["iterations"] if attempt["buildVerified"]]
    if runtimes and all(runtime == runtimes[0] for runtime in runtimes):
        result["runtime"] = runtimes[0]
    _finish(result)
    save_run(result_file, result)
    _report(result)
    print(f"Raw captures and result: {out}")
    required = ("process_pss", "managed_heap")
    acquired = all(item["captureStatus"] == "captured"
                   and all(item["metrics"][name]["status"] == "measured" for name in required)
                   and item["metrics"]["launch_to_present"]["reason"] == "first visible presentation requires trace review"
                   for item in result["iterations"] if item["phase"] == "measured")
    return 0 if acquired else 2


def run_review(args):
    with (args.run.parent / ".review.lock").open("a", encoding="utf-8") as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)
        return _locked_review(args)


def _locked_review(args):
    result = load_run(args.run)
    if result["endedUtc"] is None:
        raise BenchError("reviews require a finished run")
    if not 1 <= args.attempt <= len(result["iterations"]):
        raise BenchError("attempt ordinal is out of range")
    item = result["iterations"][args.attempt - 1]
    if args.unsupported is not None:
        if not args.unsupported.strip() or any(value is not None for value in (args.app_slice, args.display_slice, args.evidence)):
            raise BenchError("--unsupported requires a reason and cannot be combined with a positive review")
        if item["metrics"]["launch_to_present"]["status"] != "unavailable":
            raise BenchError("only an unavailable presentation may be marked unsupported")
        item["metrics"]["launch_to_present"] = reading("unsupported", args.unsupported.strip())
    elif args.app_slice is None or args.display_slice is None or len((args.evidence or "").strip()) < 12:
        raise BenchError("provide both slice IDs and a trace-specific evidence note, or --unsupported")
    else:
        accept_presentation(item, args.run.parent / item["directory"], args.app_slice, args.display_slice, args.evidence.strip())
    save_run(args.run, result)
    _report(result)
    return 0


def _formatted(value):
    return "undefined" if value is None else f"{value:,.4g}"


def run_compare(args):
    baseline, current = load_run(args.baseline), load_run(args.current)
    control = load_run(args.control) if args.control else None
    metrics = compare(baseline, current, control)
    for name, run in (("Baseline", baseline), ("Current", current), ("Control", control)):
        if run is not None:
            print(f"{name}: {run['build']['commit']} APK {run['build']['apkSha256']} (run {run['id']})")
    print("Intended change:", args.change)
    for name, item in metrics.items():
        b, c = item["baseline"], item["current"]
        print(f"{name} ({item['unit']}): {item['status']}; median "
              f"{_formatted(b['median'])} -> {_formatted(c['median'])}, delta {_formatted(item['delta'])}, "
              f"percent {_formatted(item['percent'])}; valid {b['valid']} -> {c['valid']}, "
              f"sample SD {_formatted(b['sampleStdDev'])} -> {_formatted(c['sampleStdDev'])}")
        if item["interval"]:
            interval = item["interval"]
            print(f"  95% adverse interval ({interval['scale']}): [{_formatted(interval['lower'])}, "
                  f"{_formatted(interval['upper'])}]")
        for reason in item["reasons"]:
            print(f"  {reason}")
    statuses = {metrics[name]["status"] for name in COHORT_METRICS}
    if "incompatible" in statuses:
        return 4
    if "regression" in statuses:
        return 10
    return 3 if "inconclusive" in statuses else 0


def parser():
    cli = argparse.ArgumentParser(description=__doc__)
    commands = cli.add_subparsers(dest="action", required=True)
    commands.add_parser("list", help="list available scenarios")
    build = commands.add_parser("build", help="build the checkout-backed APK and provenance")
    build.add_argument("out", type=Path)
    build.add_argument("--rid", choices=("android-arm64", "android-x64"), default="android-arm64")
    run = commands.add_parser("run", help="install a build and capture repeated cold-process launches")
    run.add_argument("build", type=Path)
    run.add_argument("out", type=Path)
    run.add_argument("--serial", required=True, help="ADB selector (not written to run.json)")
    run.add_argument("--device-id", required=True, help="stable non-sensitive operator-assigned alias")
    run.add_argument("--device-kind", choices=("physical", "emulator"), required=True)
    run.add_argument("--iterations", type=int, default=2)
    run.add_argument("--warmups", type=int, default=1)
    run.add_argument("--checkpoint-ms", type=int, default=2000)
    run.add_argument("--pause-ms", type=int, default=2000)
    run.add_argument("--timeout-s", type=int, default=90)
    run.add_argument("--trace-processor", default="trace_processor")
    run.add_argument("--protocol", help="stable label for the predeclared device and environmental controls")
    run.add_argument("--policy", type=Path)
    review = commands.add_parser("review", help="bind a first-visible-frame decision to a captured trace")
    review.add_argument("run", type=Path)
    review.add_argument("attempt", type=int)
    review.add_argument("--app-slice", type=int)
    review.add_argument("--display-slice", type=int)
    review.add_argument("--evidence")
    review.add_argument("--unsupported", metavar="REASON")
    report = commands.add_parser("report", help="validate and summarize a run")
    report.add_argument("run", type=Path)
    comparison = commands.add_parser("compare", help="compare two runs and an optional trailing baseline control")
    comparison.add_argument("baseline", type=Path)
    comparison.add_argument("current", type=Path)
    comparison.add_argument("--control", type=Path)
    comparison.add_argument("--change", default="MAUI checkout/artifact only", help="describe the intentional variable")
    return cli


def main():
    os.umask(0o077)
    args = parser().parse_args()
    try:
        if sys.version_info < (3, 11):
            raise BenchError("Python 3.11 or newer is required")
        if args.action == "list":
            print(f"{SCENARIO} v1: Android API 35+ checkout-backed one-page cold-process startup")
        elif args.action == "report":
            _report(load_run(args.run))
        elif args.action == "build":
            return run_build(args)
        elif args.action == "run":
            if not (1 <= args.iterations <= 200 and 0 <= args.warmups <= 20 and 250 <= args.checkpoint_ms <= 5000
                    and 0 <= args.pause_ms <= 60000 and 65 <= args.timeout_s <= 300):
                raise BenchError("iteration, warm-up, checkpoint, pause, or timeout value is out of bounds")
            return run_capture(args)
        elif args.action == "review":
            return run_review(args)
        else:
            return run_compare(args)
    except (BenchError, OSError, UnicodeError, csv.Error, json.JSONDecodeError, ET.ParseError, zipfile.BadZipFile) as error:
        print(f"MAUI performance: {error}", file=sys.stderr)
        return 2
    except KeyboardInterrupt:
        print("MAUI performance: interrupted; completed attempts and raw logs were retained", file=sys.stderr)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
