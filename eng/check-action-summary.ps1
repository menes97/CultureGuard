$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'action-summary.ps1')

# A runner gives each step a separate summary file. Exercise the formatter
# here with a private file, never the previous step's GITHUB_STEP_SUMMARY.
$old = $env:GITHUB_STEP_SUMMARY
$path = [IO.Path]::GetTempFileName()
try {
    $env:GITHUB_STEP_SUMMARY = $path
    $report = [pscustomobject]@{
        summary = [pscustomobject]@{ totalTests = 1; passedEverywhere = 1; cultureDependent = 0 }
        cultures = @('en-US', 'tr-TR')
        tests = @()
    }
    Write-ReportSummary -ExitCode 0 -Report $report -CultureDependentCount 0
    $report.summary.passedEverywhere = 0
    $report.summary.cultureDependent = 1
    $report.tests = @([pscustomobject]@{
        category = 'CultureDependent'
        displayName = "case`n## injected" + [char]96 + 'value'
        passingCultures = @('en-US')
        failingCultures = @('tr-TR')
    })
    Write-ReportSummary -ExitCode 1 -Report $report -CultureDependentCount 1
    Write-ErrorSummary -ExitCode 2 -StatusDetail '' -DetailMessage 'No JSON report was produced.'
    $summary = [IO.File]::ReadAllText($path)
    foreach ($text in '**Passed**', '**Failed**', '**Error**', 'Culture-specific failures | 1', 'case ## injected', 'tr-TR', 'No JSON report') {
        if (!$summary.Contains($text)) { throw "Missing summary content: $text" }
    }
    if ($summary -match '(?m)^## injected') { throw 'Test name escaped its code span.' }
}
finally {
    $env:GITHUB_STEP_SUMMARY = $old
    [IO.File]::Delete($path)
}
