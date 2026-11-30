#!/usr/bin/env bash
set -euo pipefail
umask 077

if (( $# < 3 || $# > 4 )); then
    printf 'Usage: bash %s <adb-serial> <signed-apk> <new-output-directory> [checkpoint-delay-ms]\n' "$0" >&2
    exit 2
fi

serial=$1
apk=$2
output=$3
delay_ms=${4-2000}
adb_bin=${ADB:-adb}
package=com.microsoft.maui.startupprobe
component="$package/$package.MainActivity"
script_dir=$(cd -- "$(dirname -- "$0")" && pwd)
capture_dir=

reject() {
    local status=$1
    shift
    printf 'Startup probe: %s\n' "$*" >&2
    if [[ -n "$capture_dir" ]]; then
        printf 'status=%s\nreason=%s\n' "$status" "$*" >> "$capture_dir/capture.txt"
        printf 'Partial evidence: %s\n' "$capture_dir" >&2
    fi
    exit 1
}

fail() { reject failed "$@"; }

device() {
    "$adb_bin" -s "$serial" "$@"
}

[[ -n "$serial" ]] || fail 'Specify the serial of an already booted test device.'
[[ -s "$apk" ]] || fail 'Specify the signed APK built from the startup probe project.'
[[ "$delay_ms" =~ ^[0-9]{3,4}$ ]] && (( 10#$delay_ms >= 250 && 10#$delay_ms <= 5000 )) ||
    fail 'The checkpoint delay must be between 250 and 5000 ms.'
delay_ms=$((10#$delay_ms))
mkdir -- "$output" || fail 'The output directory must be new and its parent must exist.'
capture_dir=$(cd -- "$output" && pwd)

run_id=$(LC_ALL=C od -An -N16 -tx1 /dev/urandom | tr -d '[:space:]') || fail 'Could not create a run ID.'
[[ "$run_id" =~ ^[0-9a-f]{32}$ ]] || fail 'Could not create a run ID.'
remote_trace="/data/misc/perfetto-traces/maui-startup-$run_id.pftrace"
{
    printf 'scenario=android-minimal-startup-v1\ncollector=perfetto-winscope-active-v1\n'
    printf 'utc=%s\nrun_id=%s\ncheckpoint_delay_ms=%s\n' "$(date -u '+%Y-%m-%dT%H:%M:%SZ')" "$run_id" "$delay_ms"
    printf 'component=%s\nremote_trace=%s\n' "$component" "$remote_trace"
    printf 'launch_state=cold-process-requested\napp_data_and_compilation_state=unchanged-by-capture\n'
} > "$capture_dir/capture.txt"
cp -- "$script_dir/android-startup.pbtxt" "$script_dir/android-startup-candidates.sql" "$capture_dir/" ||
    fail 'Could not save the capture configuration and query.'

command -v "$adb_bin" >/dev/null || reject unavailable 'ADB was not found. Put it on PATH or set ADB.'
state=$(device get-state) || reject unavailable 'The selected ADB device is not reachable.'
[[ "$state" == device ]] || reject unavailable "The selected ADB device is not ready (state: $state)."
sdk=$(device shell -T getprop ro.build.version.sdk) || fail 'Could not read the Android API level.'
[[ "$sdk" =~ ^[0-9]{2,3}$ ]] && (( 10#$sdk >= 35 )) ||
    reject unsupported "The collector requires Android API 35+ for combined FrameTimeline and Winscope capture (found: $sdk)."
{
    printf 'android_api=%s\n' "$sdk"
    for prop in ro.build.fingerprint ro.build.type ro.product.model ro.product.cpu.abilist ro.kernel.qemu; do
        value=$(device shell -T getprop "$prop") || fail "Could not read device property $prop."
        printf '%s=%s\n' "$prop" "${value:-unknown}"
    done
} >> "$capture_dir/capture.txt"
device shell -T perfetto --version > "$capture_dir/perfetto-version.txt" 2>&1 ||
    fail 'Could not read the device Perfetto version.'
device shell -T perfetto --query > "$capture_dir/perfetto-sources.txt" 2>&1 ||
    fail 'Could not query the device Perfetto service.'
for source in android.surfaceflinger.frametimeline android.surfaceflinger.layers android.windowmanager; do
    grep -Fq "$source" "$capture_dir/perfetto-sources.txt" || reject unsupported "Missing Perfetto data source: $source."
done

if command -v sha256sum >/dev/null; then
    hash_line=$(sha256sum < "$apk") || fail 'Could not hash the local APK.'
else
    hash_line=$(shasum -a 256 < "$apk") || fail 'Could not hash the local APK (requires sha256sum or shasum).'
fi
apk_hash=${hash_line%% *}
installed=$(device shell -T pm path --user current "$package") || fail 'Install the signed startup probe APK first.'
[[ "$installed" =~ ^package:(/[A-Za-z0-9/_.=~+-]+/base\.apk)$ ]] ||
    fail 'The installed probe must be a single base APK.'
hash_line=$(device shell -T sha256sum "${BASH_REMATCH[1]}") || fail 'Could not hash the installed APK on the device.'
installed_hash=${hash_line%% *}
[[ "$apk_hash" =~ ^[0-9a-f]{64}$ && "$installed_hash" == "$apk_hash" ]] ||
    fail 'The installed APK does not match the specified APK.'
printf 'installed_apk_sha256=%s\n' "$apk_hash" >> "$capture_dir/capture.txt"

device shell -T am force-stop --user current "$package" > "$capture_dir/force-stop.txt" 2>&1 ||
    fail 'Could not force-stop the startup probe.'
device shell -T perfetto --background-wait --txt -c - -o "$remote_trace" \
    < "$capture_dir/android-startup.pbtxt" > "$capture_dir/perfetto-pid.txt" 2> "$capture_dir/perfetto-start.txt" ||
    fail 'Perfetto did not acknowledge the capture; see perfetto-start.txt.'
trace_pid=$(cat "$capture_dir/perfetto-pid.txt")
[[ "$trace_pid" =~ ^[1-9][0-9]*$ ]] || fail 'Perfetto did not report a background process ID.'

# Check and launch in the same device shell. am start -W output is only a launch diagnostic.
launch_exit=0
device shell -T "
    if pidof $package; then
        echo 'Target process already exists' >&2
        exit 1
    else
        pidof_status=\$?
        [ \"\$pidof_status\" -eq 1 ] || exit \"\$pidof_status\"
    fi
    echo 'before_launch_pid=none'
    am start -W --user current -a android.intent.action.MAIN -c android.intent.category.LAUNCHER \
        -n $component --es maui_probe_run_id $run_id --ei maui_probe_delay_ms $delay_ms
" > "$capture_dir/launch.txt" 2>&1 || launch_exit=$?
printf 'launch_exit=%s\n' "$launch_exit" >> "$capture_dir/capture.txt"

# Let the bounded trace finish without polling the device during launch.
sleep 15
device logcat -d -v threadtime -s 'MauiStartupProbe:V' |
    awk -v run="run=$run_id " 'index($0, run)' > "$capture_dir/checkpoint.log" ||
    printf 'checkpoint_collection=failed\n' >> "$capture_dir/capture.txt"
if app_pid=$(device shell -T pidof "$package") && [[ "$app_pid" =~ ^[1-9][0-9]*$ ]]; then
    printf 'observed_pid=%s\n' "$app_pid" >> "$capture_dir/capture.txt"
fi

for (( attempt = 0; attempt < 10; attempt++ )); do
    trace_state=$(device shell -T "if [ -d /proc/$trace_pid ]; then echo running; else echo finished; fi") ||
        fail 'Could not check whether the trace had finished.'
    [[ "$trace_state" == finished ]] && break
    sleep 1
done
[[ "$trace_state" == finished ]] || fail "Timed out waiting for Perfetto to finish. Device trace: $remote_trace"
device pull "$remote_trace" "$capture_dir/startup.pftrace" > "$capture_dir/perfetto-pull.txt" 2>&1 ||
    fail "Could not pull the trace. Device trace: $remote_trace"
[[ -s "$capture_dir/startup.pftrace" ]] || fail 'Perfetto returned an empty trace.'
if ! device shell -T rm "$remote_trace"; then
    printf 'Startup probe: could not clean up the device trace: %s\n' "$remote_trace" >&2
    printf 'device_trace_cleanup=failed\n' >> "$capture_dir/capture.txt"
fi

(( launch_exit == 0 )) && grep -Eq '^Status: ok[[:space:]]*$' "$capture_dir/launch.txt" ||
    fail 'The cold-process launch did not complete successfully; see launch.txt.'
[[ "$app_pid" =~ ^[1-9][0-9]*$ ]] || fail 'Could not identify a single live probe PID.'

printf 'status=captured_for_review\n' >> "$capture_dir/capture.txt"
printf 'Captured raw evidence in %s. Inspect the trace and checkpoint independently.\n' "$capture_dir"
