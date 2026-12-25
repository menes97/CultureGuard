function ConvertTo-SafeSingleLine {
    param(
        [AllowNull()]
        [string]$Value,
        [int]$MaxLength = 240
    )
    if ([string]::IsNullOrEmpty($Value)) {
        return ''
    }
    $clean = [regex]::Replace($Value, '[\r\n\t\u0085\u2028\u2029]+', ' ')
    $clean = [regex]::Replace($clean, '[\x00-\x1F\x7F-\x9F\u202A-\u202E\u2066-\u2069]', '')
    $clean = $clean.Trim()
    if ($MaxLength -gt 3 -and $clean.Length -gt $MaxLength) {
        $clean = $clean.Substring(0, $MaxLength - 3) + '...'
    }
    return $clean
}

function Format-SafeCodeSpan {
    param(
        [AllowNull()]
        [string]$Value,
        [int]$MaxLength = 240
    )
    $clean = ConvertTo-SafeSingleLine -Value $Value -MaxLength $MaxLength
    if ([string]::IsNullOrEmpty($clean)) {
        return '-'
    }
    $backtick = [char]96
    $maxTicks = 0
    foreach ($match in [regex]::Matches($clean, '\x60+')) {
        if ($match.Length -gt $maxTicks) {
            $maxTicks = $match.Length
        }
    }
    $fence = ([string]$backtick) * ($maxTicks + 1)
    if ($clean[0] -eq $backtick -or $clean[$clean.Length - 1] -eq $backtick) {
        return "$fence $clean $fence"
    }
    return "$fence$clean$fence"
}

