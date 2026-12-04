# Command line tool (zpp)

The repository includes a command line tool, `zpp` (the project `Zametek.ProjectPlan.CommandLine`). It has no user interface. `zpp` opens or imports a plan, compiles it, and makes any combination of outputs without the desktop application. You can use it for scripts, CI pipelines and batch processing.

`zpp` can also operate as a server. The server stays warm from one job to the next. `zpp` can send its runs to a server (refer to [zpp as a server](#zpp-as-a-server)).

To build `zpp`, use the standard SDK commands in [Build from source](BUILDING.md). To make a self-contained, single-file build, use `make publish-cli`.

## Usage

Compile a plan and print its metrics:

```
zpp -i plan.zpp
```

Make chart and graph images. A size is `<width>:<height>` in pixels, and each side is 1 pixel or more:

```
zpp -i plan.zpp --gantt-directory out --gantt-size 1200:800 --gantt-format png --arrow-directory out --arrow-format svg --scenario-chart-directory out --scenario-chart-size 1200:800
```

A PNG or JPEG image of a graph has 67,108,864 pixels (8,192 × 8,192) at most, and no side longer than 65,500 pixels. If a graph is too large for this limit, `zpp` draws it at a smaller scale, so that its image fits. The text of a very large graph can then be too small to read. The SVG and PDF images of a graph have no limit.

To work with scenarios, use these commands. The first command lists the scenarios of a plan. The second command selects a scenario and saves the plan to a new file:

```
zpp -i plan.zpp --list-scenarios
zpp -i plan.zpp --scenario "Iteration 2" -o plan-iter2.zpp
```

The option `--scenario` accepts a name or an id. The id is the full id that `--list-scenarios` shows, or a unique prefix of it, as in Git. The prefix must have a minimum of four hexadecimal characters. An exact name match has priority over an id prefix. This is the same as in Git, where a ref has priority over an abbreviated commit hash.

The option `--list-scenarios` prints a table of the scenarios of the plan. This is the table for the sample plan [two-scenarios.zpp](assets/two-scenarios.zpp):

```
| Scenario | Id                                   | Tracked | Current |
|----------|--------------------------------------|---------|---------|
| Alpha    | 8f4d2f43-4c1b-4f16-9df8-40e1a2b3c4d5 | Yes     | *       |
| Beta     | 17c3e2d9-95a4-4b47-b7ff-51f0a1b2c3d4 |         |         |
```

A scenario in a folder, or under another scenario, has a name that shows its location: `Folder/Scenario`. A long name stays in one row.

The column **Tracked** shows that the scenario is on the scenario chart. The chart plots the metrics of the scenario as a point, against the metrics of the axes of the chart. The option `--scenario-chart-directory` writes the chart. Tracking does not change how the scenario compiles or what its metrics are. `zpp` compiles the tracked scenarios for the chart and for `--compile-tracked` (refer to the text that follows). Tracking is not the progress tracking of activities.

The column **Current** (`*`) marks the current scenario of the plan. This is the scenario that was open when a user saved the plan. `zpp` loads it when `--scenario` does not name another scenario.

The plan holds the metrics of each scenario from its last compile before a person or a program saved the plan. These metrics can be stale, for example when a program changed a scenario and did not compile it. The option `--compile-tracked` compiles each tracked scenario, and not only the scenario that `zpp` loads:

```
zpp -i plan.zpp --compile-tracked -o plan.zpp
```

- `zpp` loads each tracked scenario, compiles it, and replaces its metrics. Then it loads its own scenario again. `-o` saves the new metrics.
- `zpp` prints the metrics of each tracked scenario after the other tables, in the table "Tracked Scenarios". The table has a column for each scenario and a row for each metric. A scenario that does not compile has no values. In JSON, the metrics are in `TrackedScenarios`, with the `Path`, the `Id` and `IsCurrent` of each scenario. The value of `Metrics` is `null` for a scenario that does not compile.
- The option `--scenario-chart-directory` compiles the tracked scenarios also without `--compile-tracked`. Thus the chart has no stale points.
- When the scenario chart of the plan has axes, `zpp` prints the table "Scenario Chart" after the table of the tracked scenarios. It has the metric of each axis, and the formula of each fit and of its derivative, as the dock "Scenario Chart" shows them. In JSON, the data of the chart is in `ScenarioChart` (refer to [The data of the scenario chart](#the-data-of-the-scenario-chart)).
- An imported plan has no tracked scenarios.

A program can also write a plan as JSON, and give it to `zpp -i`. [The project file](PROJECT-FILE.md) gives the rules of the format and its JSON Schema.

To get metrics that a program can read, use JSON. The standard output has only the JSON document, and thus you can send it through a pipe:

```
zpp -i plan.zpp --metrics-format json
```

Import a plan from Microsoft Project or Excel, and convert it to a plan file:

```
zpp -m plan.mpp -o plan.zpp
```

An import from Microsoft Project gives each task its duration in working days. Microsoft Project can give a duration in minutes, hours, days, weeks or months. `zpp` converts it with the hours of a day, the hours of a week and the days of a month that the plan gives. A part of a day is a whole day: a task of 4 hours takes 1 day.

The import of an Excel workbook is all or nothing. `zpp` reads the whole workbook and collects each problem in its cells. If it finds one or more, it imports nothing and exits with code 1. It writes the problems to the standard error stream, one in each line. Each line gives the place of the problem (the sheet and the cell), the title of the column and the name of the row, and then it says what is wrong:

```
The import was cancelled and nothing was changed. Problems found in the file: 2.
Activities!C2 (Duration, Design the wall): "soon" is not a whole number.
Activities!C3 (Duration, Build the wall): "later" is not a whole number.
```

A blank cell is not a problem. It gives the default of its column. A cell is a problem when it holds a value that is not of the kind of its column. Examples are text in a column of numbers, a number in a column of true and false values, and an error of Excel such as `#N/A`. A row is also a problem when its `Id` is blank or is the `Id` of an earlier row, and when a row of a tracker sheet is for an activity that the workbook does not have. A date is a problem when the calendar cannot count to it, as in a project file (refer to [What zpp checks before the load](PROJECT-FILE.md#what-zpp-checks-before-the-load)).

A column or a sheet that `zpp` does not know is not a problem: `zpp` does not read it. Thus, you can add columns and sheets to a workbook that `zpp` exported, and import it again. `zpp` keeps the first 10000 problems and counts the others. The last line says how many there are.

The import reads a workbook up to three limits. They stop a small file that says that it holds a very large sheet. A workbook above a limit is one problem, and the import stops at once:

- The parts of the file hold more than 100 MB when they are unpacked. The import does not unpack such a file.
- A sheet has more than 10000 rows that hold a value.
- The workbook has more than 10 million cells to read. The import reads the titles, and each row up to its last value.

A date cell is its date. A number that you type as text is read as the culture of the computer writes numbers, and without a thousands separator: in a culture where a comma is the decimal mark, `1,5` is 1.5 and `1.5` is a problem.

A formula is the result that the file keeps of it, and `zpp` does not calculate formulas. A program that is not Excel can write a formula with no kept result. Such a formula in a title, or in a column that `zpp` reads, is one problem, and the import stops at once. To correct the problem, open the workbook in Excel and save it, or replace the formulas with their values. In a column with a title of your own, such a formula is a blank cell.

A cell of a workbook holds 32,767 characters. An Excel export cuts a longer text, for example a long note, and ends it with an ellipsis (`…`). An import of that workbook then gives the shorter text.

For the full list of options, enter `zpp --help`. For the options of the server, enter `zpp serve --help`. To show the version of `zpp`, enter `zpp --version`. The exports of charts and graphs use the display settings that the plan file holds. The theme is an exception: use `--base-theme Dark` for dark output.

`zpp` writes diagnostic messages to the standard error stream, and never to the standard output. Warnings and errors always show. The option `--verbose` adds informational messages about the lifecycle. A control character in a value, for example a line end in the title of a scenario, is written as an escape such as `\n`.

`zpp` and `zpp serve` read their options strictly. They refuse an invalid option with exit code 2, and they do not ignore it. These are the invalid options:

- An option that needs a value, but has none
- A value for a switch such as `--verbose`
- A size with a value in an invalid format
- An option that you give more than once. The exception is `--listen`, which listens on each address that you give
- A word that is not an option and is not the value of an option.

A value comes after its option, or after `=`. This is the same for the long and the short form of an option. These four forms are the same: `--output plan.zpp`, `--output=plan.zpp`, `-o plan.zpp` and `-o=plan.zpp`. A value that starts with `-` goes after `=`, for example `--scenario=-draft` or `-s=-draft`. Without `=`, `zpp` reads the value as an option. A negative number is an exception, and it does not need `=`.

`zpp` writes text in these places: the standard output (not the `--help` text), the saved plan files, and the GraphML and Dot exports. In all of them, each line ends with `\n` on every platform. Thus, the line endings are the same on all operating systems. The desktop application saves plan files and exports GraphML and Dot in the same way.

`zpp` writes the standard output and the standard error stream in the encoding of the console. The saved plan files and the exports are always UTF-8.

On Linux and macOS, the encoding of the terminal is usually UTF-8. On Windows, the encoding is the code page of the console, for example 850. A shell then reads the text in that code page. Thus, a name with a letter that the code page does not have shows as `?`, also in a file that `> file` writes. To get UTF-8, set the console to UTF-8 before you start `zpp`:

- In the command prompt, enter `chcp 65001`.
- In PowerShell, enter `[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new()`.

On 2026-11-23, with the console at code page 65001, `zpp` gave each name correctly in the command prompt and in PowerShell 5.1. `zpp` does not set UTF-8 itself. PowerShell reads the output of a program in the code page of the console. With UTF-8 from `zpp`, PowerShell then shows each letter that is not ASCII incorrectly.

A watchdog controls each compilation. The option `--compile-timeout` gives the watchdog a budget in milliseconds. The default is 5000. If a compilation uses more time than the budget, the watchdog cancels it, and `zpp` exits with code 4.

Large plans can need more time. For a batch run that you must not interrupt, increase the budget, or use `--compile-timeout 0` to disable the limit. The desktop application uses the same budget. It reads the value from `CompilationTimeoutMilliseconds` in its settings file.

A run takes its times from the clock:

- When `zpp` saves a plan, it marks the scenario that it loaded as modified at this time.
- An import creates its plan at this time. It also takes the current date as the "today" date of the plan, unless the file says otherwise.
- An Excel export records the time when `zpp` writes it.

The option `--now` gives the run a time of its own. It includes the offset from UTC, for example `--now 2026-09-27T12:00:00+01:00`, or `Z` for UTC itself. Thus, the same command writes the same files at any time. An import is the exception: it gives new ids to the plan that it creates, each time. In all cases, `zpp` shows the times in the time zone of the computer. Thus, two computers write the same times only if they have the same time zone.

## The data of the schedule

The option `--data-directory` writes the data of the compiled scenario as three CSV files in the directory:

```
zpp -i plan.zpp --data-directory out
```

- `<name>-schedule.csv` has a row for each activity, in the order of the ids. It has the duration, and the earliest and the latest start and finish. It has the total and the free slack, and the dependencies, also those that the resources add. It has the resources that do the activity, the minimum earliest start and the maximum latest finish.
- `<name>-resources.csv` has a row for each day and each resource, with the id and the name of the resource. `Allocated`, `Activity` and `Effort` are `true` when the resource is on the project, works on an activity, and has effort on the day. `Cost` is the cost of the resource on the day. The headcount of a day is the number of rows of the day where `Allocated` is `true`. The activities that no resource of the plan does have a series with no id.
- `<name>-earned-value.csv` has the points of the planned earned value, and then of the effort and of the progress that the trackers record. The first column names the series.

A time is a number of days from the start of the project. A list of ids has a space between two ids. A value that an activity does not have is empty. The files are UTF-8 with a byte order mark, and they use the invariant culture, as the CSV files of the simulation do.

## The data of the scenario chart

The option `--scenario-chart-directory` writes the chart, and two CSV files of its data in the same directory. The axes, the fits and the option for absolute values are the settings of the chart that the plan keeps. A person sets them in the dock "Scenario Chart" of the application. Thus, the data and the chart always agree. The dock also saves the two files: right-click the chart, and select **Export CSV Files...**.

- `<name>-scenario-points.csv` has a row for each point of each axis of Y (`Y1` or `Y2`). The rows are in the order of the chart: by X, and then by Y. A row has the id and the path of the tracked scenario, and its values of X and Y. A metric that a scenario does not have is 0, as on the chart.
- `<name>-scenario-fits.csv` has a row for each axis of Y that has a metric. A row has the metrics of the axes of X and Y, and the fit that the chart asks for. It also shows whether the chart plots the absolute value of the curve. Then it has r², the coefficients of the curve, and the coefficients of its derivative. These three are empty when the axis has no fit.

An axis has no fit when the fit is `None`, or when the points have too few different values of X. A fit with n coefficients needs n different values. An axis also has no fit when the fit is not a curve, for example an exponential fit of a value of 0. The r² of a fit is the square of the correlation of the curve with the points. It is empty when the points have one value of Y. The coefficients go from the constant up, and a space separates two coefficients:

| Fit | Curve | Derivative |
| --- | ----- | ---------- |
| Linear | y = c0 + c1·x | y′ = d0 |
| Exponential | y = c0·e^(c1·x) | y′ = d0·e^(d1·x) |
| Logarithmic | y = c0 + c1·ln(x) | y′ = d0 / x |
| Power | y = c0·x^c1 | y′ = d0·x^d1 |
| Polynomial of the order 2, 3 or 4 | y = Σ ci·x^i | y′ = Σ di·x^i |

The absolute option changes only what the chart shows. The coefficients are those of the curve itself. The metrics have the names of the metrics of the API, for example `DirectCost`. The coefficients have all their digits. Do not round them before you calculate the points of a curve. An example of such a point is the inflection point of a cubic fit of the risk. The files are UTF-8 with a byte order mark, and they use the invariant culture, as the other CSV files do. A chart with no axes gives files that have only their headers.

## Simulate the schedule

An activity can have three estimates of its duration: an optimistic, a most likely and a pessimistic duration. A Monte Carlo simulation of the schedule draws a duration for each activity from its estimates in each iteration. It schedules the resources again, and it finds the finish and its critical path. An activity that has no estimates keeps its duration.

The settings of the simulation are in the project. They are the iterations, the distribution, its shape value, the seed, whether to draw a new seed each time, and the target finish. You set them in the dock "Simulation" of the desktop application. The application saves them with the project, together with the result of the last run. `zpp` does not have options for them. It uses what the input file holds. The file can give the target finish as a number of working days or as a date (refer to [Times and constraints](PROJECT-FILE.md#times-and-constraints)). A file that was saved before the simulation has the settings of a new scenario: 5000 iterations, the distribution `BetaPert`, and the seed 1.

The option `--run-simulation` runs the simulation after the plan compiles. `zpp` prints the statistics of the finish after the metrics, in a table of their own:

```
zpp -i plan.zpp --run-simulation
```

The statistics are a second table, with the headings "Simulation Metrics" and "Values". A blank line separates it from the table of the metrics. The table of the metrics is the same as for a run with no simulation. A long statistic stays in one row. Both `--metrics-format markdown` (the default) and `--metrics-format table` print the two tables.

The statistics are those of the dock "Simulation Metrics" of the desktop application. They are the seed and the distribution (and the shape value, for the modified beta-PERT), the mean and the standard deviation of the finish, and the earliest and the latest finish. They also have the 5th, 10th, 25th, 50th, 75th, 80th, 90th, 95th and 99th percentiles, and the chance that the project finishes by the target. A time is a number of days from the start of the project. A percentile is the smallest finish that at least that share of the iterations reach. When the dates are on display in the plan, each time also has its date. The seed, the distribution and the shape value are those of the run that made the result. A person can change the settings of the project after the run, and the statistics of a saved result do not follow them.

| Option | Default | Description |
| ------ | ------- | ----------- |
| `--run-simulation` | | Runs the simulation with the settings of the input file. It uses the seed that the file has saved, also when the file draws a new seed each time, and thus a run repeats. |
| `--simulation-directory`, `--simulation-format`, `--simulation-size` | | The chart of the simulation and its CSV files, in the directory. The chart is a stacked histogram of the finish times, split by critical path, with the S-curve and lines at the mean, at the 50th, 80th and 90th percentiles, at the plan and at the target (`<name>-simulation.<format>`). It is like the other charts. The CSV files are `<name>-simulation-statistics.csv`, `-histogram.csv`, `-paths.csv`, `-activities.csv` and `-iterations.csv`, which are the files that the panel saves. |
| `--simulation-workbook-directory` | | The result of the simulation as one Excel workbook, in the directory (`<name>-simulation.xlsx`). It has a sheet for the settings and for each of the five CSV files: "Simulation Settings", "Simulation Statistics", "Simulation Percentiles", "Simulation Histogram", "Simulation Paths" and "Simulation Criticalities", and, for a run, "Simulation Iterations". A project does not hold the iterations of a run, and so the workbook of a result that the input file holds has no such sheet. The workbook is independent of the chart and of the CSV files, and `zpp` makes them only when their options are present. A cell holds 32,767 characters, and `zpp` cuts a longer text and ends it with an ellipsis. |

```
zpp -i plan.zpp --run-simulation -o simulated.zpp --simulation-directory out --simulation-size 1600:900 --simulation-format png
```

- An iteration in which an activity cannot finish by its maximum latest finish time fails, and the statistics leave it out. Such an iteration is a late one, and thus the statistics are then too early. The table of the statistics has the row `Warning`, and `zpp` writes a warning to the standard error stream.
- A project that holds the result of an earlier run gives its statistics without `--run-simulation`. `zpp` prints them after the metrics, and `--simulation-directory` draws that result and writes its CSV files. A project does not hold the iterations of a run, and thus a job that does not run the simulation writes no file `-iterations.csv`. `--simulation-directory` is a failure for a project that holds no result, without `--run-simulation`. `zpp` writes the reason to the standard error stream and exits with code 1.
- `-o` saves the project with the settings and the result of the run. `-x` writes them to the Excel workbook, in the sheets "Simulation Settings", "Simulation Statistics", "Simulation Percentiles", "Simulation Histogram", "Simulation Paths" and "Simulation Criticalities". The simulation runs before the project and the workbook are written. A plan with the default settings and no result has none of these sheets.
- The result does not depend on the number of processors. The iterations run on all of them. A server shares the processors between the simulations that run at one time (refer to [Limits](#limits)).
- An iteration costs about as much as a compilation: less than a millisecond for the sample plan, and about 100 milliseconds for a plan of 1000 activities (measured in phase 0 of the work, refer to the [simulation plan](SIMULATION-PLAN.md)). Large plans with many iterations can take minutes. `--verbose` writes the progress of the simulation to the standard error stream, about every two seconds.
- With `--metrics-format json`, the statistics are one more object, `Simulation`, after the metrics. It has raw values, as the metrics have. The seed is text, because a seed can be larger than every reader of JSON reads without loss. A date is `yyyy-MM-dd`. A project with no result, and no `--run-simulation`, has the JSON that it had before there was a simulation.
- A run can fail in two ways. The settings of the project can be ones that a run cannot use, for example no iterations or a shape value that is not above 0. Or the simulation cannot run, for example for a plan that has no activities. Then `zpp` writes the reason to the standard error stream and exits with code 1. A plan with no activities still has its metrics printed.
- `zpp --server` sends the run to the server, and the server limits the iterations of a project that it runs (refer to [Limits](#limits)).
- [Simulations on the server](CLIENT-SERVER-QUICK-START.md#simulations-on-the-server) is a tutorial with three sample plans of different sizes. It shows the progress of each simulation, and how simulations at the same time share the processors of a server.

## The single file

The archives of a release hold `zpp` as one file. At its first start, each build of this file unpacks approximately 250 MB into a folder of its own. On Linux and macOS, the folder is `~/.net/zpp/<hash>`. On Windows, it is `%TEMP%\.net\zpp\<hash>`. The later starts of the same build use the same folder.

`zpp` does not delete the folders of earlier builds. To get the space back, delete the folder `zpp` in `~/.net` or in `%TEMP%\.net` when no `zpp` runs. The next start unpacks its build again.

If `zpp` cannot write to this folder, it stops before it does its work. The message is "Failure processing application bundle", and on Linux the exit code is 159. This code is not one of the exit codes of `zpp`. It can occur for a service without a home folder, for example a systemd service with `ProtectHome` or `DynamicUser`. To use a different folder, set the variable `DOTNET_BUNDLE_EXTRACT_BASE_DIR`:

```
DOTNET_BUNDLE_EXTRACT_BASE_DIR=/var/cache/zpp zpp serve
```

On Windows, write the folder with backslashes, for example `C:\zpp-cache`. With forward slashes, `zpp.exe` unpacks its files, and then it stops with the message "Failed to load System.Private.CoreLib.dll".

## Exit codes

The exit codes are a contract for scripts and CI gates. The test suite `Zametek.ProjectPlan.CommandLine.Tests` makes sure that they stay the same:

| Code | Meaning |
| ---- | ------- |
| 0 | Success |
| 1 | Runtime failure: an incorrect path, a file that `zpp` cannot read, a plan that the check before the load refuses (refer to [What zpp checks before the load](PROJECT-FILE.md#what-zpp-checks-before-the-load)), an output that `zpp` cannot write, or an unexpected error |
| 2 | Incorrect use: invalid options or combinations of options |
| 3 | The plan compiled with errors. [The API](API.md#codes-of-the-compiler) gives the codes of the errors. |
| 4 | A compilation used more time than `--compile-timeout` gives, and `zpp` cancelled it |
| 5 | `zpp` sent the run to a server, and the server did not run it (refer to [Send runs to a server](#send-runs-to-a-server)) |
| 130 | A person stopped the run with Ctrl+C, or a program stopped it with `SIGTERM` (refer to [Stop a run](#stop-a-run)). This is the code that a shell gives to a program that Ctrl+C stopped (128 + 2). |

A tracked scenario that does not compile does not change the exit code. `zpp --compile-tracked` writes its errors on the standard error stream, and its metrics are empty. This also applies to a tracked scenario whose compilation uses more time than `--compile-timeout` gives: its error has the code `compilationTimedOut`. Only the scenario that `zpp` loads gives exit code 4.

A plan that is out of the limits of the compiler also gives exit code 3 (`P0080`). The limits are 2,000 activities, 1,000 resources, 100 work streams, 1,000 holidays, and 100,000 days for each duration and each time. `zpp` counts these items before it loads the plan, for a project file and for an import. It counts only the active resources. A calendar with no working day in 366 days in a row also gives `P0080` (refer to [The calendar](PROJECT-FILE.md#the-calendar)).

A chart, a graph or a file of the simulation can be impossible to write, for example because another program has the file open. This does not stop the run. `zpp` writes the error to the standard error stream, and it still makes the other outputs and prints the metrics. Then the run exits with code 1.

## Stop a run

Press Ctrl+C to stop a run of `zpp`. A `SIGTERM` has the same effect. `zpp` then does this:

1. `zpp` writes `Stopping after the step that is in progress. Press Ctrl+C again to stop at once.` to the standard error stream. It does not stop in the middle of a step. A step is the read of the plan, the compilation, the simulation, or the write of one output.
2. The run stops before the next step. A simulation is the exception, because it stops between two chunks of its iterations. This takes a fraction of a second, also for a simulation of a million iterations. The read of a plan with a custom calendar is another exception. Its calendar stops the count of the holidays, and the run stops after the read. After the last step, the run stops too.
3. `zpp` writes `The run was cancelled.` to the standard error stream. It does not print the metrics, and it exits with code 130.

A file that `zpp` wrote before the stop stays where it is. Each of these files is complete, because `zpp` writes one output at a time and does not stop in the middle of one. The project (`-o`) and the workbook (`-x`) come after the simulation, and thus a run that you stop in the simulation does not write them.

`zpp` does not write the output that it made at the time of the stop. The calendar of the run stops at once, and thus that output can have wrong dates. A file of that name from before the run stays as it was. `zpp` writes each file to a temporary file first (`<name>.tmp`, in the same folder). That file then takes the place of the old one. Thus, a write that fails leaves the old file as it was.

Press Ctrl+C a second time to stop `zpp` at once. The system then ends the process, and the exit code is the one that your system gives to a program that Ctrl+C ended. A file that `zpp` was writing at that time can be incomplete.

With `--server`, the stop cancels the request to the server, and the server stops the job (refer to [Send runs to a server](#send-runs-to-a-server)). `zpp` writes no file, because it writes the files when the answer arrives.

A step that is in progress runs to its end. A very large plan can thus keep `zpp` busy for some time after the first Ctrl+C. The compilation is limited by `--compile-timeout`.

## zpp as a server

The command `zpp serve` starts `zpp` as a web server. The server starts one time, and then it takes one job after another. Thus, its jobs do not pay the start-up cost of `zpp`, which is most of the time of a one-shot run. A plan that takes a new `zpp` process roughly 750 milliseconds takes a warm server about 25 milliseconds.

Each job operates exactly as the same run of `zpp` on the local computer. The server answers with the metrics of the plan and the files of a local run, byte for byte. If the request asks for it, the server also answers with the exit code and the text of a local run.

```
zpp serve
```

By default, the server listens on `http://localhost:9770`. Only the computer of the server can connect to this address. When the server starts, it does a warm-up with a sample plan that it contains. The warm-up takes some seconds. After the warm-up, `/health/ready` answers 200. The server also processes jobs that arrive before the end of the warm-up, but more slowly.

`zpp` can act as a client of a server and send its runs to it with the option `--server`. Each program that speaks HTTP can also send plan data to the server (refer to [The API](#the-api)).

For a step-by-step guide, refer to the [Client-server quick start](CLIENT-SERVER-QUICK-START.md). It shows `zpp serve` on Windows with HTTPS or on a Unix domain socket. It also shows `zpp` when it sends its runs to the server from a second window. It has sample plans to download, and a tutorial for [simulations on the server](CLIENT-SERVER-QUICK-START.md#simulations-on-the-server).

### Send runs to a server

The option `--server` makes `zpp` a client of `zpp serve`. `zpp` sends the run to a server and does not do it in its own process. The command and the options are the same, and the run prints the same text, writes the same files and gives the same exit code:

```
zpp -i plan.zpp --gantt-directory out --gantt-size 1200:800 --server http://localhost:9770
```

`zpp` sends the plan and its options, without the paths. The server does the job and answers with the text and the files of a local run. `zpp` prints and writes them on the local computer. It writes each file where its options say, with the name that `zpp` gives it.

`zpp` itself still starts, but its engine does not. On Windows, a run took 700 milliseconds on the local computer and 250 milliseconds on a warm server. A run with five exports took 350 milliseconds on the server, and 1400 milliseconds on the local computer.

To use a server by default, set `ZPP_SERVER` and do not use the option `--server`. Then each run goes to that server. The option `--local` overrides this and does the run on the local computer, also when `ZPP_SERVER` has a value. An MS Project import must run on the local computer, because a server imports Excel workbooks only. Thus, `zpp` refuses to send a file of this type.

- The value of `--server` is the `http` or `https` address of the server. The address can have a path, if a reverse proxy puts the server under a path. The value can also be `unix:` and the path of the socket of the server: `--server unix:/tmp/zpp.sock`, or on Windows `--server unix:C:\tmp\zpp.sock` (refer to [On a Unix domain socket](#on-a-unix-domain-socket)). For HTTPS, `zpp` trusts the certificates that this computer trusts.
- If a server needs an API key, `zpp` gets the key from `ZPP_API_KEY` or from the file that `--api-key-file` gives. `zpp` never gets the key directly from the command line.
- `zpp` sends the key to each server that `--server` or `ZPP_SERVER` gives. The key does not belong to one address. Thus, `ZPP_API_KEY` can have the key of one server. A run with `--server` and the address of a second server then sends that key to the second server. For a second server, give its own key with `--api-key-file`.
- `zpp` does not send the key over plain `http` to a server on a different computer. Each computer on the way can read such a key. Thus, the run ends with a usage error (exit code 2). Use an `https` address. If the network between the two computers is private, for example between two containers, the option `--allow-key-over-http` lets `zpp` send the key.
- `zpp` connects directly to a server on this computer or on a socket. It does not use a proxy that the environment gives (`http_proxy`), because the key and the plan must stay on this computer. For a server on a different computer, `zpp` uses that proxy.
- `zpp` does not follow a redirect. If the server, or a proxy in front of it, answers with a redirect, the run ends with exit code 5. The message gives the new address. Give that address to `--server`.
- `zpp` reads an answer of 1 GB at most. A larger answer ends the run with exit code 5. A large answer is usually an answer with many images in `Bmp` format.
- Each request has a time limit. The limit includes the upload of the plan and the download of the answer. If the server gives no complete answer in that time, the run ends with exit code 5. Thus, a server that accepts a connection and then stays silent does not hold `zpp`.
- The option `--server-timeout` gives the time limit in milliseconds. The value `0` means no time limit. Give the option more time than a job can wait and run on the server (refer to [Limits](#limits)).
- Without the option, `zpp` calculates the time limit from the limits of the server. Before the job, it asks the server for them one time (`GET /v1/info`). The time of one job is `jobTimeout + maxCompileTimeout`, because a job that reaches its time limit ends its compile first. `zpp` multiplies that time by `maxQueue ÷ maxJobs + 1`, with the division rounded up: the jobs in front in the queue, and the job itself. Then it adds a margin of 10%, and not less than 30 seconds.
- For example, a server has 4 jobs at once, 8 jobs in the queue, 120 seconds for a job and 60 seconds for a compile. Then the time limit is 180 seconds × 3 + 54 seconds = 594 seconds. With `-v`, the log gives the time limit of the run.
- If the server gives no answer about its limits in 30 seconds, the run ends with exit code 5. If the answer does not give the limits, the job runs with no time limit, and `zpp` writes a warning to the log. This occurs, for example, when a proxy passes only the paths of the jobs. To prevent the request and the warning, use `--server-timeout`.
- If a server is busy, `zpp` tries again when the server says to. The delay increases each time, with a small random change, and `zpp` tries again for up to two minutes. If a server stops a job at its time limit, `zpp` does not try again, because the job reaches the time limit again.
- The checks of `zpp` itself come first. A usage error, a missing plan or a missing directory fails in the same way as without a server. An export to a file that `zpp` does not write also fails in the same way. In these cases, `zpp` sends nothing to the server.
- If a server does not run the job, the run ends with exit code 5. `zpp` writes the reason to the standard error stream, with the id of the request. The log of the server uses the same id.
- A server does not run the job in these cases. `zpp` cannot connect to the server. The server needs its key. The server refuses the request, because the request is invalid or beyond its limits. The server stays busy. The server stops the job at its time limit. The server gives no answer in the time limit of a request.
- If a server runs the job, and the job fails, the run ends in the same way as the same run on the local computer. `zpp` writes the same text to the standard error stream, for each status of the answer. For example, the plan does not compile, `zpp` cannot read a file, or `zpp` cannot select a scenario.
- The compile timeout goes with the run. It is 5000 milliseconds, unless `--compile-timeout` gives another value. It must be within the limit of the server (refer to [Limits](#limits)). The server refuses `0`, which disables the watchdog on the local computer, and it refuses a timeout above the limit.
- A simulation of a large plan can take minutes. With `-v`, `zpp` asks the server how far the job has got, after two seconds and then as often as the server says (every two seconds), and it writes `Simulation on <server>: <done> of <total> iterations` to the standard error stream. This is the same information as the progress that a local run writes to its log. Without `-v`, `zpp` does not ask. Ctrl+C stops the run (refer to [Stop a run](#stop-a-run)).
- The text and the files come from the server. Thus, numbers and dates use the culture and time zone of the server. The run takes its times from the clock of the server, unless `--now` gives a time (refer to [Culture, time zone and logs](#culture-time-zone-and-logs)). The log of `zpp` stays in the log of the server. The option `-v` shows where the run went.

### The API

To compile a plan, send a `multipart/form-data` POST to `/v1/projects/compile`. Send the plan as a file in a part named `project`, in the same way as `--input` takes it:

```
curl -F project=@plan.zpp http://localhost:9770/v1/projects/compile
```

The answer is JSON. It contains the metrics of the plan, the statistics of a simulation if the request asked for one, and the outputs that the request asked for. The request names the outputs in its options. The options are JSON in a part named `options`. They are the options of `zpp`, with the same names, values and defaults, but without the paths.

`zpp` writes an output to the file or directory that it receives. The request asks for the output instead, and the answer carries it in base64:

```
curl -F project=@plan.zpp \
     -F 'options={"outputs":{"ganttChart":{"format":"png","width":1600,"height":900},"arrowGraph":{"format":"svg"}}}' \
     http://localhost:9770/v1/projects/compile
```

To get the files, request a zip file. It contains each file with the name that `zpp` gives it. It also contains `result.json`, which is the answer without the contents of the files:

```
curl -F project=@plan.zpp \
     -F 'options={"outputs":{"ganttChart":{"format":"png","width":1600,"height":900},"arrowGraph":{"format":"svg"}}}' \
     -H 'Accept: application/zip' -o plan.zip \
     http://localhost:9770/v1/projects/compile
```

In Windows PowerShell, `curl` is another command. Use `curl.exe`, and put the options in a file: `-F "options=@options.json;type=application/json"`. This prevents problems with the quotation marks of JSON in the shell.

To import a workbook, send it in a part named `import`, in the same way as `--import` takes it. The server imports Excel workbooks only. `/v1/projects/scenarios` lists the scenarios of a plan, as `--list-scenarios` does, and gives them as JSON:

```
curl -F project=@plan.zpp http://localhost:9770/v1/projects/scenarios
```

When the server cannot answer a request, it sends a problem in `application/problem+json`. The status shows the reason:

- `422` for a plan that does not compile. The problem lists the errors.
- `422` also for a request that is not valid. The problem lists each problem of the request.
- `500` when the server fails.
- `503`, with `Retry-After`, when the server is busy.

`curl --fail-with-body` makes the command fail in these cases, and thus you can use it as a gate in a build. To get the text that a local run prints, and its exit code, add `?include=console` to the request. The server gives this with a problem and with an answer. Each response has the header `Request-Id`. The log of the server names the request with the same id.

| Endpoint | Description |
| -------- | ----------- |
| `POST /v1/projects/compile` | This endpoint compiles a plan. It answers with the metrics and the outputs that the request asks for. |
| `POST /v1/projects/scenarios` | This endpoint lists the scenarios of a plan. |
| `GET /v1/info` | This endpoint gives the version of the server, the culture and time zone for its jobs, and its limits. |
| `GET /v1/openapi` | This endpoint gives the description of this API (OpenAPI 3.1, in YAML). It needs no API key. |
| `GET /v1/schemas/project` | This endpoint gives the JSON Schema of the project file. It needs no API key. Refer to [The project file](PROJECT-FILE.md). |
| `GET /health/live` | This endpoint answers 200 when the server listens. |
| `GET /health/ready` | This endpoint answers 200 after the warm-up of the server, and 503 before it. |

[The zpp serve API](API.md) is the reference. It lists each option, answer and problem, and it has the security review and the changelog. The file [openapi.yaml](openapi.yaml) describes the API for programs (OpenAPI 3.1). The server supplies this file at `/v1/openapi`.

### Limits

| Limit | Default | Option | Setting |
| ----- | ------- | ------ | ------- |
| Jobs at once | The number of processors | `--max-jobs` | `MaxJobs` |
| Jobs that wait for another job to finish | Twice the jobs at once | `--max-queue` | `MaxQueue` |
| Connections at once | 100, or more for many jobs (see below) | `--max-connections` | `MaxConnections` |
| Largest request, in MB | 50 | `--max-upload` | `MaxUploadMegabytes` |
| Largest chart, in pixels | 5000 x 5000 | `--max-chart-size <width>:<height>` | `MaxChartWidth`, `MaxChartHeight` |
| Iterations of the simulation of a project that the server runs | 100000 (the maximum is 1000000) | `--max-simulation-iterations` | `MaxSimulationIterations` |
| Time of a job, in seconds | 120 (the maximum is 4294967, about 49 days) | `--job-timeout` | `JobTimeoutSeconds` |
| Compile timeout of a job, in milliseconds | 60000 | `--max-compile-timeout` | `MaxCompileTimeoutMilliseconds` |

Each limit has a default. You can change a limit in three ways:

- With its setting in `zpp-serve.json`, which is in the same folder as `zpp`
- With an environment variable that has the name of the setting after `ZPP_` (`ZPP_MaxJobs=4`)
- With its option.

Each way overrides the one before it. The server reads the file one time, when it starts:

```
{
  "MaxJobs": 4,
  "JobTimeoutSeconds": 300
}
```

The file holds limits only. If it has a name that is not the setting of a limit, the server does not start. The message gives the name and the settings. Thus, a setting with a wrong letter cannot leave the default in place without a message. The letter case of a name is not important.

The server closes a connection above `MaxConnections` at once, and the client gets no answer. The limit counts each connection. This includes a connection that waits for a free place of a job, and a connection to a path that needs no API key. Thus, a limit that you give must be more than the jobs at once and the jobs that wait together. If it is not, the server does not start, and the message gives the three values. Without this, a client that waits for a free place got no answer, and no `503` with `Retry-After`.

If you do not give `MaxConnections`, the limit is 100, or more on a computer with many processors: twice `MaxJobs`, plus `MaxQueue`, plus 10. Each job that runs gets two connections: one for the job and one for a request of its status. Each job that waits gets one connection. The probes and the description of the API get 10. With the defaults of `MaxJobs` and `MaxQueue`, the limit is more than 100 on a computer with 23 processors or more.

`GET /v1/info` gives the limits that a server uses. It gives times as ISO 8601 durations (`"jobTimeout": "PT2M"`). The time of a job starts when the server starts to read the request, and so it includes the upload.

The server keeps each request in memory, up to the largest request. It writes no part of a request to the disk. Thus, give the server memory for the largest request of each job that runs at once. The server reads the request of a job that waits only when the job starts.

The server checks the time of a job between the steps of the job. Thus, a step that is in progress, such as a compile or the drawing of a chart, ends first. A simulation is the exception: it stops between two groups of its iterations, and the job stops with it. Each iteration schedules the resources again, and it costs about as much as a compilation. Thus, the time of a job (`--job-timeout`) is the limit for a simulation of a large plan, and the limit for the iterations is the limit for a simulation of a small plan. A job cannot disable its compile timeout, but `zpp` can.

The simulations of the jobs of a server share the processors. A simulation that begins takes the processors divided by the number of simulations that run at that time, itself among them. The first takes all the processors, the second half of them, the third a third, and so on, and each takes at least one. A simulation keeps its share to its end. This does not change the result of a simulation, which is the same for any number of threads. It limits the threads that the jobs ask for. A run of `zpp` is one job, and it has all the processors. There is no setting for this.

### A server with no API key

A server that only this computer can reach needs no API key. But a web page that the user opens in a browser is also on this computer. The browser can send a request to `http://localhost:9770` for the page. Thus, a server with no key refuses two kinds of request, with status `403`:

- A request with an `Origin` header. A browser adds this header to each POST that a page sends, and the page cannot remove it. `zpp` and scripts do not send it.
- A request whose `Host` is not `localhost`, a name that ends with `.localhost`, or a loopback address. A page can reach the server through a name of its own that points at this computer.

A proxy on this computer in front of the server sends its own name as the `Host`. Give this name to the server: `zpp serve --allow-host plan.example.com`. For more than one name, give the option more than once. An IPv6 address can have brackets or not: `--allow-host [2001:db8::1]` and `--allow-host 2001:db8::1` are the same. The server refuses `--allow-host` together with an API key, because a server with a key does not do these checks. A request on a Unix domain socket also has no such check, because a browser cannot connect to a socket.

### Other computers

```
zpp serve --listen https://0.0.0.0:9771 --certificate server.pfx --api-key-file /etc/zpp/api-key
```

- The option `--listen` takes `http` or `https`, then `localhost`, an IP address, or `*` for each address of the computer, and then a port. It also takes `unix:` and the path of a Unix domain socket (refer to [On a Unix domain socket](#on-a-unix-domain-socket)). To listen on more than one address, give the option more than once.
- An address that other computers can connect to needs an API key. The key comes from the file that `--api-key-file` gives, or from `ZPP_API_KEY`. The key never comes from the command line, because other users of the computer can see the command line. Without a key, the server refuses to start.
- A key has a minimum of 32 characters. The server checks this when it starts. A random 256-bit key in base64 has 44 characters, and `openssl rand -base64 32` makes such a key.
- Each request to `/v1` must then have the key in the header `Authorization: Bearer <key>`. `curl` can read this header from a file with `-H @key-header.txt`. Thus, the key is not on a command line, where other users of the computer can read it.
- The health endpoints need no key, and thus a load balancer can ask them. The description of the API and the schema of a project file also need no key. A tool reads them before it has the key.
- An `https` address needs `--certificate`. The value is a `.pfx` or `.p12` file, or a `.pem` or `.crt` file. If a `.pfx` or `.p12` file has a password, put the password in `ZPP_CERTIFICATE_PASSWORD`. If the key of a `.pem` or `.crt` file is in a different file, give that file with `--certificate-key`. The server accepts TLS 1.2 and TLS 1.3, and no older version.
- The server sends the other certificates of the file with its own certificate. Thus, a `fullchain.pem` file, or a `.pfx` file with its chain, gives a client the intermediate certificates that it can need to trust the server. The server reads the file one time, when it starts. Thus, a new certificate needs a new start of the server.
- Plain `http` that other computers can connect to sends the API key and each plan in clear text. Thus, the server refuses to start with such an address.
- The option `--behind-tls-proxy` is an exception. It says that a proxy in front of the server ends TLS, and that only the proxy can connect to the address: `zpp serve --listen http://10.0.0.5:9770 --api-key-file /etc/zpp/api-key --behind-tls-proxy`. The server then writes a warning to its log each time it starts.
- The server refuses `--behind-tls-proxy` without such an address. It also refuses plain HTTP together with an HTTPS address that other computers can connect to. A client can use the address that is not protected.

### On a Unix domain socket

```
zpp serve --listen unix:/tmp/zpp.sock
```

A Unix domain socket is a file. Programs on this computer connect to it, in the same way as they connect to a port. The address of a socket is `unix:` and its path. Use this address for `--listen` and for `zpp --server`, which sends its run through the socket. If you give a server only sockets, it listens on them and not on `localhost:9770`. To listen on both, give `--listen` a port also.

- On Linux and macOS, the address is `unix:/tmp/zpp.sock` or, as Docker writes it, `unix:///tmp/zpp.sock`. On Windows, the path is a Windows path, `unix:C:\tmp\zpp.sock`. You can also write it with `/`, or as a file URI, `unix:///C:/tmp/zpp.sock`. A relative path starts at the folder where you enter the command. The full path can have a maximum of about 100 characters, which is the maximum that the system allows for a socket. `zpp serve` refuses a longer path (exit code 2).
- Only the user of the server can connect to the socket. `zpp serve` gives the socket to that user alone, also when the folder allows more. It does this before the server takes a connection. On Windows, the socket has an access list with only that user in it, and nothing inherited. Otherwise, a socket has the access of its folder, and in a folder such as `C:\tmp` that is every signed-in user. On Linux and macOS, the mode of the socket is 600.
- A server cannot always do this. The rules of the folder can prevent a change to the access of the socket. Then the server does not start (exit code 1), and it does not listen to everybody. Thus, a server that listens only on sockets needs no API key and no certificate. Other clients need an `http` or `https` address, and a key.
- Each program that speaks HTTP over a socket can use the socket. Example: `curl --unix-socket /tmp/zpp.sock -F project=@plan.zpp http://localhost/v1/projects/compile`. In Windows PowerShell, use `curl.exe`. The server does not use the host name in the URL. The log shows the socket in the form of the web server: `Now listening on: http://unix:/tmp/zpp.sock`. This is not an address for `--listen` or `--server`. For them, use `unix:` and the path.
- The folder for the socket must exist. If it does not exist, the server does not start (exit code 2).
- A server that stops removes its socket. A server that a program kills leaves its socket behind. The next server removes the old socket when it starts, if no process listens on it, and writes a message about this to its log.
- A server does not remove a socket in three cases, and it exits in each case. First, another server listens on the socket (exit code 1, the same as for a port that another process uses). Second, `zpp serve` has no permission to connect to the socket to see if a server listens on it (exit code 1, with the reason). Third, the path holds something that is not a socket, for example a folder or a file (exit code 2).
- On Linux and macOS, `zpp serve` cannot tell an empty file from a socket, and thus it takes an empty file for a socket.

### Culture, time zone and logs

Jobs write numbers and dates in the culture of the computer, and times in its time zone, as `zpp` does. The option `--culture` sets the culture for all jobs, for example `--culture en-GB`. On Linux and macOS, the variable `TZ` sets the time zone, for example `TZ=Europe/London zpp serve`. A job cannot select the culture or the time zone. `/v1/info` shows both. It gives the time zone by its IANA name, also when the system uses a different name.

The time zone does not change the dates of a plan. Each date is the day that it shows, in its own offset (refer to [Times and constraints](PROJECT-FILE.md#times-and-constraints)).

The server writes its log to the standard error stream. The log has these items:

- The start and the warm-up of the server
- A line for each request. The line shows the status, the exit code and the time that the request took. If the server refused the request, the line shows the reason, the method and the path, but never the key
- The warnings and errors of the jobs and of the web server.

The option `-v` adds their informational messages.

Each line that belongs to a request begins with the id of the request. This id is the `Request-Id` of the response and the `traceId` of the problem. Thus, you can find a request in the log from its answer. You can also find it from the trace in which it came: a request that has a `traceparent` keeps its trace id. The option `--log-format json` writes each line as a JSON object, for a program to read (refer to [The log](API.md#the-log)).

The text log writes each control character in a value as an escape, such as `\n` for a line end. Thus, the path of a request or the title of a scenario in a project cannot add a line to the log. The JSON log keeps the value, and writes it as JSON does.

### Stop the server

To stop the server, press Ctrl+C, or send SIGTERM from the program that started it. The server then takes no more requests. It gives the jobs that it processes time to end, up to their time limit. Then it exits with code 0. The server exits with code 2 when it cannot use its options or settings. It exits with code 1 when it cannot start, for example when another process uses its port or another server listens on its socket.

Docker gives a container only 10 seconds to stop before Docker kills it. Thus, give `docker stop` a minimum of the job time limit: `docker stop -t 120`, or `stop_grace_period` in Compose.
