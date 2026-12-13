# Coding Challenge Requirements
## Overview
The power traders require an intra-day report to give them their day ahead power position. The report should output the aggregated volume per hour to a CSV file based upon a configurable schedule.

## Requirements
1. Must be implemented as a .Net Core (preferably using an in-support version) application using either C# or F# (dotnet new console or dotnet new worker are good possible starting points).
2. All trade positions must be aggregated per hour (local/wall clock time). Note that for a given day, the actual local start time of the day is 23:00 (11 pm) on the previous day. Local time is in the Europe/London (Dublin, Edinburgh, Lisbon, London in Microsoft Windows) time zone.
3. CSV output format must be two columns, Local Time (format 24-hour HH:MM e.g. 13:00) and Volume and the first row must be a header row.
4. CSV filename must be PowerPosition_YYYYMMDD_HHMM.csv where YYYYMMDD is year/month/day e.g. 20141220 for 20 Dec 2014 and HHMM is 24hr time hour and minutes e.g. 1837. The date and time are the local time of extract.
5. The folder path for storing the CSV file can be either supplied on the command line or read from a configuration file.
6. An extract must run at a scheduled time interval; every X minutes where the actual interval X is passed on the command line or stored in a configuration file. This extract does not have to run exactly on the minute and can be within +/- 1 minute of the configured interval.
7. It is not acceptable to miss a scheduled extract.
8. An extract must run when the application first starts and then run at the interval specified as above.
9. The application must provide adequate logging for production support to diagnose any issues.

## Additional Notes
An assembly (.netstandard 2.0) has been provided (PowerService.dll) that must be used to interface with the "trading system". A single interface is provided to retrieve power trades for a specified date. Two methods are provided, one is a synchronous implementation (`IEnumerable<PowerTrade> GetTrades(DateTime date);`) and the other is asynchronous (`Task<IEnumerable<PowerTrade>> GetTradesAsync(DateTime date);`). The implementation can use either of these methods. The class PowerService is the actual implementation of this service. The date argument should be the date to retrieve the power position (volume) for.
The PowerTrade class contains an array of PowerPeriods for the given day. The period number starts at 1, which is the first period of the day and starts at 23:00 (11 pm) on the previous day. 
The completed solution must include all source code and be able to be compiled from source. It may be delivered as a cloud storage link to a zip file or a link to a hosted source control repository.

## Example
Given that the call to `PowerService.GetTrades` returns the following trade positions:

**Trade 1**

| Date     | Period | Volume |
|----------|-------:|-------:|
| 1/4/2015 |      1 |    100 |
|          |      2 |    100 |
|          |      3 |    100 |
|          |      4 |    100 |
|          |      5 |    100 |
|          |      6 |    100 |
|          |      7 |    100 |
|          |      8 |    100 |
|          |      9 |    100 |
|          |     10 |    100 |
|          |     11 |    100 |
|          |     12 |    100 |
|          |     13 |    100 |
|          |     14 |    100 |
|          |     15 |    100 |
|          |     16 |    100 |
|          |     17 |    100 |
|          |     18 |    100 |
|          |     19 |    100 |
|          |     20 |    100 |
|          |     21 |    100 |
|          |     22 |    100 |
|          |     23 |    100 |
|          |     24 |    100 |

**Trade 2**

| Date     | Period | Volume |
|----------|-------:|-------:|
| 1/4/2015 |      1 |     50 |
|          |      2 |     50 |
|          |      3 |     50 |
|          |      4 |     50 |
|          |      5 |     50 |
|          |      6 |     50 |
|          |      7 |     50 |
|          |      8 |     50 |
|          |      9 |     50 |
|          |     10 |     50 |
|          |     11 |     50 |
|          |     12 |    -20 |
|          |     13 |    -20 |
|          |     14 |    -20 |
|          |     15 |    -20 |
|          |     16 |    -20 |
|          |     17 |    -20 |
|          |     18 |    -20 |
|          |     19 |    -20 |
|          |     20 |    -20 |
|          |     21 |    -20 |
|          |     22 |    -20 |
|          |     23 |    -20 |
|          |     24 |    -20 |

The expected output would be:

| Local Time | Volume |
| ---        | ---:   |
| 23:00      | 150    |
| 00:00      | 150    |
| 01:00      | 150    |
| 02:00      | 150    |
| 03:00      | 150    |
| 04:00      | 150    |
| 05:00      | 150    |
| 06:00      | 150    |
| 07:00      | 150    |
| 08:00      | 150    |
| 09:00      | 150    |
| 10:00      | 80    |
| 11:00      | 80    |
| 12:00      | 80    |
| 13:00      | 80    |
| 14:00      | 80    |
| 15:00      | 80    |
| 16:00      | 80    |
| 17:00      | 80    |
| 18:00      | 80    |
| 19:00      | 80    |
| 20:00      | 80    |
| 21:00      | 80    |
| 22:00      | 80    |