function Format-CultureCodeList {
    param(
        [AllowNull()]
        [AllowEmptyCollection()]
        [object[]]$Cultures
    )
    $items = @($Cultures | ForEach-Object { [string]$_ } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if ($items.Count -eq 0) {
        return '-'
    }
    $shown = ($items | Select-Object -First 32 | ForEach-Object { Format-SafeCodeSpan -Value $_ -MaxLength 64 }) -join ', '
    if ($items.Count -gt 32) { $shown += ', ...' }
    return $shown
}

function Format-RawCulturesInput {
    param(
        [AllowNull()]
        [string]$RawCultures
    )
    if ([string]::IsNullOrWhiteSpace($RawCultures)) {
        return '-'
    }
    $parts = @($RawCultures -split ',' | ForEach-Object { $_.Trim() } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if ($parts.Count -eq 0) {
        return Format-SafeCodeSpan -Value $RawCultures -MaxLength 120
    }
    return Format-CultureCodeList -Cultures $parts
}

function Get-StringProperty {
    param(
        [AllowNull()]
        [object]$Object,
        [string]$Name
    )
    if ($null -eq $Object) {
        return ''
    }
    $prop = $Object.PSObject.Properties[$Name]
    if ($null -eq $prop -or $null -eq $prop.Value) {
        return ''
    }
    return [string]$prop.Value
}

function Get-IntProperty {
    param(
        [AllowNull()]
        [object]$Object,
        [string]$Name
    )
    if ($null -eq $Object) {
        return $null
    }
    $prop = $Object.PSObject.Properties[$Name]
    if ($null -eq $prop -or $null -eq $prop.Value) {
        return $null
    }
    $parsed = 0
    if ([int]::TryParse([string]$prop.Value, [System.Globalization.NumberStyles]::Integer, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$parsed)) {
        return $parsed
    }
    return $null
}

function Get-ArrayProperty {
    param(
        [AllowNull()]
        [object]$Object,
        [string]$Name
    )
    if ($null -eq $Object) {
        return @()
    }
    $prop = $Object.PSObject.Properties[$Name]
    if ($null -eq $prop -or $null -eq $prop.Value) {
        return @()
    }
    return @($prop.Value)
}

function Write-StepSummaryLines {
    param([string[]]$Lines)
    if ([string]::IsNullOrWhiteSpace($env:GITHUB_STEP_SUMMARY)) {
        return
    }
    try {
        $summaryDir = [System.IO.Path]::GetDirectoryName($env:GITHUB_STEP_SUMMARY)
        if (-not [string]::IsNullOrWhiteSpace($summaryDir) -and -not (Test-Path -LiteralPath $summaryDir)) {
            New-Item -ItemType Directory -Path $summaryDir -Force | Out-Null
        }
        $content = ($Lines -join "`n") + "`n`n"
        [System.IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, $content, [System.Text.UTF8Encoding]::new($false))
    }
    catch {
        [Console]::Error.WriteLine("[CultureGuard:SummaryWarning] Failed to write GITHUB_STEP_SUMMARY: $($_.Exception.Message)")
    }
}

function Write-ErrorSummary {
    param(
        [int]$ExitCode,
        [string]$StatusDetail,
        [string]$DetailMessage
    )
    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add('## CultureGuard')
    $lines.Add('')
    if ([string]::IsNullOrWhiteSpace($StatusDetail)) {
        $lines.Add(('Status: **Error** (exit code `{0}`)' -f $ExitCode))
    } else {
        $lines.Add(('Status: **Error** (exit code `{0}` - {1})' -f $ExitCode, $StatusDetail))
    }
    $lines.Add('')

    $hasMetadata = $false
    if (-not [string]::IsNullOrWhiteSpace($env:CG_PROJECT)) {
        $lines.Add(('- Project: {0}' -f (Format-SafeCodeSpan -Value $env:CG_PROJECT -MaxLength 240)))
        $hasMetadata = $true
    }
    if (-not [string]::IsNullOrWhiteSpace($env:CG_FRAMEWORK)) {
        $lines.Add(('- Framework: {0}' -f (Format-SafeCodeSpan -Value $env:CG_FRAMEWORK -MaxLength 64)))
        $hasMetadata = $true
    }
    if (-not [string]::IsNullOrWhiteSpace($env:CG_CULTURES)) {
        $lines.Add(('- Cultures: {0}' -f (Format-RawCulturesInput -RawCultures $env:CG_CULTURES)))
        $hasMetadata = $true
    }
    if ($hasMetadata) {
        $lines.Add('')
    }

    $lines.Add($DetailMessage)
    Write-StepSummaryLines -Lines $lines.ToArray()
}

function Write-ReportSummary {
    param(
        [int]$ExitCode,
        [object]$Report,
        [int]$CultureDependentCount
    )
    $summaryObj = $Report.summary
    $totalTests = Get-IntProperty -Object $summaryObj -Name 'totalTests'
    $passedEverywhere = Get-IntProperty -Object $summaryObj -Name 'passedEverywhere'
    $alwaysFailing = Get-IntProperty -Object $summaryObj -Name 'alwaysFailing'
    $inconsistentOnRerun = Get-IntProperty -Object $summaryObj -Name 'inconsistentOnRerun'
    $ambiguousMatch = Get-IntProperty -Object $summaryObj -Name 'ambiguousMatch'
    $skipped = Get-IntProperty -Object $summaryObj -Name 'skipped'

    $totalVal = if ($null -ne $totalTests) { $totalTests } else { 0 }
    $passedVal = if ($null -ne $passedEverywhere) { $passedEverywhere } else { 0 }
    $alwaysVal = if ($null -ne $alwaysFailing) { $alwaysFailing } else { 0 }
    $inconsistentVal = if ($null -ne $inconsistentOnRerun) { $inconsistentOnRerun } else { 0 }
    $ambiguousVal = if ($null -ne $ambiguousMatch) { $ambiguousMatch } else { 0 }
    $skippedVal = if ($null -ne $skipped) { $skipped } else { 0 }

    $statusWord = if ($ExitCode -eq 0) {
        'Passed'
    } elseif ($ExitCode -eq 1) {
        'Failed'
    } else {
        'Error'
    }

    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add('## CultureGuard')
    $lines.Add('')
    $lines.Add(('Status: **{0}** (exit code `{1}`)' -f $statusWord, $ExitCode))
    $lines.Add('')

    $projectDisplay = if (-not [string]::IsNullOrWhiteSpace($env:CG_PROJECT)) {
        $env:CG_PROJECT
    } else {
        Get-StringProperty -Object $Report -Name 'projectPath'
    }
    $lines.Add(('- Project: {0}' -f (Format-SafeCodeSpan -Value $projectDisplay -MaxLength 240)))

    $targetFramework = Get-StringProperty -Object $Report -Name 'targetFramework'
    $configuration = Get-StringProperty -Object $Report -Name 'configuration'
    if (-not [string]::IsNullOrWhiteSpace($targetFramework) -and -not [string]::IsNullOrWhiteSpace($configuration)) {
        $lines.Add(('- Framework: {0} ({1})' -f (Format-SafeCodeSpan -Value $targetFramework -MaxLength 64), (Format-SafeCodeSpan -Value $configuration -MaxLength 64)))
    } elseif (-not [string]::IsNullOrWhiteSpace($targetFramework)) {
        $lines.Add(('- Framework: {0}' -f (Format-SafeCodeSpan -Value $targetFramework -MaxLength 64)))
    }

    $runnerKind = Get-StringProperty -Object $Report -Name 'runnerKind'
    $frameworkKind = Get-StringProperty -Object $Report -Name 'frameworkKind'
    if (-not [string]::IsNullOrWhiteSpace($runnerKind) -and -not [string]::IsNullOrWhiteSpace($frameworkKind)) {
        $lines.Add(('- Runner: {0} ({1})' -f (Format-SafeCodeSpan -Value $runnerKind -MaxLength 64), (Format-SafeCodeSpan -Value $frameworkKind -MaxLength 64)))
    } elseif (-not [string]::IsNullOrWhiteSpace($runnerKind)) {
        $lines.Add(('- Runner: {0}' -f (Format-SafeCodeSpan -Value $runnerKind -MaxLength 64)))
    }

    $reportCultures = @(Get-ArrayProperty -Object $Report -Name 'cultures')
    $lines.Add(('- Cultures: {0}' -f (Format-CultureCodeList -Cultures $reportCultures)))
    $lines.Add('')

    $lines.Add('| Metric | Count |')
    $lines.Add('| --- | ---: |')
    $lines.Add(('| Total tests | {0} |' -f $totalVal))
    $lines.Add(('| Passed everywhere | {0} |' -f $passedVal))
    $lines.Add(('| Culture-specific failures | {0} |' -f $CultureDependentCount))
    $lines.Add(('| Always failing | {0} |' -f $alwaysVal))
    $lines.Add(('| Inconsistent on rerun | {0} |' -f $inconsistentVal))
    $lines.Add(('| Ambiguous match | {0} |' -f $ambiguousVal))
    $lines.Add(('| Skipped | {0} |' -f $skippedVal))
    $lines.Add('')

    if ($CultureDependentCount -gt 0) {
        $lines.Add(('### Culture-Specific Failures ({0})' -f $CultureDependentCount))
        $lines.Add('')

        $allTests = @(Get-ArrayProperty -Object $Report -Name 'tests')
        $cultureDependentTests = @($allTests | Where-Object {
            $null -ne $_ -and (Get-StringProperty -Object $_ -Name 'category') -eq 'CultureDependent'
        })

        if ($cultureDependentTests.Count -eq 0) {
            $lines.Add('See the JSON report for culture-specific failure details.')
        } else {
            $maxListed = 20
            $limit = [Math]::Min($cultureDependentTests.Count, $maxListed)
            for ($i = 0; $i -lt $limit; $i++) {
                $item = $cultureDependentTests[$i]
                $displayName = Get-StringProperty -Object $item -Name 'displayName'
                if ([string]::IsNullOrWhiteSpace($displayName)) {
                    $displayName = Get-StringProperty -Object $item -Name 'fullyQualifiedMethodName'
                }
                $nameSpan = Format-SafeCodeSpan -Value $displayName -MaxLength 240
                $failingList = Format-CultureCodeList -Cultures @(Get-ArrayProperty -Object $item -Name 'failingCultures')
                $passingList = Format-CultureCodeList -Cultures @(Get-ArrayProperty -Object $item -Name 'passingCultures')
                $notRunItems = @(Get-ArrayProperty -Object $item -Name 'notRunCultures')

                $entry = '- {0} · failed {1} · passed {2}' -f $nameSpan, $failingList, $passingList
                if ($notRunItems.Count -gt 0) {
                    $entry += ' · missing {0}' -f (Format-CultureCodeList -Cultures $notRunItems)
                }
                $lines.Add($entry)
            }

            if ($cultureDependentTests.Count -gt $maxListed) {
                $lines.Add('')
                $lines.Add(('_Showing first {0} of {1} culture-specific failures. See the JSON report for the full list._' -f $maxListed, $cultureDependentTests.Count))
            }
        }
    } else {
        if ($ExitCode -eq 1) {
            $lines.Add('No culture-specific failures detected. The run failed due to always-failing or inconsistent tests.')
        } else {
            $lines.Add('No culture-specific failures detected.')
        }
        if ($ambiguousVal -gt 0) {
            $lines.Add('')
            $lines.Add('Ambiguous matches have zero failing runs and do not fail the workflow.')
        }
    }

    Write-StepSummaryLines -Lines $lines.ToArray()
}
