# CultureGuard review guidance

For changes to the runner, check that each culture runs in an isolated
process and that retries use the same culture, project and test filters.
Flag missing results or failed discovery that can appear as a passing run.
Distinguish failures in every culture from culture-specific regressions.

For report parsing and comparison, check test identities with parameterized
cases, duplicate display names and different target frameworks. Use ordinal
comparisons for machine identifiers and invariant formatting for wire data.
Preserve culture-sensitive behavior in intentional sample failures.

For GitHub Actions changes, check that untrusted test names and paths cannot
become shell commands or workflow directives. Verify exit codes and outputs
for successful runs, detected failures and configuration errors separately.

Report a concrete failing input or reproduction for each finding. Prefer a
small regression test and review comments over automatic edits.
