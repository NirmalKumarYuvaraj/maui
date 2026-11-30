using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Android.App;
using Android.OS;
using Android.Util;
using Microsoft.Maui;
using Microsoft.Maui.Hosting;

namespace Maui.Controls.Sample.StartupProbe;

[Activity(Name = "com.microsoft.maui.startupprobe.MainActivity", MainLauncher = true, Exported = true, Theme = "@style/Maui.MainTheme.NoActionBar")]
public sealed class MainActivity : MauiAppCompatActivity
{
	const string LogTag = "MauiStartupProbe";

	string? _runId;
	int _delayMs;
	bool _checkpointScheduled;

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		var runId = Intent?.GetStringExtra("maui_probe_run_id");
		var delayMs = Intent?.GetIntExtra("maui_probe_delay_ms", -1) ?? -1;
		if (Guid.TryParseExact(runId, "N", out _) && delayMs is >= 250 and <= 5000)
		{
			_runId = runId;
			_delayMs = delayMs;
		}
		else if (runId is not null)
		{
			Log.Warn(LogTag, "Invalid probe run ID or checkpoint delay.");
		}

		Trace.BeginSection("MauiStartupProbe.ActivityCreate");
		try
		{
			base.OnCreate(savedInstanceState);
		}
		finally
		{
			Trace.EndSection();
		}
	}

	public override void OnWindowFocusChanged(bool hasFocus)
	{
		base.OnWindowFocusChanged(hasFocus);
		if (!hasFocus || _runId is not { } runId || _checkpointScheduled)
			return;

		_checkpointScheduled = true;
		var triggerNs = SystemClock.ElapsedRealtimeNanos();
		if (Window?.DecorView.PostDelayed(() => SampleMemory(runId, triggerNs), _delayMs) != true)
			Log.Warn(LogTag, $"checkpoint_failed run={runId} reason=callback_not_posted");
	}

	void SampleMemory(string runId, long triggerNs)
	{
		if (IsFinishing || IsDestroyed || !HasWindowFocus)
		{
			Log.Warn(LogTag, $"checkpoint_failed run={runId} reason=activity_not_focused");
			LogBuildIdentity(runId, Process.MyPid());
			return;
		}

		var pid = Process.MyPid();
		Trace.BeginSection("MauiStartupProbe.MemoryCheckpoint");
		try
		{
			var managedStartNs = SystemClock.ElapsedRealtimeNanos();
			var managedBytes = GC.GetTotalMemory(forceFullCollection: false);
			var managedEndNs = SystemClock.ElapsedRealtimeNanos();

			using var memory = new Debug.MemoryInfo();
			var pssReason = "none";
			int? pssKiB = null;
			var pssStartNs = SystemClock.ElapsedRealtimeNanos();
			try
			{
				Debug.GetMemoryInfo(memory);
				var totalPss = memory.TotalPss;
				if (totalPss > 0)
					pssKiB = totalPss;
				else
					pssReason = "no_process_pss";
			}
			catch (Java.Lang.SecurityException)
			{
				pssReason = "permission_denied";
			}
			var pssEndNs = SystemClock.ElapsedRealtimeNanos();

			Log.Info(LogTag, FormattableString.Invariant(
				$"checkpoint run={runId} pid={pid} trigger_ns={triggerNs} delay_ms={_delayMs} managed_start_ns={managedStartNs} managed_end_ns={managedEndNs} managed_bytes={managedBytes} pss_start_ns={pssStartNs} pss_end_ns={pssEndNs} pss_reason={pssReason} pss_kib={pssKiB?.ToString(CultureInfo.InvariantCulture) ?? "null"}"));
		}
		finally
		{
			Trace.EndSection();
		}

		LogBuildIdentity(runId, pid);
	}

	static void LogBuildIdentity(string runId, int pid)
	{
		var appAssembly = typeof(ProbeApp).Assembly;
		var buildId = appAssembly.GetCustomAttributes<AssemblyMetadataAttribute>()
			.FirstOrDefault(attribute => attribute.Key == "MauiStartupProbeBuildId")?.Value;
		Log.Info(LogTag, $"build run={runId} pid={pid} id={buildId ?? "unknown"}");
		Log.Info(LogTag, FormattableString.Invariant(
			$"runtime run={runId} pid={pid} framework={RuntimeInformation.FrameworkDescription} arch={RuntimeInformation.ProcessArchitecture} debugger_attached={System.Diagnostics.Debugger.IsAttached}"));
		LogAssembly(runId, pid, appAssembly);
		LogAssembly(runId, pid, typeof(MauiApp).Assembly);
		LogAssembly(runId, pid, typeof(Microsoft.Maui.Controls.Application).Assembly);
		LogAssembly(runId, pid, typeof(Microsoft.Maui.Controls.Xaml.StaticResourceExtension).Assembly);
	}

	static void LogAssembly(string runId, int pid, Assembly assembly)
	{
		var name = assembly.GetName();
		var informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
		Log.Info(LogTag, FormattableString.Invariant(
			$"assembly run={runId} pid={pid} name={name.Name} version={name.Version} mvid={assembly.ManifestModule.ModuleVersionId} informational_version={informationalVersion ?? "unknown"}"));
	}
}
