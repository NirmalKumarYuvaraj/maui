INCLUDE PERFETTO MODULE android.startup.startups;

-- Surface timelines end at GPU completion/posting. Only the linked display
-- timeline can supply a candidate present timestamp; it does not prove visibility.
SELECT
  launch.startup_id,
  launch.startup_type,
  launch.ts AS launch_ts_ns,
  startup_process.pid,
  startup_process.upid,
  app.id AS app_slice_id,
  app.layer_name,
  app.surface_frame_token,
  app.display_frame_token,
  app.is_buffer,
  app.present_type AS app_present_type,
  app.jank_type AS app_jank_type,
  display.id AS display_slice_id,
  display_process.pid AS display_pid,
  display_process.name AS display_process,
  display.present_type AS display_present_type,
  display.jank_type AS display_jank_type,
  CASE WHEN display.dur > 0 THEN display.ts + display.dur END AS display_end_ts_ns,
  CASE
    WHEN startup_process.upid IS NULL THEN 'missing_launch_process'
    WHEN app.id IS NULL THEN 'missing_app_surface'
    WHEN display.id IS NULL THEN 'missing_display_link'
    WHEN app.present_type = 'Dropped Frame' OR display.present_type = 'Dropped Frame' THEN 'dropped'
    WHEN app.jank_type LIKE '%Dropped Frame%' OR display.jank_type LIKE '%Dropped Frame%' THEN 'dropped'
    WHEN app.is_buffer IS NOT 'Yes' OR app.layer_name IS NULL THEN 'missing_app_buffer'
    WHEN coalesce(app.present_type, '') NOT IN ('On-time Present', 'Early Present', 'Late Present') THEN 'unknown_app_present_state'
    WHEN coalesce(display.present_type, '') NOT IN ('On-time Present', 'Early Present', 'Late Present') THEN 'unknown_display_present_state'
    WHEN coalesce(display.dur, -1) <= 0 OR display.ts + display.dur < app.ts THEN 'invalid_display_timestamp'
    ELSE 'needs_visibility_review'
  END AS candidate_status
FROM android_startups AS launch
LEFT JOIN android_startup_processes AS startup_process USING (startup_id)
LEFT JOIN actual_frame_timeline_slice AS app
  ON app.upid = startup_process.upid AND app.ts >= launch.ts
  AND app.surface_frame_token > 0
LEFT JOIN flow AS frame_link ON frame_link.slice_out = app.id
LEFT JOIN actual_frame_timeline_slice AS display
  ON display.id = frame_link.slice_in AND display.display_frame_token = app.display_frame_token
  AND display.upid != app.upid
LEFT JOIN process AS display_process ON display_process.upid = display.upid
WHERE launch.package = 'com.microsoft.maui.startupprobe'
ORDER BY launch.ts, display_end_ts_ns, app.ts;

SELECT
  process.pid,
  process.upid,
  slice.ts AS ts_ns,
  slice.dur AS dur_ns,
  slice.name
FROM slice
JOIN thread_track ON thread_track.id = slice.track_id
JOIN thread USING (utid)
JOIN process USING (upid)
WHERE slice.name IN ('MauiStartupProbe.ActivityCreate', 'MauiStartupProbe.MemoryCheckpoint')
ORDER BY slice.ts;

SELECT name, idx, severity, value
FROM stats
WHERE value != 0 AND severity IN ('data_loss', 'error')
ORDER BY severity, name, idx;

SELECT
  (SELECT count(*) FROM windowmanager) AS window_snapshots,
  (SELECT count(*) FROM surfaceflinger_layers_snapshot) AS layer_snapshots,
  (SELECT count(*) FROM stats WHERE value != 0 AND severity IN ('data_loss', 'error')) AS trace_problems;

SELECT
  launch.startup_id AS process_launch_id,
  launched.pid,
  launched.upid,
  birth.ts AS process_start_ts_ns
FROM android_startups AS launch
JOIN android_startup_processes AS launched USING (startup_id)
JOIN process ON process.upid = launched.upid
JOIN ftrace_event AS birth ON birth.ts = process.start_ts
  AND birth.name = 'task_newtask' AND extract_arg(birth.arg_set_id, 'pid') = launched.pid
WHERE launch.package = 'com.microsoft.maui.startupprobe'
  AND birth.ts BETWEEN launch.ts AND launch.ts_end;