---

# Solution

.NET 10 (LTS) solution, `PowerPosition.slnx`:

| Project | Purpose |
|---|---|
| `src/PowerPosition.Core` | Domain logic: trading calendar (Europe/London, DST aware), aggregation, CSV writing (CsvHelper), the extractor (Polly retry + timeout around the trading system) and the extract scheduler. |
| `src/PowerPosition.Worker` | Long-running worker service: an extract on start-up, then one every *X* minutes. |
| `tests/PowerPosition.Core.Tests` | Unit tests for Core (xUnit, FluentAssertions, Moq). |

The provided `netstandard2.0/PowerService.dll` is referenced from Core and copied to the worker's output.

## Prerequisites

- .NET SDK 10.0.100 or later

## Build and test

```shell
dotnet build
dotnet test
```

## Configuration

The worker reads the `PowerPosition` section of `appsettings.json`. Environment variables
(`PowerPosition__OutputDirectory`, ...) and command-line switches override it.

| Setting | Default | Meaning |
|---|---|---|
| `OutputDirectory` | `output` | Folder the CSV files are written to (created if missing; relative paths are resolved against the current directory). |
| `IntervalMinutes` | `5` | Minutes between extracts. |
| `FetchTimeout` | `00:00:30` | How long one call to the trading system may take before it counts as failed and is retried. |
| `MaxFetchAttempts` | `10` | Calls to the trading system before an extract is reported as failed. |
| `RetryDelay` | `00:00:05` | Pause between those calls. |

Settings are validated at start-up; an invalid value stops the app with a clear message.

## Worker: scheduled extracts

```shell
dotnet run --project src/PowerPosition.Worker -- --output C:\Reports --interval 5
```

`--output`/`-o` and `--interval`/`-i` override the configuration (as does the long form
`--PowerPosition:IntervalMinutes=5`).

## Design notes and assumptions

- **Trading day / time zone.** All times are Europe/London. The trading day for date *D* starts at
  23:00 on *D − 1*. An extract reports on the trading day in progress at the extract time, so an extract at
  23:30 on 13 Dec reports trading day 14 Dec. Period *n* starts *n − 1* real hours after the 23:00 start.
  That gives 23 rows on the day the clocks go forward (no 01:00) and 25 on the day they go back (01:00
  appears twice: once BST, once GMT). Each row is one real hour, so no volume is merged or lost.
- **File name** uses the local (London) time of the extract, taken once at the start of the run, so retries
  do not change it. Each report is written to a uniquely named `.tmp` file and then moved into place, so a
  reader never sees a half-written report and concurrent writers never share a temp file.
- **A report is never overwritten.** Two extracts can share a local minute: on the night the clocks go
  back, 01:30 BST and 01:30 GMT are the same wall-clock time, or two instances may run in the same
  minute. When the name is taken, the later report gets a suffix (`PowerPosition_20251026_0130_2.csv`)
  and a warning is logged. This departs from the required name format only in that case, to avoid
  silently losing a report.
- **CSV.** Header `Local Time,Volume`, times as `HH:mm`, numbers in invariant culture. Volumes are summed as
  `decimal` to avoid floating-point noise (e.g. `0.1 + 0.2` is written as `0.3`). The full precision is
  kept, with no rounding.
- **Never missing an extract (AC 6–8).** The scheduler runs one extract immediately, then on a fixed grid
  (start + n·X) measured with a monotonic clock, so it does not drift with extract duration or clock
  changes. Each extract runs independently, so a slow extract (e.g. one retrying a failing trading system)
  never delays the next one, and a failed extract never stops the schedule. If the process was paused for
  more than an interval (e.g. host suspended), it runs one extract straight away rather than a burst of
  catch-up runs. It then resumes on the original grid.
- **Trading system failures.** `PowerService` randomly throws and is slow. Calls go through a Polly
  resilience pipeline (`TradingSystemResilience`): each call is limited to `FetchTimeout`, and a call that
  fails or times out is retried after `RetryDelay`, up to `MaxFetchAttempts` calls in all. Every retry is
  logged with its exception, and every extract finishes in a bounded time even if the service hangs. The
  pipeline uses the injected `TimeProvider`, so the tests drive its delays and timeouts with fake time. If all attempts fail, the extract is logged as an error with the
  exception, and the next scheduled extract still runs.
- **Logging.** Console logging with timestamps and scopes (extract time, run number); set
  `Logging__Console__FormatterName=json` for one JSON object per line. Each
  run logs its start, trade count, file path and duration, every retry (warning), and failures with the
  exception (error).
- **Testing.** Time is injected through `TimeProvider`, so the scheduler and retry tests run on fake time
  (`Microsoft.Extensions.TimeProvider.Testing`) without waiting.
- **Packages.** FluentAssertions is pinned to 7.x, the last Apache-2.0 licensed version (8+ needs a
  commercial licence).
