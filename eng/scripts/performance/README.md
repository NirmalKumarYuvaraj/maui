# MAUI Android startup benchmark

This harness builds the MAUI projects from the current checkout and captures
cold-process launches of one static MAUI page (white text on teal). It records
system launch-to-presentation, Android process PSS, and managed heap size as
distinct metrics. Presentation attribution is reviewed against the raw trace;
the harness does not promote a draw, lifecycle, or `am start -W` time to a
presentation measurement.

## Prerequisites

- macOS or Linux with Bash, Git, Python 3.11+, Android Platform-Tools (`adb`),
  and the .NET SDK, Android workload, Android platform, and Java required by
  this checkout. See [`global.json`](../../../global.json) and the
  [MAUI development guide](../../../.github/DEVELOPMENT.md).
- One already booted, unlocked, dedicated Android API 35+ target with
  FrameTimeline and [Winscope tracing permissions][winscope]. AOSP documents
  ADB Winscope capture on debug OS builds (`userdebug`/`eng`). The harness
  does not start emulators, elevate ADB, clear logs or app data, or set
  compilation profiles. Reserve the device for one capture at a time.
- A local [Perfetto Trace Processor][trace-processor] with the `query`
  subcommand, the `android.startup.startups` module, and the WindowManager
  and SurfaceFlinger snapshot tables. Put `trace_processor` on `PATH` or
  pass `--trace-processor /path/to/trace_processor`.

## Build and capture

Run from the repository root. Use your Python 3.11+ executable if `python3`
resolves to an older system Python. These commands create a fresh build directory,
then **install and launch** the signed APK on the explicit ADB target. Choose
`--rid android-x64` for an x86-64 target. `--device-id` is a stable lab alias,
not the ADB serial; do not reuse it for another device or emulator instance.

```bash
python3 -m venv artifacts/perf/venv
source artifacts/perf/venv/bin/activate
python -m pip install -r eng/scripts/performance/requirements.txt
perf=eng/scripts/performance/maui_perf.py
python "$perf" list
python "$perf" build artifacts/perf/build-baseline --rid android-arm64

adb devices -l
serial='<adb-serial>'
python "$perf" run artifacts/perf/build-baseline artifacts/perf/baseline \
    --serial "$serial" --device-id lab-android-01 --device-kind emulator \
    --iterations 2 --warmups 1 --checkpoint-ms 2000 --pause-ms 2000 \
    --protocol android-lab-v1
```

`build` compiles `Microsoft.Maui.BuildTasks.slnf` with
`BuildTaskOnlyBuild=true`, then the Release CoreCLR Android
[sample project](../../../src/Controls/samples/Controls.Sample.StartupProbe).
Both builds exclude unrelated Apple and Windows targets. The build directory
contains the signed APK, `build.json`, binlogs, commit, dirty state, and
SDK/workload evidence. The probe refuses workload-backed builds or fast
deployment. Before each launch, the collector matches the installed APK's
SHA-256 to the local APK. The result also requires the build ID stamped in
the app and the identities of the loaded Core, Controls, and XAML assemblies.
The build manifest fingerprints the packaged CoreCLR and JIT binaries
separately so a runtime change is not hidden by the intended APK change.

`run` uses `adb install -r` once, then force-stops only the probe app. After
Perfetto acknowledges trace start, it checks that the process is absent
and launches in the same Android shell. This is **cold process**, not a cold
device, cleared caches, or a warm-lifecycle launch. Warm-ups are retained but
excluded from statistics. Captures are 15 seconds; the host timeout is 90
seconds per collector or parser invocation by default (`--timeout-s`).
The app is left open after the final attempt.

Each new output directory contains schema-validated `run.json`, device and
setup logs, and per-attempt `capture.txt`, `launch.txt`, `checkpoint.log`,
`startup.pftrace` and `candidates.csv` where available. Completed attempts
are saved as the run progresses. An interrupted or failed run does not
silently replace attempts or report missing values as zero. Keep traces and
binlogs local unless reviewed before sharing; they can contain system details.

## Verify the first presentation

Use the raw trace and corresponding `candidates.csv`, which lists launch/frame
joins, probe trace markers, trace loss, snapshot availability, and corroborated
process-start events. For each attempt:

