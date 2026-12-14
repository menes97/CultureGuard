# CultureGuard

[![CI](https://github.com/menes97/CultureGuard/actions/workflows/ci.yml/badge.svg)](https://github.com/menes97/CultureGuard/actions/workflows/ci.yml) · [Türkçe](README.tr.md) · [MIT](LICENSE)

**Which of your .NET tests fail when the machine speaks Turkish?**

CultureGuard runs an existing test project in a fresh process per culture, compares the results and reruns suspicious cases. You can use it without adding attributes or a package reference to your tests.

```csharp
Assert.Equal("FILE", "file".ToUpper());
```

| Expression | en-US | tr-TR | de-DE | ar-SA |
|---|---|---|---|---|
| `"file".ToUpper()` | FILE | **FİLE** | FILE | FILE |
| `"file".ToUpperInvariant()` | FILE | FILE | FILE | FILE |

For a machine identifier, invariant casing or an ordinal comparison may be appropriate. For text meant for a reader, decide which culture the test should use.

## Try it in a minute

Install the .NET 10 SDK, then run the bundled examples.

```sh
git clone https://github.com/menes97/CultureGuard.git
cd CultureGuard
dotnet run --project src/CultureGuard -- samples/CultureGuard.CultureProbe
dotnet run --project src/CultureGuard -- samples/CultureGuard.SampleTests --json cultureguard.json
```

The first command that runs tests should exit **0**. The second intentionally exits **1**. Open `cultureguard.json` and look for `CultureDependent` and `failingCultures`. Terminal messages are currently in Turkish. JSON field names are in English.

## Run your own project

```sh
dotnet run --project src/CultureGuard -- ../MyApp.Tests/MyApp.Tests.csproj -f net8.0 --cultures en-US,tr-TR,de-DE,ar-SA --json cultureguard.json
```

You need the SDK required by the project and the matching runtime. Use one SDK-style test project at a time. Pass `-f` for multi-target projects. The default cultures are the four shown above.

| Runner | How it works |
|---|---|
| xUnit v3 executable | Uses the native runner's `-culture` and XML output |
| xUnit v2, NUnit, MSTest | Uses classic VSTest, the project's adapter, a .NET startup hook in testhost and TRX results |

The VSTest path requires Microsoft.NET.Test.Sdk and a compatible adapter. The [adapter checks](eng/check-adapters.py) read both culture names **inside the test method** on .NET 8 and 10. Microsoft.Testing.Platform projects are outside this preview. Test code can override culture after startup.

| Option | Effect |
|---|---|
| `--no-build` | Use existing build output |
| `-c Release` | Change configuration from Debug |
| `--timeout 180` | Allow 180 seconds per test process |
| `--no-rerun` | Skip confirmation, useful for a quick first look |
| `--json -` | Write JSON to stdout |

Run only trusted projects. Builds and tests execute code with your permissions. Repeated runs can change files or external services. Reports can contain local paths, assertion messages and test data.

## Read the result

- **0** No failing tests detected. Check `ambiguousMatch` for cases that could not be reliably paired across cultures.
- **1** Review the findings. A test may fail in certain cultures, fail everywhere, or behave inconsistently on rerun.
- **2** The run could not be completed. Check the build, runner, culture list and report.

A repeatable difference is a lead. It can be caused by the assertion itself, test order, cached state or the library under test. Parameterized test names can change with formatting. An unmatched passing row alone should never be presented as a confirmed failure.

## Findings from real projects

- [Humanizer #2039](https://github.com/Humanizr/Humanizer/pull/2039) investigates how the culture used when initializing English inflection rules can influence later matches.
- [NJsonSchema #1959](https://github.com/RicoSuter/NJsonSchema/pull/1959) covers the minus sign emitted for a negative `long` default in generated C#.

These are proposed fixes. The links show their current review status.

## Build and test

```sh
dotnet build CultureGuard.sln
dotnet test tests/CultureGuard.Tests/CultureGuard.Tests.csproj --no-build
dotnet pack src/CultureGuard/CultureGuard.csproj -c Release -o artifacts/feed
dotnet tool install CultureGuard --tool-path artifacts/tools --source artifacts/feed --version 0.2.0-preview.1
```

The install command uses the local build. For a CI example see [the workflow](.github/workflows/ci.yml). If you find a false positive, please include your runner, target framework, cultures and a minimal, sanitized example in an [issue](https://github.com/menes97/CultureGuard/issues).
