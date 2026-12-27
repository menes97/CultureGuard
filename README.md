# CultureGuard

[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=menes97_CultureGuard&metric=alert_status)](https://sonarcloud.io/project/overview?id=menes97_CultureGuard) [![Maintainability](https://sonarcloud.io/api/project_badges/measure?project=menes97_CultureGuard&metric=sqale_rating)](https://sonarcloud.io/project/overview?id=menes97_CultureGuard) [![Security](https://sonarcloud.io/api/project_badges/measure?project=menes97_CultureGuard&metric=security_rating)](https://sonarcloud.io/project/overview?id=menes97_CultureGuard)

[![CI](https://github.com/menes97/CultureGuard/actions/workflows/ci.yml/badge.svg)](https://github.com/menes97/CultureGuard/actions/workflows/ci.yml) · [Türkçe](https://github.com/menes97/CultureGuard/blob/main/README.tr.md) · [MIT](https://github.com/menes97/CultureGuard/blob/main/LICENSE)

**Which of your .NET tests fail when the machine speaks Turkish?**

CultureGuard runs an existing test project in a fresh process per culture, compares the results and reruns suspicious cases. You can use it without adding attributes or a package reference to your tests.

```csharp
Assert.Equal("FILE", "file".ToUpper());
```

| Expression | en-US | tr-TR | de-DE | ar-SA | th-TH |
|---|---|---|---|---|---|
| `"file".ToUpper()` | FILE | **FİLE** | FILE | FILE | FILE |
| `"file".ToUpperInvariant()` | FILE | FILE | FILE | FILE | FILE |

For a machine identifier, invariant casing or an ordinal comparison may be appropriate. For text meant for a reader, decide which culture the test should use.

## Merged upstream

[Humanizer #2039](https://github.com/Humanizr/Humanizer/pull/2039) fixed a bug that surfaced in a CultureGuard run under `tr-TR`. When Humanizer first loaded its English rules under Turkish culture, `"PSEUDOPODIUM".Pluralize()` returned `PSEUDOPODIUMS` instead of `PSEUDOPODIA`. Switching to `en-US` afterwards left the cached rules unchanged.

The [merged fix](https://github.com/Humanizr/Humanizer/commit/0f2420becbd59ea41c8f0d8725659f1da5a1260f) uses invariant matching for built-in English rules and preserves culture-sensitive matching for custom rules.

- [SmartFormat #552](https://github.com/axuno/SmartFormat/pull/552) fixed parsing of negative alignment and substring arguments under `ar-SA`. The format string uses an ASCII minus even when the local negative sign includes a directional mark.
- [SmartFormat #554](https://github.com/axuno/SmartFormat/pull/554) fixed argument and list index parsing under `ar-SA` so `-0` selects the first item and `-1` is rejected as invalid.
- [Cronos #103](https://github.com/HangfireIO/Cronos/pull/103) made a daylight saving time test parse its fixed timestamp with the invariant culture.
- [DynamicExpresso #384](https://github.com/dynamicexpresso/DynamicExpresso/pull/384) made tests independent of localized diagnostic text and negative signs.
- [iCal.NET #1054](https://github.com/ical-org/ical.net/pull/1054) formatted interpolated iCalendar dates in a recurrence test fixture with `FormattableString.Invariant` so they stay Gregorian under `th-TH` and `ar-SA`.
- [libphonenumber-csharp #557](https://github.com/twcclegg/libphonenumber-csharp/pull/557) switched `MetadataFilter` field identifier sets and maps to ordinal comparison so malformed input with an extra parenthesis is rejected under `th-TH`.
- [NCalc #671](https://github.com/ncalc/ncalc/pull/671) (production fix) fixed `LIKE` handling of escaped metacharacters under `th-TH`.
- [NCalc #672](https://github.com/ncalc/ncalc/pull/672) (test fix) made casing and Gregorian date tests culture-independent.
- [IbanNet #469](https://github.com/skwasjer/IbanNet/pull/469) (test fix) fixed localized exception message assertions.
- [RulesEngine #794](https://github.com/microsoft/RulesEngine/pull/794) (test fix) removed culture dependencies in test fixtures.
- [Markdig #1006](https://github.com/xoofx/markdig/pull/1006) (test fix) fixed two source-position snapshot tests under `ar-SA`.
- [Serilog #2367](https://github.com/serilog/serilog/pull/2367) by maintainer `nblumhardt` addressed our reports ([#2363](https://github.com/serilog/serilog/issues/2363), [#2364](https://github.com/serilog/serilog/issues/2364), [#2366](https://github.com/serilog/serilog/issues/2366)) covering `DateOnly` formatting and casing.
- [Handlebars.Net #713](https://github.com/Handlebars-Net/Handlebars.Net/pull/713) landed the same Turkish casing test fix separately (our PR [#712](https://github.com/Handlebars-Net/Handlebars.Net/pull/712) was closed unmerged).

## Install the preview

**Thai calendar check.** `0.4.0-preview.1` adds `th-TH` to the default cultures. With the standard Thai Buddhist calendar, `new DateTime(2016, 1, 1).ToString("yyyy-MM-dd")` produces `2559-01-01`. A test that expects a Gregorian date can reveal a missing format provider.

Both the published `0.6.0-preview.1` package and the `v0.6.0-preview.1` GitHub Action default to five cultures: `en-US,tr-TR,de-DE,ar-SA,th-TH`. Pass `--cultures` to run a custom list. An explicit list replaces the defaults.

With the .NET 10 SDK installed, get [CultureGuard 0.6.0-preview.1 from NuGet](https://www.nuget.org/packages/CultureGuard/0.6.0-preview.1) and run it against a test project you trust.

```sh
dotnet tool install --global CultureGuard --version 0.6.0-preview.1
cultureguard path/to/MyApp.Tests.csproj
```

For a one-off run, use `dnx CultureGuard@0.6.0-preview.1 path/to/MyApp.Tests.csproj`.

For a project-specific install, replace `--global` with `--tool-path ./tools` and run `./tools/cultureguard`.

## Try it in a minute

Install the .NET 10 SDK, then run the bundled examples.

```sh
git clone https://github.com/menes97/CultureGuard.git
cd CultureGuard
dotnet run --project src/CultureGuard -- samples/CultureGuard.CultureProbe
dotnet run --project src/CultureGuard -- samples/CultureGuard.SampleTests --json cultureguard.json
```

The first command that runs tests should exit **0**. The second intentionally exits **1**. Open `cultureguard.json` and look for `CultureDependent` and `failingCultures`. Terminal output, help and error messages default to English; pass `--lang tr` for Turkish. Test cultures and JSON field names are unaffected by `--lang`.

## Run your own project

```sh
dotnet run --project src/CultureGuard -- ../MyApp.Tests/MyApp.Tests.csproj -f net8.0 --json cultureguard.json
```

You need the SDK required by the project (including any version pinned in `global.json`) and the matching runtime. Use one SDK-style test project at a time. Pass `-f` for multi-target projects. By default it runs `en-US,tr-TR,de-DE,ar-SA,th-TH`. Pass `--cultures` to replace the defaults with a custom list.

| Runner | How it works |
|---|---|
| xUnit v3 executable | Uses the native runner's `-culture` and XML output |
| xUnit v2, NUnit, MSTest | Uses classic VSTest, the project's adapter, a .NET startup hook in testhost and TRX results |
| TUnit executable *(`0.6.0-preview.1`, experimental)* | Runs the built executable with `--report-trx` and the .NET startup hook |

The VSTest path requires Microsoft.NET.Test.Sdk and a compatible adapter. The [adapter checks](https://github.com/menes97/CultureGuard/blob/main/eng/check-adapters.py) read both culture names **inside the test method** on .NET 8 and 10. Microsoft.Testing.Platform support is experimental and limited to TUnit executables with `--report-trx`. Test code can override culture after startup.

| Option | Effect |
|---|---|
| `--lang <en\|tr>` | CLI output language (default: `en`, use `tr` for Turkish) |
| `--no-build` | Use existing build output |
| `-c Release` | Change configuration from Debug |
| `--timeout 180` | Allow 180 seconds per test process |
| `--no-rerun` | Skip confirmation, useful for a quick first look |
| `--json -` | Write JSON to stdout |

Run only trusted projects. Builds and tests execute code with your permissions. Repeated runs can change files or external services. Reports can contain local paths, assertion messages and test data.

**Older NUnit projects.** With NUnit 3.13.3 on Windows, we observed a `NamespaceTreeBuilder` stack overflow during test discovery under `th-TH`. The same suite completed with NUnit 3.14.0. If you see that error, update NUnit or pass `--cultures en-US,tr-TR,de-DE,ar-SA` to omit Thai for that project.

## GitHub Action

This repository ships a composite GitHub Action at the root ([`action.yml`](https://github.com/menes97/CultureGuard/blob/main/action.yml)) that builds CultureGuard directly from the action checkout (`github.action_path`) using `pwsh` on both Linux and Windows runners, with no public NuGet package dependency.

### Released `v0.6.0-preview.1`

```yaml
steps:
  - uses: actions/checkout@v4
  - uses: actions/setup-dotnet@v4
    with:
      dotnet-version: |
        8.0.x
        10.0.x
  - id: cultureguard
    uses: menes97/CultureGuard@v0.6.0-preview.1
    with:
      project: tests/MyApp.Tests/MyApp.Tests.csproj
      framework: net8.0
  - if: always() && steps.cultureguard.outputs.report != ''
    uses: actions/upload-artifact@v4
    with:
      name: cultureguard-report
      path: ${{ steps.cultureguard.outputs.report }}
```

- **Inputs:** `project` (required), `cultures` (optional, defaults to `en-US,tr-TR,de-DE,ar-SA,th-TH`, an explicit list replaces the defaults), `framework` (optional target framework moniker).
- **Outputs (`v0.6.0-preview.1`):** `report` — path to the generated JSON report file (populated even when findings cause exit code `1`; empty if an error occurs before report generation).
- **Exit codes:** Propagates CultureGuard's exit code directly (`0` clean, `1` findings, `2` configuration/build/runner error).

### Workflow summary and failure count

Available in the GitHub Action starting with `v0.6.0-preview.1`.

- **Job summary** shows the outcome, up to 20 culture-dependent tests and up to 32 cultures per list. Test names and inputs appear as single-line code spans. The JSON report contains the full results.
- **`culture-specific-failures`** returns the count in `summary.cultureDependent`. It also returns `0` when no valid report exists, so check the step outcome to establish success. The CLI exit codes and `report` output are unchanged.

Use `always()` to read the count even when tests fail.

```yaml
- id: cultureguard
  uses: menes97/CultureGuard@v0.6.0-preview.1
  with:
    project: tests/MyApp.Tests/MyApp.Tests.csproj
    framework: net8.0
- if: always()
  shell: pwsh
  run: |
    Write-Output "Culture-specific failures: $env:COUNT"
  env:
    COUNT: ${{ steps.cultureguard.outputs.culture-specific-failures }}
```

## Read the result

- **0** No failing tests detected. Check `ambiguousMatch` for cases that could not be reliably paired across cultures.
- **1** Review the findings. A test may fail in certain cultures, fail everywhere, or behave inconsistently on rerun.
- **2** The run could not be completed. Check the build, runner, culture list and report.

A repeatable difference is a lead. It can be caused by the assertion itself, test order, cached state or the library under test. Parameterized test names can change with formatting. An unmatched passing row alone should never be presented as a confirmed failure.

## Other findings from real projects

- [UnitsNet #1759](https://github.com/angularsen/UnitsNet/pull/1759) shows how a directional mark before a minus sign can break a Json.NET round trip under ar-SA.
- [Bogus #653](https://github.com/bchavez/Bogus/pull/653) shows how a Swedish test identifier can end up with 1390 as the birth year instead of 1970.
- [NJsonSchema #1959](https://github.com/RicoSuter/NJsonSchema/pull/1959) covers the minus sign emitted for a negative `long` default in generated C#.

These are proposed fixes. The links show their current review status.

## Local NuGet package and testing

Changes in `0.6.0-preview.1`

The GitHub Action now publishes a job summary and a `culture-specific-failures` count. The NuGet tool retains the existing CLI, JSON schema and five default cultures. The job summary is provided by the Action, not by installing the package.

Build, test and pack `CultureGuard` `0.6.0-preview.1` locally as a .NET tool with no external NuGet dependencies:

```sh
dotnet build CultureGuard.sln
dotnet test tests/CultureGuard.Tests/CultureGuard.Tests.csproj --no-build
dotnet pack src/CultureGuard/CultureGuard.csproj -c Release -o artifacts/feed
```

Install from the local feed into an isolated tool directory:

```sh
dotnet tool install CultureGuard --tool-path artifacts/tools --source artifacts/feed --version 0.6.0-preview.1
./artifacts/tools/cultureguard --version
./artifacts/tools/cultureguard samples/CultureGuard.CultureProbe
```

Or install into a repository-local tool manifest (`dotnet-tools.json`):

```sh
dotnet new tool-manifest
dotnet tool install CultureGuard --local --source artifacts/feed --version 0.6.0-preview.1
dotnet tool run cultureguard -- samples/CultureGuard.CultureProbe
```

The commands above install the locally built package. For a CI example including composite action smoke checks see [the workflow](https://github.com/menes97/CultureGuard/blob/main/.github/workflows/ci.yml). If you find a false positive, please include your runner, target framework, cultures and a minimal, sanitized example in an [issue](https://github.com/menes97/CultureGuard/issues).
