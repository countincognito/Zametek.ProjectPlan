# The zpp serve API

`zpp serve` starts `zpp` as a web server (refer to [zpp as a server](COMMAND-LINE.md#zpp-as-a-server)). This document is the reference for the HTTP API of the server. It tells what a request is, what each answer is, and which problems the server can answer with.

The readers of this document send projects to the server. They use `curl`, a script or a program of their own. They are also the maintainers, who change the API only as the [changelog](#changelog) records.

The file [`openapi.yaml`](openapi.yaml) describes the same API for programs (OpenAPI 3.1), and the server [supplies it](#fetch-the-description). If the two differ, the description is correct and this document has an error. `zpp` itself is one client of the API when you start it with `zpp --server`. The section [What zpp --server does with each answer](#what-zpp---server-does-with-each-answer) describes its behavior.

The API follows the [RESTful API Guide](RESTFUL-API-GUIDE.md), and this document refers to the rules of the guide by their identifiers, for example `ASY-1`. The section [Deviations from the guide](#deviations-from-the-guide) lists the rules that the API does not follow.

The API has five operations, all under `/v1`. The table that follows lists them:

| Operation | Description |
| --------- | ----------- |
| [`POST /v1/projects/compile`](#compile-a-project) | This operation compiles the project in the request. It answers with the metrics of the project, the statistics of a simulation of its schedule if the request asks for one, and the outputs (files) that the request asks for. |
| [`POST /v1/projects/scenarios`](#list-a-projects-scenarios) | This operation lists the scenarios of the project in the request. |
| [`GET /v1/jobs/{requestId}`](#ask-how-far-a-job-has-got) | This operation tells how far a job that runs now has got. The id of the job is the trace id of the request that began it. |
| [`GET /v1/info`](#ask-what-the-server-is) | This operation gives information about the server: its version, culture, time zone and limits. |
| [`GET /v1/openapi`](#fetch-the-description) | This operation gives the description of this API, `openapi.yaml`, for programs. It needs no API key. |
| [`GET /v1/schemas/project`](#fetch-the-schema-of-a-project-file) | This operation gives the JSON Schema of the project file, `zpp.schema.json`, for programs that write a plan. It needs no API key. |

The server keeps nothing between requests. Each request carries its project, and the server does not store it. The two operations use POST only because a project is a file, and a file cannot go in a URL. A request that you send again has the same result. You can send a request to any server of the same version. The one thing that the server knows about a job is how far it has got while it runs (refer to [Ask how far a job has got](#ask-how-far-a-job-has-got)), and it forgets this when the job ends.

## Quick start

Start a server. It listens on `http://localhost:9770`, and it needs no API key on this computer:

```
zpp serve
```

Compile a project and print its metrics. Windows 10 and later have `curl.exe`. In Windows PowerShell, `curl` is a different command, and thus you must write `curl.exe`:

```
curl -s -F project=@plan.zpp http://localhost:9770/v1/projects/compile
```

The answer is JSON. It has the [metrics](#metrics) of the project and the outputs that the request asked for. This request asked for none. To ask for outputs, send the options as JSON in a part named `options`. Put the options in a file. This prevents problems with quotation marks in the shell:

```json
{
  "outputs": {
    "project": {},
    "ganttChart": { "format": "png", "width": 1600, "height": 900 },
    "arrowGraph": { "format": "svg" }
  }
}
```

```
curl -s -F project=@plan.zpp -F "options=@options.json;type=application/json" -H "Accept: application/zip" -o plan.zip http://localhost:9770/v1/projects/compile
```

`plan.zip` contains `plan.zpp`, `plan-gantt.png` and `plan-arrow.svg`, each with the name that `zpp` gives it. It also contains `result.json`, which is the JSON answer without the contents of the files. Without `Accept: application/zip`, the answer is JSON. Then each file is in the `outputs` list, as base64 in its `content`.

To simulate the schedule of the project, set the option `runSimulation`. The answer then has the [statistics](#simulation) of the simulation, and the output `simulation` asks for its chart and its CSV files. A request does not give the settings of the simulation, because they are in the project (refer to [The simulation](#the-simulation)):

```json
{
  "runSimulation": true,
  "outputs": {
    "simulation": { "format": "png", "width": 1600, "height": 900 }
  }
}
```

A project that does not compile gets a [problem](#problems) and not an answer. The status is `422`, and the problem lists each error of the compiler. `curl --fail-with-body` makes the command fail in this case. The exit code is 22, and `curl` prints the problem. Thus, you can use the command as a gate in a build:

```
curl --fail-with-body -s -F project=@plan.zpp http://localhost:9770/v1/projects/compile
```

The server also supplies its own description, for each tool that reads OpenAPI ([more information](#fetch-the-description)):

```
curl -s -o openapi.yaml http://localhost:9770/v1/openapi
```

## Conventions

Each rule in this section applies to each operation, unless the text says otherwise.

**Media types.** A request that sends a file is `multipart/form-data`. An answer is `application/json`. When a request to compile asks for a zip with `Accept: application/zip`, the answer is a zip. The description of the API is YAML. A problem is always `application/problem+json`, whatever `Accept` says.

The server negotiates `Accept` by quality. It takes `*/*` and `application/*` for what they are, and `q=0` refuses a type. If `Accept` offers nothing that the operation can answer with, the status is `406`, and the problem says what the operation can answer with. The answer of the operation `compile` varies with `Accept`, and the response says so with `Vary: Accept`.

**Names and values.** The server writes compact JSON in `lowerCamelCase`. It matches names exactly as written, with the case. An enumerated value is a string in `lowerCamelCase`, and never a number, for example `png`, `graphml` or `markdown`.

A time is RFC 3339 with its offset. A date is `2024-01-06`. A duration is ISO 8601 (`PT5S`, `PT2M`) in days, hours, minutes and seconds, and not in longer units. A metric that the server cannot calculate is `null`. The metric is known, and it has no value.

The server refuses a request that names a member that it does not know, with status `422`, and it says which member. An answer can have more members in a later version, and a client must ignore them.

**Request ids.** Each response has the header `Request-Id`. This applies to an answer, a problem, `401`, `404`, `OPTIONS` and a probe. The id has 32 hexadecimal characters. It is the `traceId` of the problem. It is also the trace id on each line of the server log that belongs to the request.

Give the id to the person who operates the server, who can find the request in the log with it. A request that has a [`traceparent`](https://www.w3.org/TR/trace-context/) keeps the trace that it names, and the trace id is the id of the request. The server gives an id of its own to a request that has no `traceparent`.

**Authentication.** A server that only this computer can reach needs no API key. A server that other computers can reach must have a key. Then each path under `/v1` needs the key, in the header `Authorization: Bearer <key>`. A request without the key, or with an incorrect key, gets status `401` with `WWW-Authenticate: Bearer`. The health endpoints, [the description of the API](#fetch-the-description) and [the schema of a project file](#fetch-the-schema-of-a-project-file) are the only paths that need no key.

**A server with no key.** A web page in a browser on the same computer can also reach such a server. Thus, a server with no key refuses a request with an `Origin` header, which a browser adds for a page. It also refuses a request whose `Host` is not `localhost`, a name that ends with `.localhost`, or a loopback address. Each refusal has status `403`, and `detail` says why.

The option `--allow-host` of `zpp serve` adds a name, for example the name that a proxy sends (refer to [A server with no API key](COMMAND-LINE.md#a-server-with-no-api-key)). A request on a Unix domain socket has no such check.

A key has a minimum of 32 characters. A random 256-bit key in base64 has 44 characters, and `openssl rand -base64 32` makes such a key. The server keeps only a hash of the key and compares it in constant time. It logs each request that it refuses, at warning level, with the method, the path and the trace id, but never the key.

Other users of the computer can read a key on a command line. Thus, give `curl` the header from a file with `-H @key-header.txt`. The file has the one line `Authorization: Bearer <key>`.

**Transport.** The API is available to other computers over HTTPS, which accepts TLS 1.2 and TLS 1.3. It is also available over plain HTTP behind a proxy that ends TLS (`--behind-tls-proxy`). The server refuses to listen on plain HTTP that other computers can connect to, unless you tell it so with this option. Plain HTTP sends the key and each project in clear text.

On this computer, the server can listen on plain HTTP, on a Unix domain socket, or on both. Only the user of the server can connect to a Unix domain socket, and it needs no key.

**Compression.** The server compresses JSON, problems and the description of the API with brotli or gzip for a client that accepts them (`Accept-Encoding`). The response says so with `Vary: Accept-Encoding`. The server does not compress a zip again.

**Caching.** Each response has `Cache-Control: no-store`, because the answers contain the project of a user. Two responses are exceptions. A client can cache the response from [`/v1/info`](#ask-what-the-server-is) for one minute. Any cache can keep the response with [the description of the API](#fetch-the-description) for one hour. Each of them has an `ETag` for validation.

**Validation.** Each encoding of a response with an `ETag` (no encoding, brotli or gzip) has its own strong `ETag`, as RFC 9110 asks. A request with `If-None-Match` gets status `304` when one of its tags is the `ETag` of the encoding that the request gets. A response with status `304` has no `Content-Encoding`.

**Limits.** [`/v1/info`](#ask-what-the-server-is) gives the limits of the server, which the operator of the server sets (refer to [Limits](COMMAND-LINE.md#limits)). The server has limits for:

- The size of a request and of a chart
- The time of a job and of a compilation
- The number of iterations of a simulation
- The number of jobs at one time and the number of jobs that wait.

A request beyond a limit gets a problem that names the limit.

**Culture.** The text that the server writes is in the culture of the server, which `/v1/info` names. This text is the `title` and the `detail` of a problem, and the `console`. A client cannot negotiate the culture. A program does not depend on this text. It uses the `type` of a problem and the `code` of its `errors`.

## Compile a project

`POST /v1/projects/compile`

### Request

The request is a `multipart/form-data` body with these parts. Its size is not more than the upload limit of the server. The server refuses a different content type with `415` before it reads the body:

| Part | Type | Notes |
| ---- | ---- | ----- |
| `project` | A file | A project (`.zpp`), as `zpp --input` takes it. The file needs a name, because the outputs get their names from it. The server drops its path, if it has one. A request must have exactly one of `project` and `import`. |
| `import` | A file | An Excel workbook (`.xlsx`) to import into a new project, as `zpp --import` does. The server does not import MS Project files. Import them with `zpp` itself. |
| `options` | JSON | Optional. A file or a field. The server does not insist on the content type of the part, and thus `curl -F 'options={...}'` operates. The maximum size is 64 KB, and the maximum nesting depth is 16. |

The server refuses a part that the operation does not take. It also refuses a `project` or an `import` that you send as a field and not as a file. A part that you send two times gets the same answer. The query parameter `include` asks for more in the answer:

| Parameter | Type | Notes |
| --------- | ---- | ----- |
| `include` | A comma-separated list | The value `console` adds the [console](#console) to the answer. Any other value and any other parameter is a problem with the request. The server does not ignore a parameter that has a spelling error. |

### Options

The options are the options of `zpp`, with the defaults of `zpp`, but without the paths. `zpp` gives the file or directory for an output. A request asks for the output instead, and the answer carries it. A request spells what it asks for in the same way as the answer. Each member of `outputs` is the `kind` of an output in the answer.

| Option | Option of zpp | Description |
| ------ | ------------- | ----------- |
| `scenario` | `--scenario` | The scenario to load, by name or by id. The name is not case-sensitive. The id is the whole id, or a unique prefix of a minimum of four hexadecimal characters. A name that matches has priority over a prefix. Only with a `project`. |
| `compileTracked` | `--compile-tracked` | `true` compiles each tracked scenario of the project, and not only the scenario that the job loads. The new metrics of each scenario replace the metrics that the project holds, which can be stale. The output `project` holds the new metrics, and the answer has `trackedScenarios`. The answer also has `scenarioChart` when the scenario chart of the project has axes. The output `scenarioChart` compiles the tracked scenarios also without this option. The default is `false`. |
| `baseTheme` | `--base-theme` | `light` (the default) or `dark`: the theme of the charts and graphs. |
| `metricsFormat` | `--metrics-format` | `markdown` (the default), `table` or `json`: how the [console](#console) shows the metrics. It has no other effect. |
| `compileTimeout` | `--compile-timeout` | An ISO 8601 duration, from `PT0.001S` to the limit of the server (`maxCompileTimeout`). Without it, the value is `PT5S` as for `zpp`, or the limit if that is shorter. A request cannot disable the limit, but `zpp` can. |
| `now` | `--now` | A time with its offset from UTC, for example `2026-10-03T09:00:00+01:00`. The job uses it in place of the clock for each item that it stamps with a time. |
| `runSimulation` | `--run-simulation` | `true` runs the simulation of the schedule after the project compiles (refer to [The simulation](#the-simulation)). The default is `false`. |
| `outputs` | | What the job produces (refer to the table that follows). |

The members of `outputs` are the outputs that the job can produce, in the order in which it produces them. The job produces an output that the request gives. It does not produce an output that the request does not give. Four outputs have no settings of their own at this time. The request gives them as an empty object. Later, the object can carry settings, and this does not break a request. The output `simulation` is one request for the chart of the simulation and its CSV files. The answer lists each of them as an output of its own (`simulationChart`, `simulationStatistics`, `simulationHistogram`, `simulationPaths`, `simulationActivities` and `simulationIterations`). The output `data` is one request for three CSV files, and the answer lists them as `schedule`, `resourceSeries` and `earnedValueSeries`. The output `scenarioChart` is one request for the chart and two CSV files of its data. The answer lists them as `scenarioChart`, `scenarioChartPoints` and `scenarioChartFits`.

| Member | Option of zpp | Produces | Settings |
| ------ | ------------- | -------- | -------- |
| `project` | `--output` | The project, as `zpp` saves it (`<name>.zpp`) | `{}` |
| `scenarioExport` | `--export` | The loaded scenario, as `zpp` exports it to Excel (`<name>.xlsx`) | `{}` |
| `ganttChart` | `--gantt-*` | The Gantt chart (`<name>-gantt.<format>`) | A chart |
| `arrowGraph` | `--arrow-*` | The arrow graph (`<name>-arrow.<format>`) | A graph |
| `vertexGraph` | `--vertex-*` | The vertex graph (`<name>-vertex.<format>`) | A graph |
| `resourceChart` | `--resource-*` | The resource chart (`<name>-resource.<format>`) | A chart |
| `earnedValueChart` | `--ev-*` | The earned value chart (`<name>-ev.<format>`) | A chart |
| `scenarioChart` | `--scenario-chart-*` | The scenario chart (`<name>-scenario.<format>`), and two CSV files of its data: the points (`<name>-scenario-points.csv`) and the fits (`<name>-scenario-fits.csv`). Refer to [The data of the scenario chart](COMMAND-LINE.md#the-data-of-the-scenario-chart). | A chart |
| `data` | `--data-directory` | The data of the compiled scenario as three CSV files: the table of the critical path method (`<name>-schedule.csv`), the series of the resources (`<name>-resources.csv`) and the series of the earned value (`<name>-earned-value.csv`). Refer to [The data of the schedule](COMMAND-LINE.md#the-data-of-the-schedule). | `{}` |
| `simulation` | `--simulation-*` | The chart of the simulation (`<name>-simulation.<format>`), and its CSV files (`<name>-simulation-statistics.csv`, `-histogram.csv`, `-paths.csv`, `-activities.csv` and `-iterations.csv`). Refer to [The simulation](#the-simulation). | A chart |
| `simulationWorkbook` | `--simulation-workbook-directory` | The result of the simulation as one Excel workbook (`<name>-simulation.xlsx`), with a sheet for the settings and for each of the CSV files, and, for a run, a sheet for the iterations. It is independent of `simulation`. | `{}` |

`<name>` is the name of the file of the project, without its extension. For `plan.zpp`, `<name>` is `plan`. If the request gives a path as the name of the file, `<name>` comes from the part after the last `/`, `\` or `:`. Thus, the name of an output never has a part of a path.

A **chart** is `{ "format": "png", "width": 1600, "height": 900 }`. The `format` is `jpeg` (the default), `png`, `bmp`, `webp` or `svg`. The size is in pixels, from 1 to the chart limit of the server, and the request must give it.

A **graph** is `{ "format": "svg" }`. The `format` is `jpeg` (the default), `png`, `pdf`, `svg`, `graphml` or `dot`. Each option, and each setting of an output, can be `null`. This is the same as if the request does not give it.

A **CSV file** holds the names of the project as data, as RFC 4180 writes them. A name that starts with `=`, `+`, `-` or `@` goes into the file as it is. A spreadsheet program can read such a field as a formula. Thus, do not open a CSV file of a project that you do not trust in a spreadsheet program. A program that reads the file gets each name without a change.

#### The simulation

The simulation draws the duration of each activity from its three-point estimate, in each iteration. An activity that has no estimate keeps its duration. The simulation schedules the resources again in each iteration, and it finds the finish and the critical path. A request does not give the settings of the simulation. They are in the project. A person sets them in the dock "Simulation" of the application, and `zpp -o` saves them. They are the iterations, the distribution, the shape value of the modified beta-PERT distribution, the seed, whether to draw a new seed each time, and the target finish.

- `runSimulation` runs the simulation with those settings. It uses the seed that the project saved, also when the project draws a new seed each time. Thus the same project gives the same result each time. A project that was saved before the simulation has the settings of a new scenario (5000 iterations, the distribution `betaPert`, and the seed 1).
- The server runs at most `maxSimulationIterations` iterations. A project with more than that, and a request with `runSimulation`, is a problem with the type `validation-failed`, at `#/options/runSimulation`. The settings that a run cannot use (no iterations, or a shape value that is not above 0) are the problem `simulation-not-possible`.
- A project can hold the result of the last run. Without `runSimulation`, the answer has the [statistics](#simulation) of that result, and `outputs.simulation` makes its chart and its CSV files from it. The iterations of a run are not in the project, and thus there is no file `simulationIterations` for a result that the project held. A request for `outputs.simulation` that has no `runSimulation`, for a project with no result, is the problem `simulation-not-possible`, at `#/options/outputs/simulation`. The output `simulationWorkbook` has the same rule, at `#/options/outputs/simulationWorkbook`, and the workbook of a result that the project held has no sheet `Simulation Iterations`. A cell of Excel holds 32,767 characters, and the server cuts a longer text and ends it with an ellipsis.
- The limit `maxSimulationIterations` is on what a run costs. A result that the project already holds is given back without it.

### Answer

The status is `200 OK` when the project compiled and the job produced each output that the request asked for:

```json
{
  "metrics": { "networkDuration": 5, "projectStartDate": "2024-01-01", "projectFinishDays": 5, "projectFinishDate": "2024-01-06", ... },
  "outputs": [
    { "kind": "project", "fileName": "plan.zpp", "contentType": "application/json", "content": "ewogICJWZXJz..." },
    { "kind": "ganttChart", "fileName": "plan-gantt.png", "contentType": "image/png", "content": "iVBORw0KGgo..." }
  ]
}
```

- `metrics` has the [metrics](#metrics) of the project.
- `outputs` lists each output, in the order in which the job produced them. This is the order of the table above. The list is `[]` when the request asked for no output. `kind` shows which output it is. `fileName` is the name that `zpp` gives to its file. `contentType` is its media type. `content` is the file, in base64.
- `simulation` has the [statistics](#simulation) of the simulation. It is in the answer when the request ran the simulation, or the project holds a result.
- `trackedScenarios` lists each tracked scenario of the project, in the order of the project. It is in the answer when the request has `compileTracked`. An item has the `path` and the `id` of the scenario, `isCurrent`, and its `metrics`. `isCurrent` is `true` for the scenario that the job loaded, and its metrics are then the same as `metrics`. `metrics` is `null` for a scenario that does not compile. `errors` tells why: the errors of the compiler, or the problems of the check of the project. A scenario whose compilation used more time than the limit has the code `compilationTimedOut`. Such a scenario does not end the job.
- `scenarioChart` has the [data of the scenario chart](#scenario-chart). It is in the answer when the job compiled the tracked scenarios, and the chart of the project has axes.
- With `?include=console`, the answer also has `console` (refer to [console](#console)).

With `Accept: application/zip`, the answer is a zip. `Content-Disposition` names it `<name>.zip`. The zip contains each output as a file, with the name that `zpp` gives it. It also contains `result.json`, which is the answer above without the contents of the files. The time of each entry is the time at which the job ran, or the time that `now` gave.

#### Metrics

The answer has each metric of the project, as a number or `null`. The names are words in `lowerCamelCase`, and the server does not write them in its culture. The costs, billings and margins are estimates. The project calculates them in floating point, in the unit of its figures. This unit has no currency.

| Metric | Description |
| ------ | ----------- |
| `activityRisk`, `activityRiskWithStandardDeviationCorrection`, `criticalityRisk`, `fibonacciRisk`, `geometricActivityRisk`, `geometricCriticalityRisk`, `geometricFibonacciRisk` | The risk metrics. |
| `networkCyclomaticComplexity` | The cyclomatic complexity of the network, a whole number. |
| `networkDuration` | The duration of the network, in days, a whole number. |
| `networkDurationManMonths` | The duration, in person-months. |
| `projectStartDate` | The date on which the work of the project starts, as a date (`2024-01-01`). It is the first working day on `ProjectStart` or after it, and it is day 0 of the schedule (refer to [Times and constraints](PROJECT-FILE.md#times-and-constraints)). |
| `projectFinishDays` | The number of days from the start of the project to its finish. This is the duration of the network. |
| `projectFinishDate` | The date on which the project finishes, in the working calendar of the project, as a date (`2024-01-06`). It is the date of the first day after the last day of work. With `UseClassicDates` in the display settings of the scenario, it is the date of the last day of work. The value is `null`, with `projectFinishDays`, when the project has no duration. |
| `effortEfficiency` | The efficiency of the effort. |
| `peakHeadcount` | The most resources that the schedule allocates on one day. |
| `averageHeadcount` | The mean of the number of resources that the schedule allocates on each day. |
| `peakToAverageHeadcount` | The peak headcount divided by the average headcount. A high value is a team that grows fast for a short time. |
| `activityEffort`, `directEffort`, `indirectEffort`, `otherEffort`, `totalEffort` | The effort. |
| `directCost`, `indirectCost`, `otherCost`, `totalCost` | The costs. |
| `directBilling`, `indirectBilling`, `otherBilling`, `totalBilling` | The billings. |
| `directMargin`, `indirectMargin`, `otherMargin`, `totalMargin` | The margins, as ratios. |
| `directMarginAbsolute`, `indirectMarginAbsolute`, `otherMarginAbsolute`, `totalMarginAbsolute` | The margins, as amounts. |

`zpp --metrics-format json` writes the metrics in the form of the first release, for example `ActivityRisk` and a `ProjectFinish` that is text. It continues to do so. These metrics belong to the command line, and the metrics of this API are different.

#### Simulation

The answer has `simulation` when the request ran the simulation, or the project holds a result. Like the metrics, it has values and not the text that `zpp` prints, and it does not depend on the culture of the server. Every time is a number of days from the start of the project, with the date on which it falls in the working calendar of the project:

```json
"simulation": {
  "iterations": 5000,
  "validIterations": 5000,
  "failedIterations": 0,
  "resourceSchedulingStallIterations": 0,
  "maximumTimeValueExceededIterations": 0,
  "invalidConstraintsIterations": 0,
  "seed": "1",
  "distribution": "betaPert",
  "modifiedBetaShape": null,
  "plannedFinishDays": 26,
  "plannedFinishDate": "2024-01-27",
  "meanDays": 26.4,
  "standardDeviationDays": 3.1,
  "earliestFinishDays": 17,
  "earliestFinishDate": "2024-01-18",
  "latestFinishDays": 41,
  "latestFinishDate": "2024-02-11",
  "percentiles": [
    { "percentile": 5, "finishDays": 21, "finishDate": "2024-01-22" },
    ...
  ],
  "targetFinishDays": 30,
  "targetFinishDate": "2024-01-31",
  "targetProbability": 0.86,
  "missedMaximumLatestFinishTimes": []
}
```

- `iterations` is the number that the simulation ran. `failedIterations` counts the iterations that fail, and `validIterations` counts the others. Each statistic uses the valid iterations only. When every iteration fails, the statistics, the dates and the percentiles have no values (`null`, and `[]` for `percentiles`).
- An iteration fails for one of three reasons, and each reason has a count. `resourceSchedulingStallIterations` counts the iterations in which the resource scheduler cannot place each activity. `maximumTimeValueExceededIterations` counts the iterations in which the schedule goes past the limit of time. `invalidConstraintsIterations` counts the iterations in which an activity cannot finish by its maximum latest finish time. An iteration that misses a maximum latest finish time is a late one. Thus, when such iterations fail, the statistics are too early.
- `missedMaximumLatestFinishTimes` lists each activity that cannot finish by its maximum latest finish time in an iteration. An item has the `activityId` and the `name` of the activity, and `iterations`, the number of iterations in which it cannot finish in time. The activity with the most comes first. The list is `[]` when no activity misses its maximum.
- `seed`, `distribution` and `modifiedBetaShape` are what the simulation used. `modifiedBetaShape` is `null` for each distribution but `modifiedBetaPert`. A project keeps these values with its result. They stay the same for a result that a project saved before a person changed its settings.
- `plannedFinishDays` is the finish of the project as it stands, with the expected duration of each activity. It is the same as `metrics.projectFinishDays` for a project that has no resources to schedule.
- `meanDays` is the mean of the finish. `standardDeviationDays` is the standard deviation of the population, which divides by the number of valid iterations. `earliestFinishDays` and `latestFinishDays` are the smallest and the largest finish.
- `percentiles` lists the 5th, 10th, 25th, 50th, 75th, 80th, 90th, 95th and 99th percentiles. A percentile is the smallest finish that at least that share of the valid iterations reach.
- `targetFinishDays`, `targetFinishDate` and `targetProbability` are in the answer when the project gives a target. The project gives it as a number of working days or as a date (refer to [Times and constraints](PROJECT-FILE.md#times-and-constraints)). `targetFinishDate` is the date of the finish time `targetFinishDays`, as `zpp` shows a finish. Thus, without classic dates, it is the first working day after a target date. `targetProbability` is the share of the valid iterations that finish by the target, from 0 to 1.

The panel of the application, `zpp` and this API make these numbers in the same way. Refer to the [simulation plan](SIMULATION-PLAN.md) for how the simulation works.

#### Scenario chart

The answer has `scenarioChart` when two conditions are true. The job compiled the tracked scenarios (`compileTracked`, or the output `scenarioChart`). The chart of the project has a metric for the axis of X, and for one or two axes of Y. The axes, the fits and the option for absolute values are the settings of the chart that the project keeps. A person sets them in the dock "Scenario Chart" of the application. Thus, the data and the chart always agree:

```json
"scenarioChart": {
  "xMetric": "networkDuration",
  "y1": {
    "metric": "totalCost",
    "curveFitting": "polynomialOrder2",
    "absolute": false,
    "points": [
      { "id": "8f4d2f43-4c1b-4f16-9df8-40e1a2b3c4d5", "path": "Options/Compressed", "x": 90, "y": 21480 },
      ...
    ],
    "fit": { "rSquared": 0.987, "coefficients": [52341.7, -812.5, 4.25], "derivativeCoefficients": [-812.5, 8.5] }
  }
}
```

- `xMetric` and `metric` have the names of the [metrics](#metrics). Thus, a client also finds the values of a scenario there. An axis of Y that has no metric is not in the data.
- `points` has a point for each tracked scenario, in the order of the chart: by `x`, and then by `y`. A metric that a scenario does not have is 0, as on the chart. A scenario that does not compile has no metrics.
- `curveFitting` is the fit that the chart asks for: `none`, `linear`, `exponential`, `logarithmic`, `power`, `polynomialOrder2`, `polynomialOrder3` or `polynomialOrder4`. The axis has no `fit` when the fit is `none`, or when the points have too few different values of `x`. A fit with n coefficients needs n different values. The axis also has no `fit` when the fit is not a curve, for example an exponential fit of a value of 0.
- `coefficients` go from the constant up, and `derivativeCoefficients` are those of the derivative of the curve. The table that follows gives their forms. `rSquared` is the square of the correlation of the curve with the points. It is `null` when the points have one value of `y`.
- `absolute` shows that the chart plots the absolute value of the curve. The coefficients are those of the curve itself.

| `curveFitting` | Curve | Derivative |
| -------------- | ----- | ---------- |
| `linear` | y = c0 + c1·x | y′ = d0 |
| `exponential` | y = c0·e^(c1·x) | y′ = d0·e^(d1·x) |
| `logarithmic` | y = c0 + c1·ln(x) | y′ = d0 / x |
| `power` | y = c0·x^c1 | y′ = d0·x^d1 |
| `polynomialOrder2`, `polynomialOrder3`, `polynomialOrder4` | y = Σ ci·x^i | y′ = Σ di·x^i |

The coefficients have all their digits. Do not round them before you calculate the points of a curve. An example of such a point is the inflection point of a cubic fit of the risk. The output `scenarioChart` writes the same data as two CSV files (refer to [The data of the scenario chart](COMMAND-LINE.md#the-data-of-the-scenario-chart)).

#### Console

The console has the text that `zpp` prints and the exit code of `zpp` in a local run. A client that wants to print and write exactly this uses it, as `zpp --server` does. The console is in the answer when the request asks for it with `?include=console`. It is also in the [problems](#problems) of a job that ran:

```json
"console": {
  "exitCode": 0,
  "standardOutput": "\n| Metrics                 | Values      |\n...",
  "standardError": "",
  "transcript": [
    { "kind": "output", "index": 0 },
    { "kind": "display", "text": "| Metrics                 | Values      |\n..." }
  ]
}
```

- `exitCode` is the exit code of `zpp` in a local run (refer to [Exit codes](COMMAND-LINE.md#exit-codes)).
- `standardOutput` and `standardError` are the text that `zpp` prints on each stream in a local run. Each line ends with `\n`, and the server writes the text in its culture. The log of `zpp` is in neither of them, because the server keeps its own log.
- `transcript` records the job step by step, in the order in which it ran. It has each `line` that the job printed, and each `display` block. A `display` block has `hasErrors` when it reports errors, which `zpp` shows in red. It also has each `errorLine` on the standard error stream, and each `output` when the job produced it, by its `index` in `outputs`. A client that plays back the transcript in order prints and writes the same text and files as a local run, in the same sequence.

## List a project's scenarios

`POST /v1/projects/scenarios`

The request is a `multipart/form-data` body with a part named `project` and no other part, because `zpp --list-scenarios` takes only `--input`. `?include=console` adds the [console](#console).

```json
{
  "scenarios": [
    { "path": "Alpha", "id": "8f4d2f43-4c1b-4f16-9df8-40e1a2b3c4d5", "isTracked": true, "isCurrent": true },
    { "path": "Beta", "id": "17c3e2d9-95a4-4b47-b7ff-51f0a1b2c3d4", "isTracked": false, "isCurrent": false }
  ]
}
```

- `path` names the scenario by its location in the project. A child of another scenario has the path `Alpha/Beta`. `scenario` takes the `path`, and it also takes the `id`.
- `isTracked` shows that the scenario is *tracked*. The scenario chart shows the metrics of the scenario as a point, against the metrics of the axes of the chart. Tracking does not change how the scenario compiles or what its metrics are. The output `scenarioChart` and the option `compileTracked` compile the tracked scenarios. Tracking is not the progress tracking of activities.
- `isCurrent` shows that the scenario is the *current* scenario of the project. This is the scenario that was open when a user saved the project. `zpp` loads it when the request does not name a scenario with `scenario`. A project has a maximum of one current scenario.

The problems are the problems of a compile, where they apply.

## Ask how far a job has got

`GET /v1/jobs/{requestId}`

The server answers a request to compile a project when the job ends. A simulation of a large plan can take minutes, and the caller that waits has no sign. This operation tells how far the job has got. `requestId` is the id of the request that began the job. It is the trace id that the request gave in its `traceparent` (refer to [Conventions](#conventions)). A caller that wants to ask must send a `traceparent`, because the server chooses a trace id for a request that has none, and the caller does not know it before the answer comes.

```json
{
  "id": "4bf92f3577b34da6a3ce929d0e0e4736",
  "state": "running",
  "startedAt": "2026-10-18T09:00:00+01:00",
  "elapsed": "PT12.5S",
  "progress": { "done": 2340, "total": 5000 }
}
```

- `state` is `running`. The server has a status for a job only while the job runs. The status of a job that has ended is not kept (refer to [Deviations from the guide](#deviations-from-the-guide)). The answer to the request of the job is the only word of its end.
- `progress` says how many iterations of the simulation have run (`done`) of the iterations that it has (`total`). It is `null` when the job does not run a simulation, and before the simulation begins. The simulation is the only step that reports.
- `elapsed` is the time since the server began the job. The job begins when the server has read the request and has a place for it among the jobs.
- The answer has `Retry-After`, the number of seconds to wait before you ask again. A caller must not ask more often. `zpp --server` asks every two seconds, and only when its log shows the answer (`--verbose`).
- A job that has not begun, and a job that has ended, have no status. The answer is `404`. A caller that asks before the server has the job gets `404` also. It asks again.
- An `id` that is not 32 hexadecimal characters is `400`. The request needs the API key, as the other requests under `/v1` do, and the operation does not use one of the places among the jobs. Thus it answers also when all the places are in use.
- Two requests in one trace have the same id. The job that began first has the id for as long as it runs.

`OPTIONS` gets status `204` with `Allow: GET, OPTIONS`.

## Ask what the server is

`GET /v1/info`

```json
{
  "version": "0.11.0-rc.2",
  "culture": "en-GB",
  "timeZone": "Europe/London",
  "limits": {
    "maxJobs": 4,
    "maxQueue": 8,
    "maxUploadMegabytes": 50,
    "maxChartWidth": 5000,
    "maxChartHeight": 5000,
    "maxSimulationIterations": 100000,
    "jobTimeout": "PT2M",
    "maxCompileTimeout": "PT1M",
    "maxConnections": 100
  }
}
```

- `culture` is the culture in which the server writes numbers and dates. It is an empty string for the invariant culture, which a server on Linux has when nobody sets a culture. `timeZone` is the time zone in which the server writes times. It gives the IANA name, for example `Europe/London`, and not the name that the system uses. It does not change the dates of a project, which are days (refer to [Times and constraints](PROJECT-FILE.md#times-and-constraints)).

- `maxJobs` jobs can run at one time, and `maxQueue` more jobs can wait for a free place. The server turns away more requests (`503 busy`).

- The server keeps `maxConnections` connections open at one time. It closes a connection above the limit at once, with no answer. The limit counts each connection, also one to a path that needs no API key. It is more than `maxJobs` and `maxQueue` together, so that a request that waits for a free place gets its `503`. By default, it is 100, or more for many jobs (refer to [Limits](COMMAND-LINE.md#limits)).

- A request with its files has a maximum of `maxUploadMegabytes` megabytes. A client that sends a larger request gets status `413` at once only when it sends the header `Expect: 100-continue`, as curl does. Without this header, the server closes the connection while the client sends the request, and the client gets no answer. Thus, compare the size of a request with `maxUploadMegabytes` before you send it. A chart has a maximum of `maxChartWidth` by `maxChartHeight` pixels.

- A project has limits of its own, which `/v1/info` does not give. These are 2,000 activities, 1,000 resources, 100 work streams, 1,000 holidays, and 100,000 days for each duration and each time. A project that is out of these limits does not compile (`P0080`, refer to [Codes of the compiler](#codes-of-the-compiler)).

- A project can have a maximum of `maxSimulationIterations` iterations for the server to run its simulation. Each iteration schedules the resources again, which costs about as much as a compilation, and thus `jobTimeout` also stops a simulation that is too slow.

- The server stops a job that uses more time than `jobTimeout` (`503 job-timeout`). This time starts when the server starts to read the body of the request. Thus, it includes the upload, and a request that does not arrive in this time gets the same problem. A simulation stops between two groups of iterations. The count of the holidays of a custom calendar stops too, and the job stops after that step, also after its last step. The `compileTimeout` of a request has a maximum of `maxCompileTimeout`.

- The information cannot change while the server operates. Thus, the response has a strong `ETag`, and a client can keep it for one minute (`Cache-Control: private, max-age=60`). A request with `If-None-Match` and the `ETag` gets status `304`. `HEAD` gets the headers only.

`OPTIONS` on each of the paths gets status `204` with the header `Allow`. The value is `POST, OPTIONS`, it is `GET, OPTIONS` for `/v1/jobs/{requestId}`, and it is `GET, HEAD, OPTIONS` for `/v1/info`, `/v1/openapi` and `/v1/schemas/project`. The two operations with POST also get `Accept-Post: multipart/form-data`. `OPTIONS` needs the API key, as the other requests under `/v1` do, but not on `/v1/openapi` and `/v1/schemas/project`.

## Fetch the description

`GET /v1/openapi`

This operation gives the description of this API, [`openapi.yaml`](openapi.yaml), in the version from the time of the build of the server. It is the file of the repository, byte for byte. Thus, a server describes what it takes, and not what a different version of it took.

```
curl -s -o openapi.yaml http://localhost:9770/v1/openapi
```

```
HTTP/1.1 200 OK
Content-Length: 56562
Content-Type: application/openapi+yaml
Date: Sun, 04 Oct 2026 18:42:54 GMT
Cache-Control: public, max-age=3600
ETag: "327657af6f700650fad3968337480cff"
Vary: Accept
Request-Id: deb7630432becdbd9ed7809ae90af7b0
X-Content-Type-Options: nosniff
```

- The description is YAML. A request asks for it as `application/openapi+yaml`, the media type of a description of OpenAPI, or as `application/yaml`. A request that gives no `Accept` gets `application/openapi+yaml`. Any other `Accept` gets status `406`, and the problem names the types that the server can answer with. The server does not offer the description as JSON.
- The description needs no API key, and `HEAD` and `OPTIONS` on it need none. It holds only what is in the repository, and a tool must read what a server takes before it receives the key. With the schema of a project file, it is one of the two paths under `/v1` that need no key.
- The description cannot change while the server operates. Thus, the response has a strong `ETag`, and any cache can keep it for one hour (`Cache-Control: public, max-age=3600`). A request with `If-None-Match` and the `ETag` gets status `304`. The response varies with `Accept` and says so, and the server compresses it for a client that accepts compression. `HEAD` gets the headers only.
- The first server that the description names is `/`. Thus, the server from which a client fetches the description is the server that the description describes. The file in the repository names no server, and a tool receives the address of a server.

## Fetch the schema of a project file

`GET /v1/schemas/project`

This operation gives the JSON Schema of the project file (`.zpp`), [`zpp.schema.json`](zpp.schema.json), in the version from the time of the build of the server. It is the file of the repository, byte for byte. A program that writes a plan can check the plan against it before it sends the plan. [The project file](PROJECT-FILE.md) gives the rules that a schema cannot say.

```
curl -s -o zpp.schema.json http://localhost:9770/v1/schemas/project
```

- The schema describes the latest version of the format. It is strict about the names of the members, because the server ignores a member that it does not know. Thus, a misspelt member changes nothing, and the server does not tell you.
- A request asks for the schema as `application/schema+json`, the media type of a JSON Schema, or as `application/json`. A request that gives no `Accept` gets `application/schema+json`. Any other `Accept` gets status `406`.
- The schema needs no API key, as the description needs none. It holds only what is in the repository. It cannot change while the server operates. Thus, the response has a strong `ETag`, any cache can keep it for one hour, and `HEAD` gets the headers only.

## Probes

`GET /health/live` answers `200` when the server listens. `GET /health/ready` answers `200` after the warm-up of the server, which takes some seconds after the start, and `503` before that. Each probe answers in plain text, needs no API key, and sends `Cache-Control: no-store`. The server also processes jobs that arrive before it is ready, but more slowly.

## Problems

When the server cannot answer a request, it answers with [problem details](https://www.rfc-editor.org/rfc/rfc9457) in `application/problem+json`:

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#compilation-failed",
  "title": "The project did not compile",
  "status": 422,
  "detail": "The project has a compilation error.",
  "traceId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "errors": [
    { "pointer": "#/project", "code": "P0010", "detail": "Invalid activity dependencies:\n999 is invalid but referenced by: 1" }
  ]
}
```

- `type` shows the kind of the problem, and a program uses it to select its action. It is the address of the section of this kind in this document, and it never changes. `title` is the same for each problem of its type. `detail` says, for persons, what is wrong this time.
- `status` is the HTTP status. A client can rely on this split. Status `400` means that the server cannot understand the request. Status `422` means that the server understands the request, but it cannot process the project or what the request asks for. Status `500` means that the server failed. Status `503` means that the server is busy or ran out of time. A script that gates a build on a compile can use `curl --fail-with-body` and the exit status.
- `traceId` is the id of the request, which is also its `Request-Id`.
- `errors` lists each problem in the content of the request, and not only the first. Each item has the location of the problem, a `code` for the rule that it breaks, and `detail`. The `detail` is a phrase that continues from the location, for example `must be from 1 to 5000 pixels`. A **pointer** is a JSON pointer in URI-fragment form. It points into the request as OpenAPI models a multipart body: an object whose properties are its parts. For example, `#/project` is the file, and `#/options/outputs/ganttChart/width` is a member of the options. A problem with a query parameter has `parameter` in place of `pointer`.
- With `?include=console`, `console` is in the problems of a job that ran. `metrics` and `outputs` are in `output-failed`: they have what the job had when it failed.

A request can have both kinds of problem: the server cannot understand it, and what it says is not valid. The server answers it with status `400`, and it lists each problem.

### Codes

The `code` of an error is one of the codes below, and a program can rely on them. For a project that did not compile, the code is the code of the compiler, for example `P0010`:

| Code | Means |
| ---- | ----- |
| `required` | Something that must be there is not there. |
| `unknownProperty` | A member, a part or a parameter that the operation does not know. |
| `wrongType` | A value of a different type than the member takes. |
| `notAllowed` | A value that the member does not take, or a member that is not allowed here. |
| `invalidFormat` | A value that is not in the format of the member, or JSON that is not valid JSON. |
| `outOfRange` | A number, a duration or a date outside the limits. |
| `notAllowedWithImport` | `scenario` with a workbook to import. Only a project has scenarios. |
| `noResult` | The outputs of the simulation, asked for from a project that holds no result, in a request that does not run the simulation. |
| `tooLarge` | A part larger than the limit. |
| `unsupportedFormat` | A file in a format that the server does not read. |
| `unreadable` | A file that the server cannot read. |
| `workbookTooLarge`, `tooManyRows`, `tooManyCells` | The size of a workbook to import: its parts hold more than 100 MB when they are unpacked, a sheet has more than 10000 rows that hold a value, or the workbook has more than 10 million cells to read. |
| `formulaWithoutResult` | A cell of a workbook to import holds a formula, and the file keeps no result of it. The cell is a title, or it is in a column that the import reads. The import does not calculate formulas, and it stops at the first such cell. The import does not examine a column with a title that it does not know. |
| `noKnownSheet`, `missingHeader`, `missingColumn`, `duplicateColumn` | The shape of a workbook to import: it has none of the sheets that the import reads, a sheet has no row of titles, a sheet that has rows has no column `Id`, or two columns have a title that the import reads. |
| `missingValue`, `duplicateId`, `unknownActivity` | The rows of a workbook to import: an `Id` is blank, an `Id` is the `Id` of an earlier row of the sheet, or a row of a tracker sheet is for an activity that the workbook does not have. |
| `excelError`, `notAWholeNumber`, `notANumber`, `notTrueOrFalse`, `notADate`, `notAChoice`, `notAColor` | A cell of a workbook to import: it holds an error of Excel (for example `#N/A`), or it holds a value that is not of the kind of its column. A holiday rule of a workbook that repeats more often than each day, or that the calendar cannot read, gets `notAllowed` at its cell. A date that the calendar cannot count to gets `outOfRange` at its cell, as in a project file. So does a date before 0001-01-02 or after 9999-12-30, in each time zone. |
| `notFound`, `ambiguous`, `hasNoData` | The scenario does not exist, the name matches more than one scenario, or the scenario holds no data. |
| `failed` | The job cannot produce an output. |

The check of a project before the load also uses `required`, `outOfRange`, `notAllowed`, `duplicateId` and `hasNoData`, and `notFound` and `outOfRange` for a warning. Each error is then at the place of its problem in the project (refer to [What zpp checks before the load](PROJECT-FILE.md#what-zpp-checks-before-the-load)).

### Codes of the compiler

A project that does not compile gets the code of the compiler (`compilation-failed`). The `detail` of the error names the activities. These are the codes:

| Code | Means | What to do |
| ---- | ----- | ---------- |
| `P0010` | An activity depends on an id that no activity has. | Add the activity, or remove the id from the dependencies. |
| `P0020` | The dependencies make a cycle. | Remove one dependency of the cycle. |
| `P0030` | The constraints of an activity contradict each other. The activity has both `MinimumFreeSlack` and a maximum latest finish, or its minimum earliest start and its duration go past its maximum latest finish. | Remove a constraint, or change it. |
| `P0040` | Each resource is an explicit target, but an activity has no target resource. | Give the activity a target, or add a resource that is not an explicit target. |
| `P0050` | The compiler cannot remove the dependencies that are not necessary. | This is an error of the compiler. Report it. |
| `P0060` | An activity can use only its explicit target resources, and some of them are not available, for example because they are not active. | Make the resources active, or change the targets. |
| `P0070` | The data of an activity or a resource does not agree with itself. | This is an error of the application. Report it. |
| `P0080` | A value or a count is out of the limits. Examples are a duration, an estimate of a duration or a time above 100,000 days, more than 2,000 activities, or more than 1,000 resources. Others are more than 100 work streams, or more than 1,000 holidays. `zpp` changes a value below 0 to 0 before the compile. The calendar can also be out of the limits. It has no working day in the 366 days from `ProjectStart`, or the schedule meets more than 366 days off in a row. | Correct the value, make the plan smaller, or give the calendar more working days. |
| `C0010` | The calculated times break a constraint, for example a maximum latest finish that an activity cannot meet. The detail names the activities whose times are not valid. These can be the activities before the activity that has the constraint, and not that activity. | Move the constraint, or make the activities before it shorter. |
| `C0020` | The scheduler cannot put each activity on the resources, or the schedule goes past 100,000 days. | Check the targets of the activities, and the resources. |

### The kinds of problem

The name of each section is the last part of its `type`.

#### malformed-request

`400`. The server cannot understand the request. These are the possible causes:

- The server cannot read the parts as `multipart/form-data`, for example a body that ends before its closing boundary.
- The `options` are not JSON.
- A query parameter is not a parameter that the operation takes.
- A query parameter has a value that `include` does not have.

A client cannot correct this by a change to what it says. It must correct how it says it. Do not send the request again without a change.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#malformed-request",
  "title": "The request could not be understood",
  "status": 400,
  "detail": "The request has 2 problems.",
  "traceId": "56a374c353c621113aedeb980f329e0b",
  "errors": [
    { "parameter": "include", "code": "notAllowed", "detail": "'metrics' is not something the answer can include: use console" },
    { "pointer": "#/options", "code": "invalidFormat", "detail": "must be valid JSON (line 2, position 1)" }
  ]
}
```

#### validation-failed

`422`. The server understands the request, but what it says is not valid. A request is not valid in these cases:

- A part is missing, the request gives a part twice, or a part is not known.
- An option is not known, it has an incorrect type, it is not one of its values, or it is out of range.
- The request gives `scenario` with `import`.
- The request gives an output of the simulation, but no `simulation`, or a shape value for a distribution that has none.
- A file has no name.

`errors` has each problem.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#validation-failed",
  "title": "The request is not valid",
  "status": 422,
  "detail": "The request has 4 problems.",
  "traceId": "5c69656d2c55ff91fe9b25ed75481324",
  "errors": [
    { "pointer": "#/options/compileTimeout", "code": "outOfRange", "detail": "must be from PT0.001S to PT1M" },
    { "pointer": "#/options/outputs/ganttChart/width", "code": "outOfRange", "detail": "must be from 1 to 5000 pixels" },
    { "pointer": "#/options/outputs/ev", "code": "unknownProperty", "detail": "is not known here: check its spelling" },
    { "pointer": "#/options/colour", "code": "unknownProperty", "detail": "is not known here: check its spelling" }
  ]
}
```

#### project-not-readable

`422`. The server cannot read the file that the request sends as the project or as the workbook to import. `errors` has `unreadable` at `#/project` or `#/import`. With `include=console`, the console has the message of `zpp` that gives the reason on its standard error stream, and the exit code is 1. This is the answer to a request that sends `sample.xlsx`, a workbook, as the `project`:

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#project-not-readable",
  "title": "The project could not be read",
  "status": 422,
  "detail": "The file could not be read as a project.",
  "traceId": "d7edba72f6893b71f0d947b1e0bb763d",
  "errors": [
    { "pointer": "#/project", "code": "unreadable", "detail": "The file could not be read as a project." }
  ],
  "console": {
    "exitCode": 1,
    "standardOutput": "",
    "standardError": "Unexpected character encountered while parsing value: P. Path '', line 0, position 0.\n",
    "transcript": [
      { "kind": "errorLine", "text": "Unexpected character encountered while parsing value: P. Path '', line 0, position 0." }
    ]
  }
}
```

The server also checks a project before it loads it. It refuses a project that the load cannot get past, or that would not give what it says. `errors` then has one error for each problem, at its place in the project, for example `#/project/Files/0/Scenario/ProjectStart`. [What zpp checks before the load](PROJECT-FILE.md#what-zpp-checks-before-the-load) gives the codes.

A workbook to import can have problems in its cells. The server reads the whole workbook, imports nothing, and answers with this same kind of problem. `errors` has one error for each problem, at `#/import`, up to 100. The `code` of an error is one of the codes for the cells of a workbook (see the table of the [codes](#codes)). The `detail` of an error gives the place of the problem (the sheet and the cell, then the title of the column and the name of the row in brackets) and says what is wrong. The `detail` of the problem gives the number of problems. If the workbook has more than 100, the `detail` of the problem also says that only the first 100 are listed, and the console ends with the number of the others. A file that is not a workbook at all is not a problem of this type: its answer is the one above, with the code `unreadable`. This is the answer to a workbook with two cells of text in a column of numbers:

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#project-not-readable",
  "title": "The project could not be read",
  "status": 422,
  "detail": "The import was cancelled and nothing was changed. Problems found in the file: 2.",
  "traceId": "8f1c0f3b3a5b4f0f8ad1c9c5a0f2b7e4",
  "errors": [
    { "pointer": "#/import", "code": "notAWholeNumber", "detail": "Activities!C2 (Duration, Design the wall): \"soon\" is not a whole number." },
    { "pointer": "#/import", "code": "notAWholeNumber", "detail": "Activities!C3 (Duration, Build the wall): \"later\" is not a whole number." }
  ]
}
```

#### compilation-failed

`422`. The project compiled with errors. `errors` has each error of the compiler, with its code, at `#/project` (or `#/import`). The example [above](#problems) is such a problem. With `include=console`, the console has the report of the compiler as `zpp` prints it, and the exit code is 3.

`warnings` has the warnings of the check of the project, as in the answer of a compile, when the project has some. For example, a maximum finish date before the start of the project explains a `C0010` of its activity.

#### compilation-timed-out

`422`. The compilation did not end within its `compileTimeout`. This does not show if the project is valid. Increase `compileTimeout`, up to the limit of the server. The exit code is 4.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#compilation-timed-out",
  "title": "The compilation ran out of time",
  "status": 422,
  "detail": "The compilation did not finish within its time limit.",
  "traceId": "9f1c0e3a5d7b4c28a6e41b0d93f2c7a8"
}
```

#### scenario-not-selectable

`422`. The server cannot select the scenario that `options.scenario` names. `errors` has `notFound`, `ambiguous` or `hasNoData` at `#/options/scenario`, and the exit code is 1.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#scenario-not-selectable",
  "title": "The scenario cannot be selected",
  "status": 422,
  "detail": "No scenario matches 'Gamma'",
  "traceId": "51205d67f2ec394b8a00ec1b86f88e4c",
  "errors": [
    { "pointer": "#/options/scenario", "code": "notFound", "detail": "No scenario matches 'Gamma'" }
  ]
}
```

#### simulation-not-possible

`422`. The simulation that the request asks for cannot be done with the project. `errors` has `noResult` at `#/options/outputs/simulation`. This is for a request that asks for the outputs of the simulation and does not run it, for a project that holds no result. `errors` has `outOfRange` at `#/options/runSimulation` when the request runs the simulation with settings that a run cannot use. The exit code is 1.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#simulation-not-possible",
  "title": "The simulation cannot be done",
  "status": 422,
  "detail": "The plan has no simulation result to make the outputs from, and the simulation was not asked to run.",
  "traceId": "7d31c8a4f2e94b0c9a65d2e17b8f40c3",
  "errors": [
    { "pointer": "#/options/outputs/simulation", "code": "noResult", "detail": "The plan has no simulation result to make the outputs from, and the simulation was not asked to run." }
  ]
}
```

#### output-failed

`500`. The project compiled, but the job did not produce an output that the request asked for. `errors` names each output that the job did not produce, at `#/options/outputs/<kind>`, with `failed`. `outputs` has the other outputs, which the job produced, and `metrics` has the metrics of the project. `simulation` has the statistics of the simulation, when the job ran one and it gave a result. `trackedScenarios` has the tracked scenarios, when the request has `compileTracked`. `scenarioChart` has the data of the scenario chart, as the answer has it. A simulation that cannot run, for a project that has no activities, is a failure of the job in the same way. The exit code is 1.

`warnings` has the warnings of the check of the project, as in the answer of a compile, when the project has some.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#output-failed",
  "title": "An output could not be produced",
  "status": 500,
  "detail": "The gantt chart could not be produced.",
  "traceId": "c40b7e9a21d84f6b8d35a7e0f1926b4d",
  "errors": [
    { "pointer": "#/options/outputs/ganttChart", "code": "failed", "detail": "The gantt chart could not be produced." }
  ],
  "metrics": { "networkDuration": 5, "projectStartDate": "2024-01-01", "projectFinishDays": 5, "projectFinishDate": "2024-01-06", ... },
  "outputs": [
    { "kind": "project", "fileName": "plan.zpp", "contentType": "application/json", "content": "ewogICJWZXJz..." }
  ]
}
```

#### unexpected-error

`500`. This is each failure that the server did not expect. The reason is in the log of the server, under the trace id of the request. It is not in the answer, and the answer has no information about the server, its paths or its source code. Give the `traceId` to the person who operates the server.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#unexpected-error",
  "title": "The server could not process the request",
  "status": 500,
  "detail": "The server failed to process the request. Its log says why, under the request's trace id.",
  "traceId": "7be0d4a91c3f4e5a8b26f9d1c0e7a354"
}
```

#### busy

`503`, with `Retry-After: 5`. The server runs the maximum number of jobs at one time, and the maximum number of jobs wait. The server did not run the request, and thus you can send it again. Wait for the time in `Retry-After`. Wait longer each time, with a small random change. Then the clients that wait do not all come back at the same time.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#busy",
  "title": "The server is busy",
  "status": 503,
  "detail": "The server is running all the jobs it can, with as many waiting as it allows. Try again shortly.",
  "traceId": "002ff9eeea0321b50b20f508d7d0b4e6"
}
```

#### job-timeout

`503`, with `Retry-After: 5`. The job used more time than the server allows for a job (`jobTimeout` in `/v1/info`), and the server stopped it. The status is `503` and not `504`, because the own limit of the server stopped the job. The [RESTful API Guide](RESTFUL-API-GUIDE.md) gives this rule ([RL-5](RESTFUL-API-GUIDE.md#11-rate-limiting-and-resource-protection)). Do not send the request again without a change, because the job reaches the time limit again. Make the job smaller: use fewer outputs, smaller charts, or fewer iterations in the simulation.

The time of a job includes the upload of the request, and the `detail` says when the request does not arrive in that time. The job reads no more of the body, and so the answer has `Connection: close`. After the answer, the server reads the rest of the body and drops it, for 5 seconds at most. Thus, a client that still sends can read the answer. Then the server closes the connection. Send the next request on a new connection.

```json
{
  "type": "https://github.com/countincognito/Zametek.ProjectPlan/blob/master/docs/API.md#job-timeout",
  "title": "The job took too long",
  "status": 503,
  "detail": "The job ran for longer than the server's limit of 120 seconds, and was stopped.",
  "traceId": "4879f96e5055e1e6d6c598b43dee3fe0"
}
```

### Problems without a kind of their own

These problems have only their status, with the `type` that RFC 9110 gives to it:

| Status | When |
| ------ | ---- |
| `401` | The request needs the API key and does not have it, or it has an incorrect key. The response has `WWW-Authenticate: Bearer`. |
| `403` | The server has no API key, and the request has an `Origin` header, or its `Host` is not this computer. |
| `404` | There is nothing at the path. |
| `405` | The path does not take the method. `Allow` shows the methods that it takes. |
| `406` | `Accept` offers nothing that the operation can answer with. `detail` says what it can answer with. |
| `413` | The request is larger than the server accepts, or the `options` are larger than 64 KB. |
| `415` | The request is not `multipart/form-data`, or the file to `import` is not a workbook (`unsupportedFormat` at `#/import`). |

The web server itself refuses a request that it cannot read at all. Examples: a malformed request line, a header that is too large, or a request that is too slow. It does this before the API sees the request, and it answers with a status and no body.

## What zpp --server does with each answer

`zpp --server` sends the request that this API takes. The request has the project as `project`, or the workbook as `import`, the options of `zpp` without the paths, `?include=console`, `Accept: application/json` and a `traceparent`. `zpp` reads the answer by its status and its `type`. A run on a server ends in the same way as a local run, for each answer of the server. The exit code is the exit code of the console.

| Answer | What zpp does | Exit code |
| ------ | ------------- | --------- |
| `200` | Plays back the transcript of the console, and writes each output where its options say. | 0 |
| `422` `project-not-readable`, `scenario-not-selectable` or `simulation-not-possible`, and `500` `unexpected-error` | Plays back the console, which has the message on the standard error stream. | 1 |
| `422` `compilation-failed` | Plays back the console: the report of the compiler. | 3 |
| `422` `compilation-timed-out` | Plays back the console. | 4 |
| `500` `output-failed` | Writes the outputs that came, and plays back the console. | 1 |
| A redirect (a status from `300` to `399`) | Does not follow it, and sends nothing to the new address. Shows the address from `Location`. | 5 |
| `503` `busy` | Waits for the time in `Retry-After`, and longer each time. The wait doubles, up to half a minute, with a small random addition. Then it tries again, for up to two minutes. | Then 5 |
| `503` `job-timeout`, the statuses `400`, `401`, `403`, `406`, `413` and `415`, `422` `validation-failed`, no answer, and an answer that `zpp` cannot read | Shows the reason from `detail` and `errors`, with the id of the request. | 5 |

An answer whose console has an exit code that does not match its kind is an answer that `zpp` cannot read. An example is a `compilation-failed` with exit code 0. Then `zpp` exits with code 5, and it prints and writes nothing.

While the server runs the job, `zpp --server --verbose` asks [how far the job has got](#ask-how-far-a-job-has-got), and it writes `Simulation on <server>: <done> of <total> iterations` to the standard error stream. It starts to ask after two seconds, and then as often as `Retry-After` says. A failed question does not fail the run. Without `--verbose`, `zpp` does not ask. Ctrl+C cancels the request, and the server stops the job (refer to [Stop a run](COMMAND-LINE.md#stop-a-run)).

## Operations

### The log

The server writes its log to the standard error stream, as `zpp` does. The log has these items:

- The start, the listening and the warm-up of the server
- A line for each request that the server answers
- The warnings and errors of its jobs and of the web server.

`--verbose` adds the informational output of the jobs and of the web server. Each line that belongs to a request has its trace id, which is the `Request-Id` of its response. `--log-format` selects the format of a line:

```
[16:30:43 INF] e43883d465069541ad7661173c4ec4fc POST /v1/projects/compile: 200 ok, exit code 0, after 35 ms
[16:30:44 WRN] 75343173ee6b17eac0d809a803f55737 Compilation failed with 1 error(s)
[16:30:44 INF] 75343173ee6b17eac0d809a803f55737 POST /v1/projects/compile: 422 compilation-failed, exit code 3, after 18 ms
```

This is the format for persons (`--log-format text`, the default). The time is the time of the server. The format for a program is one object for each line (`--log-format json`):

```json
{"timestamp":"2026-10-04T15:30:53.582Z","level":"information","message":"POST /v1/projects/compile: 200 ok, exit code 0, after 40 ms","traceId":"dff96d60bf13644b7826fa3c90d66985","properties":{"method":"POST","path":"/v1/projects/compile","statusCode":200,"problem":"ok","exitCode":0,"elapsedMilliseconds":40,"sourceContext":"Zametek.ProjectPlan.CommandLine.ProjectEndpoints","requestId":"0HNP25HS0SVIJ:00000001","requestPath":"/v1/projects/compile","connectionId":"0HNP25HS0SVIJ"}}
```

The JSON object has these members:

- `timestamp`: the time in UTC, RFC 3339
- `level`: `verbose`, `debug`, `information`, `warning`, `error` or `fatal`
- `message`
- `traceId`, for a line that belongs to a request
- `exception`, for a line that has an exception
- `properties`, in `lowerCamelCase`, which are the values that the server used to write the line.

`problem` is `ok` for an answer. For a problem that has a kind, it is the kind, for example `compilation-failed`. For a problem that has no kind, for example a `415` or a `406`, it is `refused`. The web server adds properties of its own. `requestId` and `connectionId` are examples. A program that reads the log must ignore properties that it does not know.

The server logs a request that it refuses for its API key at warning level, and the line has no key. Examples: `GET /v1/info: refused, no API key`, or `refused, API key not accepted`.

A value in a line can come from a caller. Examples are the path of a request and the title of a scenario in a project that the caller sends. The text format writes each control character in a value as an escape, so that a value cannot end a line. A line end is `\n` or `\r`, and any other control character is `\u` and four hexadecimal digits. A tab and a backslash stay as they are. The JSON format keeps the value, and writes it as JSON does.

### Objectives

`zpp serve` is a tool that its users operate for themselves. Thus, it states no availability objective. `jobTimeout` limits its latency. A warm server compiles a small plan in tens of milliseconds, and it compiles a larger plan in the time that the plan needs.

## Security review

This table compares the OWASP API Security Top 10 (2023) with the API in its present form. Each release repeats the review, as [SEC-20](RESTFUL-API-GUIDE.md#105-operating-securely) of the guide requires:

| Risk | Where the API stands |
| ---- | -------------------- |
| API1 Broken object level authorization | The server stores nothing, and thus it has no objects to authorize. A request is about the project that it carries. The one object is the status of a job that runs. The id of a job is 128 bits that the caller chose, and the caller needs the API key to ask about it. The status holds no part of the project. It holds a count of iterations and two times. |
| API2 Broken authentication | The API has one shared key. It has a minimum of 32 characters, and the client sends it as a bearer token. The server keeps it as a hash and compares it in constant time. Beyond this computer, TLS protects it. The server logs refusals without the key. A Unix domain socket belongs to the user alone. |
| API3 Broken object property level authorization | The server checks each member of a request. It refuses a member that it does not know, and thus a request cannot assign a property that it must not assign. The answer holds only what the operation produces. |
| API4 Unrestricted resource consumption | The server limits the size of a request, the size and the depth of its `options`, and the size of a chart. It also limits the iterations of a simulation, the time of a job and of a compilation, and the number of jobs that run at one time and that wait. It turns away the other requests with `Retry-After`. |
| API5 Broken function level authorization | The API has one role. Whoever has the key can use each operation. The health endpoints need no key, because they show only if the server is ready. The description of the API and the schema of a project file need no key, because they are files of the repository. |
| API6 Unrestricted access to sensitive business flows | The operations calculate from what they receive, and they keep nothing. The limits restrict what one client can ask for. |
| API7 Server side request forgery | The server never fetches a URL, because nothing in a request names a URL. |
| API8 Security misconfiguration | The API accepts TLS 1.2 and TLS 1.3. It refuses plain HTTP beyond this computer, unless you say that a proxy ends TLS. It sends no `Server` header. Each response has `nosniff` and `no-store`. The server answers a failure that it did not expect in a generic way, with no information about its paths, types or source code. The API has no CORS, because no browser calls it. |
| API9 Improper inventory management | The API has one version, `/v1`. `openapi.yaml` and this document describe each path. A test holds the description to the server, and the server supplies the description at `/v1/openapi`. `/v1/info` shows what the server is. |
| API10 Unsafe consumption of APIs | The server calls no other API. |

## Deviations from the guide

The API follows the [RESTful API Guide](RESTFUL-API-GUIDE.md), version 1.2. This section records each rule that the API does not follow, or each option that a rule gives to the API, and the reason ([section 0.5](RESTFUL-API-GUIDE.md#05-deviations) of the guide). The description of the API records the same information, as [DOC-2](RESTFUL-API-GUIDE.md#13-documentation-testing-and-governance) asks. A test makes sure that its list of rules matches this list:

| Rule | Deviation | Reason |
| ---- | --------- | ------ |
| [ASY-1](RESTFUL-API-GUIDE.md#9-long-running-and-bulk-operations) | The API answers a job in its request, and `jobTimeout` limits the job. If a job uses more time, the server stops it (`503`) and does not continue it as a `202`. While a job runs, `GET /v1/jobs/{requestId}` tells how far it has got (ASY-2). The server keeps this status only for as long as the job runs. | The server keeps nothing between requests. To continue a job, the server must keep results, owners and an expiry. ASY-1 lets a service that keeps nothing stop the job at its limit instead. The status of a job that runs is the state of the process, and it is gone with the job. |
| [REP-7](RESTFUL-API-GUIDE.md#3-representations) | The costs, billings and margins in `metrics` are floating-point numbers. | The engine calculates them in this way, and a project has no currency. They are estimates in the unit of the figures of the project, and not amounts of money. REP-7 lets such values be JSON numbers. |
| [COL-1](RESTFUL-API-GUIDE.md#51-the-collection-representation), [COL-2](RESTFUL-API-GUIDE.md#52-paging-sorting-filtering-and-selection) | `scenarios` and `outputs` are plain arrays and not paged `items`. | They are bounded parts of what the caller sent, and not collections that the server holds. COL-1 says that a bounded array inside a representation is a plain array under a descriptive name. |
| [ACT-4](RESTFUL-API-GUIDE.md#12-actions-procedural-concepts), [REQ-1](RESTFUL-API-GUIDE.md#4-requests) | `POST /v1/projects/scenarios` only reads, and requests are `multipart/form-data`. | A project is a file, and a file cannot go in a URL. |
| [RL-3](RESTFUL-API-GUIDE.md#11-rate-limiting-and-resource-protection) | The API has no `RateLimit` fields. | They are still an Internet-Draft. The limit is a cap on the jobs at one time, and not a rate. `Retry-After` and `limits` give the other information. |
| [OPS-3](RESTFUL-API-GUIDE.md#14-operations) | The API has no availability objective. | Refer to [Objectives](#objectives). |
| [ERR-1](RESTFUL-API-GUIDE.md#7-errors) | `408`, `414` and `431`, and a request that the web server cannot read, have no body. | The web server answers them before the API gets them, and it cannot write a body. |
| [SEC-3](RESTFUL-API-GUIDE.md#101-transport), [SEC-15](RESTFUL-API-GUIDE.md#104-input-and-resources) | The API has no HSTS and no CORS. | No browser calls this API. A proxy that ends TLS can add HSTS. |

## Changelog

The API has one version for the whole API, in its path (`/v1`), as [VER-1 to VER-3](RESTFUL-API-GUIDE.md#12-versioning-and-evolution) of the guide require. A change that breaks a client makes a new version. Examples: a member that you remove or rename, a changed status or problem `type`, or a stricter rule. A member or an operation that you add does not make a new version. CI compares `docs/openapi.yaml` with the copy in the last release, and a change that breaks a client fails the build ([oasdiff](https://github.com/oasdiff/oasdiff)).

### 1.0.0

This is the first version of the API. Version 0.11.0-alpha is the first release of `zpp` that has it.

- The operations `POST /v1/projects/compile`, `POST /v1/projects/scenarios`, `GET /v1/info` and `GET /v1/openapi`, the methods `HEAD` and `OPTIONS`, and the health probes.
- The status shows the result. `200` is for a project that compiled and where the job produced each output. `422` is for a project that the server cannot process. `500` is for a server that failed. `503` is for a server that is busy or ran out of time. Each problem is `application/problem+json`, with the id of its request and a list of each error.
- `?include=console` adds the text and the exit code of a local run to an answer or a problem.
- Optional features: zip answers, `Accept` negotiation, compression and `ETag`.
- The import of a workbook is all or nothing. A workbook with problems in its cells gives a `project-not-readable` problem with one error for each problem (up to 100), at `#/import`, and the codes `noKnownSheet`, `missingHeader`, `missingColumn`, `duplicateColumn`, `missingValue`, `duplicateId`, `unknownActivity`, `excelError`, `notAWholeNumber`, `notANumber`, `notTrueOrFalse`, `notADate`, `notAChoice` and `notAColor`.
- The time limit of a job includes the upload of the request. A client that sends its body slowly cannot hold a place of a job for longer than `jobTimeout`. A request that is not `multipart/form-data` gets `415` before the server reads its body. A request that does not arrive in time gets `Connection: close` with its `503`. The server then reads the rest of the body and drops it, for 5 seconds at most, before it closes the connection. Before, the server closed the connection at once, and a client on Linux could get "Broken pipe" and no answer.
- The import of a workbook has three limits. A workbook above one of them gives a `project-not-readable` problem with one error, at `#/import`, and the code `workbookTooLarge`, `tooManyRows` or `tooManyCells`. The time limit of a job stops the read of a workbook between two rows.
- The import of a workbook does not calculate formulas: a formula is the result that the file keeps of it. A title, or a cell in a column that the import reads, can hold a formula with no kept result. The first such cell gives an error with the code `formulaWithoutResult`, in a `project-not-readable` problem, at `#/import`. The problem also holds the errors that the import found before that cell. In a column with a title that the import does not know, such a formula is a blank cell.
- The output `simulationWorkbook`: the result of the simulation as one Excel workbook (`<name>-simulation.xlsx`). It is a new member of `outputs`, and a new kind of output in the answer.
- The operation `GET /v1/jobs/{requestId}` tells how far a job that runs has got (the iterations of its simulation). The job is the request, and its id is the trace id that the request gave in its `traceparent`. The server keeps the status only while the job runs.
- The simulation of the schedule. Its settings are the project's. A request has the option `runSimulation` and the output `simulation`. The answer has the member `simulation`, and it lists the output as six outputs (`simulationChart`, and the CSV files `simulationStatistics`, `simulationHistogram`, `simulationPaths`, `simulationActivities` and `simulationIterations`). There is a problem, `simulation-not-possible`, with the code `noResult`, and a limit, `maxSimulationIterations`.
- The simulation tells why each iteration failed. `simulation` has the members `resourceSchedulingStallIterations`, `maximumTimeValueExceededIterations`, `invalidConstraintsIterations` and `missedMaximumLatestFinishTimes`.
- The option `compileTracked` compiles each tracked scenario of the project. The answer and the problem `output-failed` then have the member `trackedScenarios`.
- The metrics `peakHeadcount`, `averageHeadcount` and `peakToAverageHeadcount`.
- The output `data`: the data of the compiled scenario as three CSV files, which the answer lists as `schedule`, `resourceSeries` and `earnedValueSeries`.
- The operation `GET /v1/schemas/project` gives the JSON Schema of the project file. It needs no API key.
- The member `warnings` of the answer and of the problems `compilation-failed` and `output-failed`: the warnings of the check of the project.
- The status `403` of a server with no API key: the request has an `Origin` header, or its `Host` is not this computer.
- The member `errors` of each item of `trackedScenarios`: why the scenario did not compile. A tracked scenario whose compilation uses more time than the limit has the code `compilationTimedOut`. The job then goes on.
- The data of the scenario chart: the member `scenarioChart` of the answer and of the problem `output-failed`. The output `scenarioChart` also makes two CSV files, which the answer lists as `scenarioChartPoints` and `scenarioChartFits`.
- The metric `projectStartDate`: the first working day on the start of the project or after it, which is day 0 of the schedule.
- The dates of a project do not depend on the time zone of the server. Each date is the day that it shows, in its own offset.
- A project can give the target of its simulation as a date: `TargetFinishDateTime` in its `SimulationSettings`. The project is done by the end of that date. The answer does not change.
- The check of a project refuses two nodes with the same `Id` (`duplicateId`), and a node that is a parent of itself (`notAllowed` at its `ParentId`). `POST /v1/projects/scenarios` does this check of the nodes too, and it then gives `422` `project-not-readable`. Before, two nodes with one `Id` gave `500`.
- The check of a project refuses a holiday rule that repeats more often than each day (`notAllowed` at its `RecurrencePattern`). The load of a plan with such a rule did not end in the time of a job.
- The import of a workbook refuses a holiday rule that repeats more often than each day (`notAllowed` at its cell).
- The import of a workbook does the checks of the dates that a project file gets (`outOfRange` at its cell). A project start must be from 1900-01-01 to 2999-12-31, and a constraint date within 100,000 days of the start. Each date of a cell must be from 0001-01-02 to 9999-12-30. Before, a workbook with the project start 9999-12-31 gave `500`. A text cell with 0001-01-01 on a server east of UTC ended the import with the text of a .NET exception, and no cell.
- A scenario and an import can have 1,000 holidays at most (`P0080`).
- An estimate of a duration above 100,000 days gets `P0080`, also when the expected duration is below that limit. Before, such a plan compiled, and the simulation took the activity as certain, with no message.
- The limit `maxConnections` of `GET /v1/info`: the connections that the server keeps open at one time. It is more than `maxJobs` and `maxQueue` together. Its default is 100, or twice `maxJobs`, plus `maxQueue`, plus 10 if that is more.
- The check of a project and the import of a workbook refuse a holiday rule that the calendar cannot read (`notAllowed`, with the cause). They refuse it in each mode of the calendar. Examples are the prefix `RRULE:`, a space before a name, and `BYMONTH=13`. Before, such a rule ended the load of a scenario with the custom calendar with an exception.
- The time limit of a job stops the calendar, and the job then gives `503 job-timeout`, also in its last step. Before, a plan with a custom calendar of 1,000 holidays `FREQ=DAILY` held a job for more than 3 minutes, past `jobTimeout`.
- A project can hide an activity, a resource or a work stream from the Gantt chart and the resource chart (`IsHiddenFromCharts`). A scenario can show the hidden parts again (`GanttChartShowHidden` and `ResourceChartShowHidden` in its `DisplaySettings`). The images of these two charts follow the switches, and each other output stays the same. When a chart does not show a part, its image has the line "Filtered: hidden parts are not shown" above the data area.
- Each encoding of a response with an `ETag` has its own strong `ETag`, and a response with status `304` has no `Content-Encoding`. Before, the three encodings of the description, of the schema and of `GET /v1/info` had one `ETag`.
