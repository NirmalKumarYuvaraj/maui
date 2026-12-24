# .NET MAUI net11 audit: 2026-12-24

| Field | Result |
| --- | --- |
| Audit date | 2026-12-24 |
| Upstream | `https://github.com/dotnet/maui.git` |
| Target branch | `net11` |
| Upstream SHA | `fd090873defe1e13dff6b2181cc4a15282157c4b` |
| Audit branch | `audit/net11-2026-12-24` |
| Worktree | `/Users/nirmalkumaryuvaraj/Documents/Github/maui-worktrees/maui-audit-net11-2026-12-24` |
| Starting chunk | 16 (`358 % 18`) |
| Chunks investigated | 16 (Shell routing and URI parsing); 17 (Essentials pure logic) |
| Completed | 16, 17 |
| Blocked | None |
| Not started | 0-15 |
| `CONFIRMED_ISSUES` / target | 10 / 10 |
| Target achieved | Yes; stopped after chunk 17 |

See the [persistent chunk tracker](../net11-chunk-tracker.md).

## Confirmed findings

| # | Chunk | Finding |
| --- | ---: | --- |
| 001 | 16 | [Shell URI normalization truncates a query value at a second `?`](001-controls-shell-query-truncation.md). |
| 002 | 16 | [Shell navigation state drops the query when it removes a generated path segment](002-controls-shell-navigation-state-query-loss.md). |
| 003 | 16 | [An encoded plus becomes a space when assigned to a Shell path query property](003-controls-shell-path-parameter-double-decode.md). |
| 004 | 16 | [The `int` route constraint rejects `-7` under `fa-IR`](004-controls-shell-integer-constraint-culture.md). |
| 005 | 16 | [A colon in a route default is misread as a constraint delimiter](005-controls-shell-route-default-colon.md). |
| 006 | 17 | [Copying a location replaces the measurement timestamp](006-essentials-location-copy-timestamp.md). |
| 007 | 17 | [Location rejects longitude `181` instead of projecting it to `-179`](007-essentials-location-longitude-projection.md). |
| 008 | 17 | [Location accepts `NaN` as a latitude](008-essentials-location-nan-latitude.md). |
| 009 | 17 | [Form-encoded spaces in query names are left as `+`](009-essentials-query-parameter-name-decoding.md). |
| 010 | 17 | [A downgrade to the original version changes `FirstInstalledVersion`](010-essentials-first-installed-version-downgrade.md). |

Each finding has one filtered xUnit failure on `net11.0` (macOS arm64) with a local TRX. The ten read-only duplicate searches returned no possible matches.

## Discarded candidates

| Candidate | Reason not counted |
| --- | --- |
| `ShellUriHandler.ConvertToStandardFormat`: an empty or query-only route | No supported behavior was established for these inputs; no reproduction ran. |
| `ShellUriHandler.FormatUri`: raw backslashes in query values | A raw backslash is not valid URI query data; no supported-input defect was established. |
| `ShellNavigationQueryParameters.Contains`: object dictionary pair equality | Excluded from the URI and route parsing investigation; no reproduction ran. |
| Relative `GoToAsync` with a template route | The existing `RelativeNavigation_WithTemplateRoute` test explicitly documents and expects this limitation. |
| Absolute URI fragments in `ConvertToStandardFormat` | The parser stores fragments on `ShellNavigationRequest`, but no consuming navigation behavior or supported fragment contract was established. |

## Environmental failure and recovery

The worktree had no local SDK. The checkout's `global.json` requests `11.0.102-servicing.26613.109`; the host selected `11.0.101`. The repository bootstrap requested the pinned SDK and reported an installed `11.0.102`, but restore failed.

Command from the audit worktree:

```sh
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true ./build.sh -restore
```

Result: **exit code 1**, 0 warnings, 37 errors. The worktree-local SDK's `Microsoft.NET.Sdk.ImportWorkloads.targets(16,3)` reported:

```text
error MSB4019: The imported project "/Users/nirmalkumaryuvaraj/Documents/Github/maui-worktrees/maui-audit-net11-2026-12-24/.dotnet/sdk-manifests/11.0.100/microsoft.net.sdk.android/37.2.31/WorkloadManifest.targets" was not found.
```

This error was reported before test execution for the Controls, Graphics, Core, Essentials, XAML, and SourceGen unit test projects. The initial attempt at chunk 16 stopped without confirming any findings. No build diagnostic was counted as a product bug.

The resumed run re-fetched `net11` and matched the original audit SHA. The repository's host-only target-framework properties allowed the worktree's local SDK to build `Microsoft.Maui.BuildTasks.slnf` with `-p:BuildTaskOnlyBuild=true` (exit 0, 0 warnings, 0 errors), and then build and run filtered managed xUnit tests without the solution-wide workload restore.

```sh
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true ./.dotnet/dotnet build ./Microsoft.Maui.BuildTasks.slnf --nologo --verbosity minimal -p:BuildTaskOnlyBuild=true -p:IncludeAndroidTargetFrameworks=false -p:IncludeIosTargetFrameworks=false -p:IncludeMacCatalystTargetFrameworks=false -p:IncludeWindowsTargetFrameworks=false -p:IncludeTizenTargetFrameworks=false
```

## Safety verification

The audit branch stayed at the fetched SHA. `git status --short` showed only uncommitted reproduction tests and local Markdown reports. No production source changed. The original worktree was left untouched. No commits, pushes, pull requests, issues, or issue comments were made.