1. In `system_server`, confirm the `launchingActivity#<id>` async begin used
   by [Perfetto's API 33+ startup module][startup-module]. Check the package,
   cold classification, unique launch, PID, and trace process identity.
   The separate process-creation metric requires a matching kernel
   `task_newtask` event; no managed callback substitutes for it.
2. Locate the candidate's actual [SurfaceFlinger display frame][frametimeline].
   Verify that its present timestamp is valid for the intended display and the
   linked buffer is the first visible **initial MAUI scene**, not an empty
   surface or the OS splash. Use the window/layer snapshots and verify the
   earlier candidates, masks, and overlays. GPU completion, buffer posting,
   `Displayed`, and guest-only presentation estimates do not establish this.
   If the emulator cannot supply the evidence, use a supported physical
   test device or leave the metric unavailable/unsupported.
3. Use the app and display **slice IDs**, not their tokens. Describe how you
   verified the start, surface visibility, and display endpoint. The command
   checks the trace and query hashes, cold-process correlation, and the
   selected non-dropped pair before deriving the time.

```bash
app_slice='<verified app slice ID>'
display_slice='<verified display slice ID>'
note='<trace-specific launch, visibility and present-fence evidence>'
python "$perf" review artifacts/perf/baseline/run.json 2 \
    --app-slice "$app_slice" --display-slice "$display_slice" --evidence "$note"
```

Repeat for each attempt to be measured (attempts 2 and 3 in the example).
For a known unsupported presentation source, use
`review RUN ATTEMPT --unsupported 'specific reason'`. An uncertain attribution
should remain `unavailable`. The initial Android smoke criterion needs two
separately captured runs with at least two **complete reviewed** attempts in
each. The same build can be reused for a smoke comparison:

```bash
python "$perf" run artifacts/perf/build-baseline artifacts/perf/current \
    --serial "$serial" --device-id lab-android-01 --device-kind emulator \
    --iterations 2 --warmups 1 --checkpoint-ms 2000 --pause-ms 2000 \
    --protocol android-lab-v1
# Review the second run's own attempts before comparing.
python "$perf" report artifacts/perf/current/run.json
python "$perf" compare artifacts/perf/baseline/run.json artifacts/perf/current/run.json \
    --change 'same-build smoke check'
```

## Memory and comparison rules

The checkpoint is delayed from the first window focus, not triggered by a
frame. The UI thread samples `GC.GetTotalMemory(false)` first (estimated used
managed heap bytes, excluding fragmentation, no forced GC), then
`Debug.GetMemoryInfo(memory)` / `memory.TotalPss` (OS process PSS in KiB,
including managed/native/shared components, **not** native-only memory).
The log records device monotonic intervals and the actual delay can be
calculated within that clock domain. A complete attempt also needs both
intervals to align to the checkpoint slice belonging to the same trace process,
with presentation before that slice in **trace time**. No host timestamps or
unaligned device clocks are subtracted.

Capture uses active Winscope tracing because the layer data is needed for
attribution. It adds overhead and is not an untraced startup measurement.
There is no EventPipe attachment or runtime suspension by the harness. Do
not mix collector modes, devices, emulators and devices, or runtime versions.

`report` validates [schema v1](run-v1.schema.json) and displays counts and
medians. JSON also includes mean, range, sample standard deviation, and
Tukey 1.5-IQR flags from eight valid samples (inclusive quartiles; no exclusion).
Nearest-rank P90/P95/P99 require at least five expected observations above
the quantile (50/100/500 samples, respectively). P99 is therefore omitted in
v1, which caps runs at 200 measured attempts.

Without a decision policy, compatible runs report observed signed deltas and
are **inconclusive**. Known incompatibilities are reported separately from
unknown metadata. Revision/APK differences are allowed; probe source, SDK,
workload, runtime, device/display, collector, and acquisition settings must
match. An attached debugger or dirty checkout blocks a revision decision.

For decisions, predeclare a policy and controlled protocol before any
baseline/current/control run. Record device and host load, battery/charging,
screen and refresh settings, temperature/thermal policy, and handling of
cache and compilation state in your protocol. Keep these conditions fixed.
The same policy file must be supplied with `run --policy PATH --protocol NAME`
for all runs. The following illustrates the file shape for **one** metric;
choose justified thresholds from a separate calibration, not these values:

```json
{
  "version": 1,
  "minSamples": 20,
  "maxLag1": 0.35,
  "maxGapSeconds": 180,
  "resamples": 10000,
  "seed": 42,
  "independenceEvidence": "Reference a prior same-device calibration and the conditions controlling serial dependence",
  "metrics": {
    "process_pss": {
      "direction": "higher",
      "scale": "absolute",
      "threshold": 1024,
      "maxDrift": 512,
      "maxIntervalWidth": 1024
    }
  }
}
```

Run in order: baseline, current, then a separately captured same-APK
baseline control. Pass the control with `compare --control PATH`. A decision
requires the predeclared minimum in all three runs, no invalid measured
attempts for that metric, acceptable early/late and same-APK control drift,
no-throttle thermal readings, and bounded lag-one correlation. Run gaps use
one host boot's monotonic clock; unknown or different host clock identities
block decisions. UTC is recorded only for provenance. These checks can reject
the independence assumption; passing them alone doesn't prove it.

The interval is a seeded, independent percentile bootstrap of the
difference of medians (nominal 95%; `random.Random(seed).choices` under the
recorded Python version, outward-rounded order indices). With `scale:
percent`, the replicate statistic is `100 * (current - baseline) / baseline`;
a zero denominator leaves the percent undefined. `maxDrift` is in the
metric's units; `threshold` and `maxIntervalWidth` use the chosen absolute
units or percentage points. For `direction: lower`, negate the interval
before comparing. Only an interval strictly above the adverse threshold is a
regression; only one strictly below it is no material regression. A boundary
touch, excessive uncertainty, unobserved context, or missing policy remains
inconclusive.

`compare` exits `0` for no material regression in all three required metrics,
`10` for a classified regression, `4` for incompatible runs, `3` for
inconclusive, and `2` for a command or input error. A successful `run` means
raw acquisition is ready for review, not that presentation was verified.

## Troubleshooting and host tests

If install/capture fails, check the setup logs, then `capture.txt`,
`launch.txt`, `checkpoint.log`, and the Perfetto logs. An ADB registration
doesn't establish that the device produced usable snapshots or a present
timestamp. If the checkpoint shows focus loss or is too early, use an
uninterrupted foreground session and predeclare a longer delay in **both**
capture groups. If the parser is missing or incompatible, its logs and raw
traces remain, and the run reports missing presentation rather than a proxy.
Capture comparable runs under the same known collector and policy.

Host-only tests (no ADB, APK, or emulator required):

```bash
python -m unittest discover -s eng/scripts/performance -p 'test_bench.py'
```

[winscope]: https://source.android.com/docs/core/graphics/winscope/capture/adb
[trace-processor]: https://perfetto.dev/docs/getting-started/command-line-analysis
[startup-module]: https://github.com/google/perfetto/blob/main/src/trace_processor/perfetto_sql/stdlib/android/startup/startups_minsdk33.sql
[frametimeline]: https://perfetto.dev/docs/data-sources/frametimeline
