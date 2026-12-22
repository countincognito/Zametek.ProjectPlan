# Plan for PERT estimates and the schedule simulation

This document is the plan to add three-point (PERT) estimates and a Monte Carlo schedule simulation to the application. It records the decisions, the design, the phases and the results of the measurements. The work is on the branch `mc-sim` of this repository and of the repository Zametek.Maths.Graphs.

Status: phase 0 (measure and prototype) is finished. The maintainer decided the four points that it raised (refer to [Decisions of phase 0](#decisions-of-phase-0)). Phase 1 is not started. The sections about phases 1 to 4 describe what the team intends to do.

## What the work gives to a user

A user gives each activity three estimates of its duration. The estimates are optimistic (O), most likely (ML) and pessimistic (P). The application then does two things:

- It schedules the plan with the PERT expected duration of each activity. The expected duration is (O + 4 × ML + P) / 6.
- It runs a Monte Carlo simulation. Each iteration draws a random duration for each activity, schedules the plan again and records the finish time. Many iterations show how much the finish time can change.

The simulation gives these results:

- the minimum, the maximum, the mean and the standard deviation of the finish time
- the percentiles of the finish time, for example the P80
- the chance that the plan finishes by a target date
- how often each path through the plan was the critical path
- how often each activity was critical (its criticality index)
- a histogram of the finish times, with each bar split by critical path, and a cumulative curve (S-curve).

## The reference tool

The work follows a tool by C. Yamahata. The tool has a [CodePen version](https://codepen.io/Christophe-Yamahata/full/jENXKrL) and an [Observable notebook](https://observablehq.com/@christophe-yamahata/pert-monte-carlo-schedule-analysis). The CodePen version is the newer one.

The tool works in this way:

- Each activity has O, ML and P. The tool calculates the mean and the variance with the PERT formulas. The variance is ((P − O) / 6)².
- A user selects one of four distributions: beta-PERT, triangular, normal or uniform.
- Each iteration draws a duration for each activity and makes a full critical-path calculation. It records the finish time and the critical path. When two paths tie, it records "multiple critical paths".
- The tool shows a stacked histogram, a dashed line at the mean and an S-curve on a second axis. It also gives the statistics, a table of the critical paths, CSV files and SVG files.

The tool has these weaknesses, and the application must not copy them:

- It has no seed, and thus a user cannot repeat a result.
- Its normal distribution can give a negative duration.
- It has no percentiles and no chance of meeting a target date.
- It ignores resources.
- Each different path is a separate legend entry. The legend is not readable for a real plan.

### The test data from the reference tool

The sample of the tool gives numbers that this work uses as a check. The sample has 15 activities (A to O). The estimates are in the table. A `Finish` milestone follows K, N and O.

| Activity | Predecessors | O | ML | P |
| --- | --- | --- | --- | --- |
| A | Start | 2 | 4 | 6 |
| B | Start | 4 | 5 | 12 |
| C | B | 3 | 5 | 7 |
| D | A | 7 | 10 | 13 |
| E | A | 11 | 12 | 13 |
| F | B, D | 5 | 6 | 7 |
| G | C | 9 | 10 | 11 |
| H | C, F | 5 | 7 | 9 |
| I | D | 7 | 9 | 11 |
| J | E | 1 | 5 | 9 |
| K | G | 15 | 17 | 19 |
| L | H | 6 | 8 | 10 |
| M | I, J | 9 | 10 | 17 |
| N | G | 12 | 14 | 16 |
| O | L, M | 16 | 17 | 18 |

The schedule with the PERT mean durations has a finish time of 52.00. Its critical path is A > D > F > H > L > O. With the beta-PERT distribution and 10,000 iterations, the tool gave these results.

| Result | Value |
| --- | --- |
| Mean finish time | 52.39 |
| Standard deviation | 1.59 |
| Minimum and maximum | 46.82 and 59.29 |
| Critical path A > D > F > H > L > O | 70.1 % of the iterations |
| Critical path A > D > I > M > O | 24.6 % of the iterations |
| Critical path A > E > J > M > O | 5.2 % of the iterations |
| More than one critical path | 0.2 % of the iterations |

The tool draws real numbers. The application schedules whole days, and thus the results of the application are not equal to these numbers. The tests use a calculation with real numbers to check the samplers, and they use a tolerance for the scheduler that rounds.

## The decisions

The maintainer made these decisions on 2026-10-15.

- **Estimates.** The existing activity duration becomes the most likely duration (ML). Two new fields hold the optimistic (O) and the pessimistic (P) duration. O and P follow ML until a user edits them. After a direct edit, they keep their own value.
- **Rules for O and P.** The rule is 0 ≤ O ≤ ML ≤ P. If an edit of ML would put ML outside the range, the application moves the value that ML crossed to ML. A "Reset to ML" command makes O and P follow ML again. A milestone has a duration of 0.
- **The scheduled duration.** The compiler schedules the PERT expected duration, rounded to the nearest whole day, with halves up. When O = ML = P, the expected duration is ML, and thus an existing plan does not change.
- **Resources.** Each iteration schedules the resources again, with the same scheduler as a normal compile. Thus, each iteration draws whole days.
- **Where the simulation lives.** The simulation core goes into the library Zametek.Maths.Graphs, as release 3.3.0. The library returns the raw result of each iteration. The application makes the statistics, the charts and the CSV files.
- **The Rust port.** The Rust port of the library gives the same iterations for the same seed. Both ports use one specified random number generator and the same sampling algorithms. The tests allow for a difference of one unit in the last place in `Log` and `Pow` between platforms.
- **The first release.** It has the desktop panel, the outputs of `zpp` and the API of `zpp serve`. It does not have the activity-on-node box for the vertex graph.

## The design

### The estimates (phase 1)

- The file format moves to v0_6_2. The member `Duration` of an activity keeps its meaning: it is the duration that the compiler schedules, which is the expected duration. Three new members hold the estimates: `MostLikelyDuration`, `OptimisticDuration` and `PessimisticDuration`.
- Each new member is optional, and a member that is null follows the one before it. No `MostLikelyDuration` is the `Duration`. No `OptimisticDuration` or `PessimisticDuration` is the most likely duration. Thus, a model that sets only `Duration` is an activity with no uncertainty. This is true for a file of an older version, for an import, and for a model that a test builds.
- `Duration` keeps its meaning for a reason. The graph labels, the Gantt chart, the earned value chart and the resource scheduling all read it from the same model, as the scheduled duration. A different meaning in the file would change them without a message.
- A new format is necessary. An older application that reads the new file would schedule ML and not the expected duration, and the schedule would change without a message. Going down to v0.6.1 drops the estimates and keeps `Duration`, and thus the older application schedules what this one scheduled.
- The activities grid shows the columns "Most Likely", "Optimistic" and "Pessimistic", which a user can edit, and the read-only columns "Expected" and "Std Dev". The old column "Duration" is now "Most Likely". The menu of the grid has "Reset Estimates", which makes the optimistic and pessimistic durations of the selected activities follow the most likely duration again. The table that "Copy Table" gives has the same columns.
- The edit dialog for many activities has no duration, and thus it does not change.
- The Excel export has three new columns, `MostLikelyDuration`, `OptimisticDuration` and `PessimisticDuration`. A blank cell is an estimate that nobody gave. The column `Duration` of a workbook is the expected duration. When a row has a most likely duration, the import uses the estimates, and it ignores the `Duration` of that row. A row with no most likely duration uses its `Duration`, as before.
- An import from MS Project puts its duration into ML. So does an import from an Excel workbook that has no estimate columns.
- The managed activity gives the expected duration to the compiler as the `Duration` of the library activity. Thus, the compiler and the library do not change for this phase.

How a managed activity behaves, as built:

- The activity writes the most likely duration, the two estimates that the user gave, and `Duration` together, under one lock. A compilation therefore never copies a mix of two edits.
- Setting `Duration` sets the most likely duration. The Gantt chart set a duration when a user dragged the end of a bar, and so it set the most likely duration too. An activity with estimates of its own then showed the expected duration. This could differ from the length that the user dragged to. Later work changed the drag: refer to [A drag of a bar moves the three estimates](#a-drag-of-a-bar-moves-the-three-estimates).
- A value outside the rule is limited to the nearest value inside it, and the activity reports an error for that property. A milestone (a most likely duration of 0) has an optimistic and a pessimistic duration of 0.
- When the most likely duration moves past an optimistic or pessimistic duration that the user gave, that duration moves to it. A value that the user did not give follows the most likely duration.
- An activity that is made from a model takes its estimates from the model, and it works its `Duration` out from them. When a model's `Duration` and its estimates disagree, the estimates win.
- The rules are in one place, `EstimateHelper`. The activity and the later simulation use it, and thus they cannot disagree.

An optimistic duration of 0 on an activity that takes time is allowed. A draw can then round to 0 days. Phase 2 decided this: the draw stays 0 (refer to [Phase 2: the results](#phase-2-the-results)).

### The simulation core (phase 2)

- **Input.** The core takes the compiled plan: the activities, their dependencies, the resources and the three estimates of each activity. It copies this data once, and each iteration then changes only the durations.
- **Samplers.** The core has four samplers: beta-PERT, triangular, normal and uniform. The normal sampler stays in the range from O to P. Each sampler rounds its result to the nearest whole day.
- **Two betas.** The reference tool uses a beta with the PERT mean and the PERT variance. The usual modified PERT beta has its mode at ML and a shape value of 4, and its variance is larger. The two give different results (refer to [The reference sample](#the-reference-sample)). The default is the beta of the reference tool, and the core also offers the modified PERT beta.
- **Random numbers.** The core uses a generator that the library specifies. It does not use `System.Random`, because the sequence of that class exists only in .NET.
- **Seeds.** The core splits the iterations into fixed chunks. The seed of a chunk comes from the main seed and the number of the chunk. Thus, the result is the same for any number of threads.
- **Each iteration.** It sets the durations, schedules the resources and calculates the critical path. It returns the finish time, the critical activities and the path that sets the finish time. A link between two activities that share a resource is a different kind of link in the path.
- **Failures.** When the resource scheduler stalls, the core counts the iteration as failed and continues. When a user cancels, the core stops between iterations.

### The results and the desktop panel (phase 3)

- The application makes the statistics, the percentiles, the histogram bins, the path table and the criticality indexes from the raw iterations.
- When an iteration has more than one critical path, its weight is split equally among those paths. The path shares then add to 100 %.
- The panel "Schedule Simulation" has the controls (distribution, number of iterations, seed, target date, Run and Cancel) and a progress display.
- The chart is a stacked histogram with the eight most frequent paths and a group "Other". It has lines at the mean, at P50, P80 and P90, and at the compiled finish. The S-curve uses the axis on the right.
- The panel does not run inside the build cascade. It copies the compiled plan under the lock and then runs on the task pool. It marks a result as stale when the plan compiles again. Refer to [Architecture](ARCHITECTURE.md), section 7.
- The existing image export and copy work for the new chart. A new export makes the CSV files.

### The outputs of zpp and the API of zpp serve (phase 4)

- `zpp` gets options for the iteration count, the distribution, the seed and the simulation outputs. The statistics go into the metrics.
- The server needs a limit for the iteration count or for the time of a simulation. The reason is that each iteration schedules the resources again.
- A change to the API changes [openapi.yaml](openapi.yaml), [API.md](API.md) and the contract tests in the same commit.
- The parity tests compare the output of `zpp` and of the server for the simulation, byte for byte.

### The panels, the saving and the command line (phase 5)

The maintainer asked for these changes after they used the panel of phase 3. The decisions in the answers of the maintainer are part of the plan.

- **Names.** The panel "Schedule Simulation" becomes "Simulation Chart".
- **Three docks.**
  - "Simulation" sits beside "Scenarios" by default. It has the name of the scenario that the simulation uses, the settings (the iterations, the distribution, the shape value for the modified beta-PERT, the seed, "New seed each run" and the target finish), the buttons Run Simulation, Cancel Simulation and Clear Result (added in 0.11.0-rc.2), and the progress bar with the time that remains. The progress and the warning for a result that is stale are fixed at the bottom.
  - "Simulation Chart" keeps its place and its menu (Reset, Copy Image, Save As and Export CSV Files).
  - "Simulation Metrics" sits beside "Resource Metrics" by default. It has the tabs "Statistics", "Critical paths" and "Criticalities". Each tab has "Copy Table" and keeps the layout of its columns, as "Resource Metrics" does. The tab "Critical paths" shows each path as activity IDs, in the order of the path, to save space. A tooltip has the names. The CSV files and the legend of the chart keep the names.
  - A saved dock layout does not have the new docks, and thus the application uses the default layout once.
- **The panels follow the scenario.** All three panels clear and reset when a scenario loads, when a project closes and when a new project starts, as the other panels do. A run that is in progress stops.
- **The title bar.** The title did not reset when a project closes or loads. A change to the project settings was necessary. The cause is the commit `8c109e7d`, which stopped the title pipeline from clearing its trigger. A value that does not change raises no event. A new test shows the fault, and the fix comes first.
- **Saving.** The scenario file holds the settings of the simulation (the iterations, the distribution, the shape value, the seed, "New seed each run" and the target) and, when it exists, the last result. The result has the statistics, the percentiles, the histogram, the critical paths and the criticalities. The histogram makes the chart possible after a load. The file does not hold the iterations. The core owns the data, as it owns `Metrics`, and the file format v0_6_2 has the members, because v0_6_2 is not released.
  - A result that a file holds is trusted. The application does the same with the metrics of a scenario that a file holds when the compile is off.
  - A change to a setting or a new result marks the scenario as changed. A load does not.
  - The Excel export has the sheets for the settings, the statistics, the histogram, the critical paths and the criticalities. The import reads them.
- **The command line.** `--simulate` becomes `--run-simulation`, and `zpp` does not run a simulation by default. The settings come from the input file. The seed is the saved seed, also when "New seed each run" is on, and thus a run repeats. The options for the iterations, the seed, the distribution, the shape value, the target and the CSV directory go. `--simulation-directory`, `--simulation-format` and `--simulation-size` stay for the outputs. The directory has the chart and the CSV files side by side.
  - When the input file has a saved result and `--run-simulation` is not present, `zpp` prints the statistics of the saved result after the metrics, and `--simulation-directory` draws it.
  - `-o` saves the settings and the result.
- **The API.** It follows `zpp`. The options object `simulation` becomes `runSimulation`. One output, `simulation`, takes a format and a size. The answer lists the chart and the CSV files as outputs, one for each file. The answer has `simulation` for the statistics of a run or of a saved result. A file with more iterations than the limit of the server is a problem with status 422.

## The phases

The team stops after each phase for a review.

| Phase | Work | Where |
| --- | --- | --- |
| 0 | Measure the cost of one iteration. Prototype a lean path. Check the prototype against the reference tool. Decide the default iteration count. | Library and this repository |
| 1 | The estimates: the new file format, the rules, the grid and the dialog, the imports and the export. | This repository |
| 2 | The simulation core, the random number generator and the samplers, with tests, then release 3.3.0 and the Rust port. Done (published). | Library |
| 3 | The desktop panel. Done (not pushed). | This repository |
| 4 | The options of `zpp`, then the API of `zpp serve`, with the documentation. Done (not pushed). | This repository |
| 5 | The three docks, the title bar, the saving in the file and in Excel, and the new options of `zpp` and the API. Done (not pushed). | This repository |

## The risks

- **Speed.** An iteration that schedules the resources again costs as much as a compile. Phase 0 measured this cost. It is small for a plan like the sample plan and large for a plan with 500 or more activities. The panel shows progress and the time that remains, and it has a Cancel button. The server limits the number of iterations or the time of a simulation.
- **Ties.** Whole days make a tie between paths much more likely than in the reference tool. Phase 0 measured about 20 % of the iterations, against 0.2 %. A "Multiple" group of this size is not useful, and thus a tie splits the weight of the iteration among the tied paths.
- **Floating-point numbers.** The same seed gives the same result on one platform. Windows, Linux and Rust can differ in the last bit of `Log` and `Pow`. Tests that compare platforms must use a tolerance.
- **The browser version.** It has one thread. The simulation must run in small batches so that the UI does not freeze.

## Phase 0: the results

Phase 0 finished on 2026-10-15. Its work is in the library repository, on the branch `mc-sim`, in the commit `1a73f3a`. It is a spike in the test project `Zametek.Maths.Graphs.Compilers.Tests`, in the folder `Compilers/SimulationSpike`. The library itself did not change.

The tests that check results run with the other tests. The tests that measure are explicit, and a reader can run them again. The comments at the top of `SimulationSpikeTests.cs` give the command.

The measurements use two kinds of plan. One is the sample plan of this repository ([sample.zpp](assets/sample.zpp), with 46 activities and 15 resources). The others are layered plans of 100 to 1,000 activities. The machine has two cores and four logical processors. Each time is the best of three rounds after a warm-up. Repeated runs differ by up to a quarter, and thus the times show proportions and not exact values.

### The cost of an iteration

An iteration that schedules the resources again costs about as much as a compile. The lean path is a scheduling pass that keeps only the steps that change the finish time. It saves 10 to 25 %.

| Plan | Activities | Resources | A new compile | The lean path | 10,000 iterations on one thread |
| --- | --- | --- | --- | --- | --- |
| Sample plan | 46 | 15 | 1.09 ms | 0.82 ms | 8 s |
| Layered | 100 | 10 | 1.95 ms | 1.49 ms | 15 s |
| Layered | 250 | 20 | 9.04 ms | 7.64 ms | 76 s |
| Layered | 500 | 20 | 33.9 ms | 30.2 ms | 5 minutes |
| Layered | 1,000 | 20 | 118 ms | 107 ms | 18 minutes |

The cost grows about with the square of the number of activities. The priority list is 48 to 78 % of an iteration. The tick loop is 9 to 24 %, and the two copies of the graph are 2 to 15 %. The first and the second critical-path calculations are 6 % or less together. Thus, a faster iteration needs a faster priority list and a faster scheduler, and removing the checks around the compile does not help much.

The library limit is 2,000 activities. The notes of the library give about 0.4 seconds for a compile at this size, and the table suggests the same for an iteration. Thus, 10,000 iterations take more than an hour on one thread.

### The threads

The design for the threads works. Each chunk of 64 iterations has its own random number generator, and its seed comes from the main seed and the number of the chunk. A test shows that one thread and three threads give the same results.

The speed does not scale well on this machine. The table gives the iterations for each second.

| Plan | 1 thread | 2 threads | 3 threads | 4 threads |
| --- | --- | --- | --- | --- |
| Sample plan | 1,173 | 1,960 | 2,778 | 3,093 |
| Layered, 250 activities | 128 | 207 | 228 | 227 |

The machine has two physical cores. Each iteration also allocates much memory (4 to 72 MB for one compile, in the notes of the library). Thus, the table shows the limit of this machine, and a machine with more cores can scale better. A kernel that allocates less can also scale better.

### The lean path against the compile

The lean path gives the finish time and the critical activities of a compile. A test shows this for the sample plan with and without its resources, for a layered plan and for the reference sample. Each test uses one lean scheduler for all the random durations, and thus it also finds state that an iteration leaves behind. The test fails when the lean path leaves out the second critical-path calculation or the reset of the resource state. Thus, the test can detect an error.

When a plan has no resources, the compile still schedules onto synthetic resources. A tie between the finish of one activity and the start of the next can then make a chain of resource links critical. The finish time is the same, but the compile marks more activities as critical than the plain critical-path calculation does. This happened in 4 of 60 iterations of the reference sample. The shortcut for plans with no resources (stop after the first critical-path calculation) gives the same finish time and a smaller critical set.

### The reference sample

A replica of the arithmetic of the reference tool, in hundredths of a day, reproduces its published results. The table has 100,000 iterations of the replica and the whole-day version. The path shares for whole days are in the next paragraph.

| Arithmetic | Mean | Standard deviation | P80 | A > D > F > H > L > O | A > D > I > M > O | A > E > J > M > O | More than one path |
| --- | --- | --- | --- | --- | --- | --- | --- |
| The reference tool (published, 10,000 iterations) | 52.39 | 1.59 | not given | 70.1 % | 24.6 % | 5.2 % | 0.2 % |
| The replica, in hundredths | 52.38 | 1.60 | 53.7 | 70.0 % | 24.6 % | 5.3 % | 0.2 % |
| Whole days | 52.41 | 1.71 | 54 | 59.6 % | 17.5 % | about 3 % | 19.5 % |

Rounding to whole days has two effects. The standard deviation is 7 % larger, because each activity adds noise from its rounding. About 20 % of the iterations have more than one critical path, because many paths now have exactly the same length.

The two betas give different results. With the usual modified PERT beta (shape value 4), the standard deviation is 1.76 in the reference arithmetic. With the beta of the reference tool, it is 1.60. The P80 is 53.9 and 53.7. The triangular and uniform distributions are wider (standard deviations of 2.06 and 2.82).

### Scheduling the resources again, or keeping their order

The alternative to the scheduling of the resources in each iteration is to keep the resource order of the compiled plan as extra dependencies. Each iteration is then only a critical-path calculation. The table uses the same random durations for both modes.

| Plan | Mode | Mean finish | Standard deviation | P80 | P90 | One iteration |
| --- | --- | --- | --- | --- | --- | --- |
| Sample plan | Schedule again | 226.08 | 8.54 | 233 | 237 | 0.8 ms |
| Sample plan | Keep the order | 226.97 | 8.49 | 234 | 238 | 1.9 µs |
| Layered, 250 activities | Schedule again | 82.92 | 2.60 | 85 | 86 | 7.6 ms |
| Layered, 250 activities | Keep the order | 85.08 | 2.10 | 87 | 88 | 5.6 µs |

The finish times differ in 48 % of the iterations of the sample plan and in 75 % of those of the layered plan. For the sample plan, the mean differs by 0.4 % and the standard deviation by 0.6 %. For the layered plan, the resources decide the schedule. The mean differs by 2.6 % and the standard deviation by 24 %.

Keeping the order is 430 to 1,400 times faster. In both plans it gives a larger mean. The likely reason is that the kept order cannot give a resource to a different activity when a duration is shorter.

### What the results mean

- Scheduling the resources in each iteration is practical for plans like the sample plan. Ten thousand iterations take 8 seconds on one thread, or 3 seconds on four.
- It is not practical for plans with 500 or more activities. Ten thousand iterations take 5 minutes or more.
- The lean path is not enough to change this. A flat kernel for the priority list and the scheduler, on arrays and without copies of the graph, is the way to a large gain. The team did not build it in phase 0, and thus its gain is not measured.
- The mode that keeps the resource order is nearly free, and it is accurate for plans that resources do not decide.
- A tie between paths is common with whole days, and the "Multiple" group of the reference tool is too large to be useful.

### Decisions of phase 0

The maintainer made these decisions on 2026-10-15, after the results above.

1. **The default beta.** The default is the beta of the reference tool. It matches the "Expected" and "Standard deviation" columns of the grid, and it reproduces the reference tool. The core also offers the modified PERT beta (shape value 4), which has its mode at ML.
2. **The attribution of a tie.** The weight of an iteration with more than one critical path is split equally among the tied paths. The path shares add to 100 %, and the criticality index of an activity stays correct.
3. **The resource mode.** There is one mode. Each iteration schedules the resources again. The plan does not add a mode that keeps the resource order. A large plan therefore takes minutes or more. The panel shows progress and the time that remains, from the iterations that are done, and it has a Cancel button. The server limits the number of iterations or the time of a simulation. *(2026-12-02)* The maintainer decided to add a second mode that keeps the resource order of the compiled plan ([TODO](TODO.md) entry T001).
4. **A flat kernel.** Phase 2 does not build it. Phase 2 uses the lean path, which the tests hold to the compile. The team can build the kernel later if the speed is a problem.

The proposal for the number of iterations is 5,000 by default. The expected time for the sample plan is a few seconds. A limit of 1,000,000 stays, and phase 3 can change the default.

## Phase 2: the results

Phase 2 finished on 2026-10-16. All the work is in the library repository, on the branch `mc-sim`, in the commits `e5a952c` (random numbers and samplers), `c6a68c9` (the simulator), `f239d36` (whole simulations in the baseline) and `df644cb` (the Rust port, the documentation and the version 3.3.0). Nothing is published. The version is 3.3.0 in the library, and this repository reads the library source through a local file that git ignores (refer to [Reading the library source](#reading-the-library-source)). The library published version 3.3.0 later. The application now uses version 4.0.0 (refer to [The application uses version 4.0.0 of the library](#the-application-uses-version-400-of-the-library)).

### What the library has now

- **Types** (in Primitives): `DurationEstimate`, `DurationDistribution`, `SimulationSettings`, `SimulationResult<T>`, `CriticalPath<T>`, `CriticalPathStep<T>` and `CriticalPathLink`. `GraphLimits.MaximumSimulationIterations` is 1,000,000.
- **The simulator** (in Compilers): `ScheduleSimulator<T, TResourceId, TWorkStreamId>`. The constructor takes the activities, the resources, the work streams and a dictionary of estimates. It compiles the plan once, and `CompilationErrors` gives the errors. `Run` takes the settings, an optional `IProgress<int>` and a cancellation token.
- **The result is raw.** For each iteration it holds the finish time (`-1` for a failed iteration), one bit for each activity (critical or not) and the critical paths. The application makes the statistics.
- **One internal seam.** `SimulationIterationRunner` does the scheduling of one iteration. Nothing else touches the graph builder. The tests hold it to a full compile for many random durations, and a runner that leaves out the reset of the resource state, or the second critical-path calculation, fails them.
- **Same result for any thread count.** The iterations go in chunks of 64. The seed of a chunk is the output of splitmix64 that follows the main seed, a number of steps on that is the number of the chunk. A run of fewer iterations is therefore the start of a longer run with the same seed.
- **Same result in Rust, bit for bit.** The generator (xoshiro256**), the logarithm, the exponential and all the samplers are written out in C# and in Rust, and they use only operations that IEEE 754 fixes. The file `SimulationBaseline.txt` in the .NET tests holds the exact bits. It includes four whole simulations. The Rust test passed on the first run.

### Decisions in phase 2

1. **Zero-day draws.** A draw of 0 for an activity that takes time stays 0. The activity is then as short as a milestone in that iteration. A test shows that an iteration still agrees with the compile when this happens.
2. **Plans with no resources.** By default the iteration stops after the first critical-path calculation. The finish times are those of a compile. The critical activities are those of the plan alone, without the links of the synthetic resources that a compile makes up. The setting `ScheduleOntoSyntheticResources` gives the behaviour of the compile.
3. **What a critical path is.** It is a chain of critical activities in which each one starts at the moment that the one before it finishes (a tight link). The link is a dependency of the plan, or a resource link where the resource is busy with the one before. The walk takes activities and predecessors in the order of the plan, so that C# and Rust find the same paths in the same order.
4. **Milestones are not on a path.** This follows the reference tool, which names only the activities that have a duration. It also stops two chains that differ only by a milestone from counting as two paths, which would split the weight of a tied iteration with no real difference. The criticality of a milestone is still in the critical bits of the result. The maintainer confirmed this on 2026-10-16.
5. **Tied paths are capped.** An iteration records at most 32 critical paths by default (`MaximumCriticalPathsPerIteration`), and the result says when the list is not complete. The phase 3 code splits the weight of an iteration among the paths that the result gives.
6. **Folders.** The new types follow the kind folders that the library already has (`Engines`, `Compilers`, and `Entities` and `Enums` in Primitives).
7. **The modified beta.** Its mean is the PERT mean, but its variance is `(mean - O)(P - mean) / (shape + 3)`. That is larger than the PERT variance when ML is near the middle of the range, and smaller when ML is near O or P. The earlier text of this plan said "larger", which is not true in every case.

### Reading the library source

The tracked file `Directory.Build.targets` imports `Zametek.Maths.Graphs.local.targets` when the file exists. The file is in `.gitignore`. It removes the package references to `Zametek.Maths.Graphs.Primitives` and `Zametek.Maths.Graphs.Compilers`, and adds project references to the library source in the folder next to this repository. After a change to the file, run `dotnet restore Zametek.ProjectPlan.slnf`. Delete the file, and restore again, to return to the packages. A build on CI has no such file, and so it uses the packages.

The maintainer published the packages, and the two package references use version 4.1.0. Use the local file only for a change that needs a version of the library that nobody has published.

## Phase 3: the results

Phase 5 changed some of what this section says: the panel is three docks, and the settings are in the project. [Phase 5: the results](#phase-5-the-results) says how.

Phase 3 finished on 2026-10-16. All the work is in this repository, on the branch `mc-sim`, in the commits `09816b80` (the statistics and the CSV files), `3abf30bd` (the view model and the chart), `0462c5ce` (the UI component and its place in the application) and the commit that holds this section (the target date and the documents). Nothing is pushed.

### What the application has now

- **The panel.** "Schedule Simulation" is a tab next to the charts. It has the settings (iterations, distribution, the shape value of the modified beta-PERT, the seed with a box "New seed each run", the target finish, Run and Cancel), a progress bar with the time that is left, a warning when the result is stale, the chart, and three tabs: the statistics, the critical paths and the criticality of the activities.
- **The statistics.** `SimulationAnalyzer` makes them from the raw result: the mean, the standard deviation, the minimum and the maximum, the percentiles 5, 10, 25, 50, 75, 80, 90, 95 and 99 (nearest rank), the share of the iterations that finish by the target, the histogram (one bin for each day, and wider bins after 100 bins), the table of the 25 heaviest critical paths, and the criticality index of each activity.
- **The chart.** `SimulationChartBuilder` draws a stacked histogram (the eight heaviest paths and a group for the rest), the S-curve on the axis at the right, and lines at the mean, at P50, P80 and P90, at the planned finish and at the target. A legend entry has the rank of the path, which is the rank of its row in the table, and its share. It has the names of the activities only when they are short.
- **The CSV files.** One name in the save dialog gives five files: `-statistics`, `-histogram`, `-paths`, `-activities` and `-iterations`.
- **The copy of the plan.** `CoreViewModel.CaptureSimulationInput()` takes it, with the steps of the snapshot of a compilation (refer to [Architecture](ARCHITECTURE.md), section 7, rule 13).

### Decisions in phase 3

1. **Not in the cascade.** A simulation runs only when the user asks. It copies the plan, runs on the task pool, and never reads a live activity again.
2. **A stale result.** The panel marks a result as stale when the outputs of the plan have a new revision, or when they no longer match the plan. It never starts a run by itself.
3. **The seed.** The seed box always shows the seed that the last run used. With "New seed each run" on, the panel makes a new seed for each run. With it off, the panel uses the seed in the box. A user can therefore make a result again.
4. **The target.** The target is a number of days. When the dates are on display, it is a date, and the panel finds the first finish time that finishes on that date or after it.
5. **Changes for the UI thread.** A run reports its progress from the threads of the simulation, and a bound control can change only on the UI thread. Everything that a run changes for the UI goes through `IUIDispatcher.Defer`, in order.
6. **Percentiles and the deviation.** A percentile is the smallest finish time that at least that share of the iterations reach. The standard deviation divides by the number of valid iterations.

### What is not done

- The settings of the panel are not saved in the plan or in the settings of the application. They start again with the application.
- A plan that resources decide has very many critical paths that are nearly equal. The sample plan has 92 % of its weight in "Other paths" and about 1 % in each of the eight paths that the chart shows. The chart is correct but it says little. [TODO](TODO.md) has an entry for a grouping that is more useful for such plans. Later work found that a defect of the library caused most of this. Version 4.0.1 of the library corrects it: refer to [The application uses version 4.0.1 of the library](#the-application-uses-version-401-of-the-library).
- The criticality table counts each activity in each iteration, one call at a time. This takes seconds for 1,000,000 iterations of a large plan. A method of the library that counts the bits would be faster.

## Phase 4: the results

Phase 5 changed the options of `zpp` and the API that this section describes. The settings of the simulation are the project's, and `--simulate` is `--run-simulation`. [Phase 5: the results](#phase-5-the-results) says how.

Phase 4 finished on 2026-10-16. All the work is in this repository, on the branch `mc-sim`, in the commits `8257abbc` (the panel writes one CSV file at a time, tells the date of a finish, and logs its progress), `b6ac8cb8` (the simulation in the engine, the options of `zpp`, and the API of `zpp serve` with its documents and tests), `bd753a3f` (a cancel of a job reaches a simulation that has not begun) and the commit that holds this section. Nothing is pushed.

### What exists now

- **The engine.** `JobRequest.Simulation` (a `SimulationRequest`) asks for a simulation. The job resolves the same panel view model as the desktop, sets its settings, and runs it after the scenario chart. The statistics are in `JobResult.Simulation`. The chart and the five CSV files are the last six values of `JobOutput`, in this order: `SimulationChart`, `SimulationStatistics`, `SimulationHistogram`, `SimulationPaths`, `SimulationActivities`, `SimulationIterations`. The job token cancels a simulation between two chunks of its iterations.
- **The options of `zpp`.** `--simulate` runs the simulation. The options `--simulation-iterations`, `--simulation-seed`, `--simulation-distribution`, `--simulation-shape` and `--simulation-target` set it, and `--simulation-chart-directory`, `--simulation-chart-format`, `--simulation-chart-size` and `--simulation-csv-directory` write its outputs. Each of them needs `--simulate` (exit code 2 without it). [COMMAND-LINE](COMMAND-LINE.md#simulate-the-schedule) has the table.
- **The metrics.** After the metrics, `zpp` prints a row "Schedule Simulation" and then the statistics as the panel shows them (the seed, the distribution, the mean, the standard deviation, the earliest and latest finish, the percentiles, the chance of the target). With `--metrics-format json`, a `Simulation` object follows the metrics, with raw values. Without `--simulate`, the output is what it was. The statistics are a table of their own now (refer to [The statistics are a table of their own](#the-statistics-are-a-table-of-their-own)).
- **The API.** The option `simulation`, six outputs (`simulationChart` and the five CSV files), the member `simulation` of an answer (and of the problem `output-failed`), the code `notAllowedWithoutSimulation`, and the limit `maxSimulationIterations`. The server option is `--max-simulation-iterations`. [openapi.yaml](openapi.yaml), [API.md](API.md) and the contract tests changed in the same commit.
- **The parity.** The tests run `zpp`, the server and `zpp --server` on the same plans and options, with the sample plan (it has resources) and a plan with estimates (`estimated.zpp`). They compare the exit code, the text and each file, byte for byte.

### Decisions in phase 4

1. **One simulator.** A job does not have a simulator of its own. It drives the panel view model, and thus the panel, `zpp` and the server make the same numbers in the same way.
2. **A fixed seed.** The seed is 1 when nothing gives it. The panel draws a new seed for each run, but `zpp` and the API repeat, as everything else of `zpp` does. A user who wants another sample gives another seed. The seed of the last run of the panel makes that result again.
3. **The seed is text in JSON.** The seed can be any whole number up to 18446744073709551615, and the guide says that an integer that can be larger than 2^53 - 1 must be a string ([REP-7](RESTFUL-API-GUIDE.md#3-representations)). The API reads and writes it as text, and so does the JSON of `zpp`. The client always sends the seed, because a seed of 0 is not the default and the client leaves out what is default.
4. **The statistics are beside the metrics.** In the API, `simulation` is a member of the answer and not of `metrics`: the metrics are the metrics of the compiled plan, and a simulation has settings of its own. In the output of `zpp`, the statistics follow the metrics. This leaves the contract of `metrics` and the JSON of the first release as they were.
5. **A strict rule for the options.** `zpp` refuses each option of the simulation that has no `--simulate`, and the API refuses each output of the simulation that has no `simulation`. A silent ignore would hide a typing error. The shape value is valid only with the modified beta-PERT distribution.
6. **One output for each file in the API, and one directory in `zpp`.** The API is exact: a request asks for the files that it wants. `zpp` writes the five files with one option, as the panel does with one name.
7. **The limits.** The server limits the iterations (`MaxSimulationIterations`, 100000 by default, at most 1000000). The time of a job (`JobTimeoutSeconds`) limits a simulation of a large plan, and the simulation stops between two chunks of its iterations. A request with no iterations on a server whose limit is lower than 5000 gets the limit.
8. **Progress is in the log.** A run of `zpp` or of a server has no progress bar. The panel view model writes the settings, the progress (about every two seconds) and the time to the log, at the information level. `--verbose` shows these lines.
9. **The header row.** The table of the metrics wraps a cell of more than about 40 characters. A name with a prefix on each row made the longest row wrap, and thus the table has one row, "Schedule Simulation", before the statistics. The statistics are a table of their own now, and this row is gone (refer to [The statistics are a table of their own](#the-statistics-are-a-table-of-their-own)).
10. **The target is in days.** `--simulation-target` and `targetFinishDays` are whole days from the start of the project. The panel also takes a date. Since 0.11.0-beta.2, the settings of a project can also give the target as a date (`TargetFinishDateTime`). The project is done by the end of that date.
11. **A cancel is never lost.** The first version of the engine registered `CancelSimulation()` with the token of the job. That call does nothing when the run has not yet made its own token, and so a cancel in that window (the time limit of a job, for example) let the simulation run to its end. The run now takes the token of the job and links it to its own (`RunSimulationAsync(CancellationToken)`). The hook found this: a test of the time limit failed one time in three. Its other cause was a bound of 30 seconds on the answer, which the test projects of a build, running side by side, can exceed. The test now asks for the problem `job-timeout` and no more, and a test of the engine, with no clock, says that the run stops.

### What is not done

- A target as a date for `zpp` and the API.
- `zpp` cannot write only some of the CSV files. The API can.
- A client of `zpp --server` sees no progress while the server simulates. The log of the server has it.
- One job uses all the processors for its iterations. A server that runs many simulations at one time asks the pool for more threads than it has processors. The result does not change, but the jobs slow each other. The limit of iterations and the job time bound the cost.
- The cancel of `zpp` (Ctrl+C) kills the process and does not cancel the job.

The last three items are done. [Work after phase 5](#work-after-phase-5) says how: the progress of a job that the client can ask about, a share of the processors for each simulation, and Ctrl+C that stops a run.

## Phase 5: the results

Phase 5 finished on 2026-10-16. All the work is in this repository, on the branch `mc-sim`. It has six steps, and each step is a commit: `255c545c` (the title bar), `b6bab7a7` (the settings and the result in the scenario and in the file), `40a9aff2` (the three docks), `6d848a1b` (Excel), `4e98d8fe` (`zpp` and `zpp serve`) and the commit that holds this section. Nothing is pushed.

### What exists now

- **Three docks.** "Simulation" sits beside "Scenarios". It has the name of the scenario, the settings, and the buttons Run Simulation, Cancel Simulation and Clear Result. Clear Result asks first, and then it removes the result from the scenario and keeps the settings. It is for a result that no run can replace, such as the result of a scenario with no activities. Fixed at the bottom, it has the progress, the status and the warning for a result that is out of date. "Simulation Chart" has the chart and its menu. "Simulation Metrics" sits beside "Resource Metrics". It has the tabs Statistics, Critical paths and Criticalities, and each tab has "Copy Table" and keeps the layout of its columns. The tab "Critical paths" shows the activity IDs of a path, and its tooltip has the names. One view model, `SimulationChartManagerViewModel`, has the simulation. The other two docks are thin view models that hold it.
- **The panels follow the scenario.** All three clear when a scenario loads, when a project closes and when a project begins. A run that is in progress stops, and its result is thrown away.
- **The title bar.** It follows a project that closes or a scenario that loads with no edit. This was a fault that `8c109e7d` caused, and it is on the branch `mc-sim` only.
- **The scenario holds the simulation.** The core owns the settings (`SimulationSettings`) and the last result (`SimulationSummary`), as it owns the metrics. The project file (v0.6.2, which is not released) holds both. It holds the statistics, the percentiles, the histogram, the critical paths and the criticalities. It does not hold the iterations. A change of a setting, or a new result, marks the scenario as modified. A load does not. A result that a file holds is trusted, as the metrics of a file are.
- **Excel.** The export has the sheets "Simulation Settings", "Simulation Statistics", "Simulation Percentiles", "Simulation Histogram", "Simulation Paths" and "Simulation Criticalities", and the import reads them. A scenario with the default settings and no result has none of them.
- **`zpp` and the API.** `--run-simulation` (`runSimulation`) runs the simulation with the settings and the saved seed of the project. A project that holds a result gives it without a run. `--simulation-directory`, `--simulation-format` and `--simulation-size` (the output `simulation`) write the chart and the CSV files side by side. The new problem `simulation-not-possible` is for a simulation that the project cannot give. [COMMAND-LINE](COMMAND-LINE.md#simulate-the-schedule) and [API](API.md) have the details.

### Decisions in phase 5

1. **The core owns it.** The settings and the result belong to the scenario, and not to the panel. A job, the panel and a file then agree.
2. **A result that a file holds is trusted.** The panel does not say that it is out of date. The metrics of a scenario that a file holds, with the compile off, are the same.
3. **A saved seed.** A run of a job uses the saved seed, also when the project draws a new seed each time. It leaves the settings as they are. A run of the panel draws a seed and saves it.
4. **The seed in Excel is text.** A cell keeps a number to 15 digits only, as Excel does, and a seed has up to 20 digits.
5. **One column for each group of paths, and numbers as numbers.** The histogram has a column for the weight of each group of paths, and not a list in one cell. The import reads a number from its cell. It does not read the text of the cell with the culture of the computer.
6. **The settings come from the project.** The options for the iterations, the seed, the distribution, the shape value and the target are gone from `zpp` and from the API. Otherwise, each setting has two places.
7. **A limit is on a run.** A server refuses a run of a project that has more iterations than its limit (`validation-failed`). It gives a result that the project holds without a limit, as that costs nothing.
8. **A kind of problem of its own.** A simulation that cannot be done is `simulation-not-possible`, and not `validation-failed`. The client then ends as the local run does (exit code 1). The refusal for the limit has no local analogue, and thus it stays a refusal (exit code 5).
9. **The run goes first.** The simulation runs before the project and the workbook are written, so that they hold its result. Its chart and its files come last in the outputs, as before.
10. **A failure keeps no old result.** A run that fails does not give the result that the project had before it.
11. **A seam for a job.** The job has `SimulationSettings` in the place of the settings of the project. The warm-up of the server and the tests use it. The job also has `MaximumSimulationIterations` for the limit of a server.

### Lessons

- A property chain in ReactiveUI (`WhenAnyValue`) drops a value that did not change. This caused the fault of the title bar, and a counter fixed it.
- Two pipelines that present the same value race. The first version of the pipeline for a result that a file held took it as shown when the pipeline for the display settings had shown it. Then the result looked out of date. A test found it. The pipeline now asks whether the panel made the result.
- A contract that three documents and the code share needs one commit. The tests of the contract failed whenever one of them was behind.
- The state of a command is an event on the thread that changed it. A project closes on the task pool, and it cleared the result there. The menu item "Export CSV Files" of the chart was open, and it threw an exception about the thread. The Run and Cancel buttons had the same fault. `ForTheUiThread` in the panel now hands the state of each command to the dispatcher. Two tests failed before the fix and pass after it.

### Changes after the first look

The maintainer looked at the docks in the application and asked for changes. They are in the commits that follow phase 5.

- **Names.** `ScheduleSimulation*` is now `SimulationChart*`. This is true for the view, the view model, the interface and the tests. Each dock has a folder of its own: `SimulationChartManagement`, `SimulationManagement` and `SimulationMetricManagement`.
  The dock "Simulation" first had the names `SimulationControl*`. They are now `SimulationManagement`, `SimulationManagerViewModel`, `ISimulationManagerViewModel` and `SimulationManagerView`, as the names of the other docks have no "Control".
- **Tab order.** In the default layout, the tab "Simulation Chart" is now before the tab "Scenario Chart". A layout that a person saved keeps its own order until the person resets the layout.
- **Inputs.** The iterations, the seed and the target finish use the numeric controls of the Activity Manager. The iterations and the target use `NumericIntUpDown`. The seed uses `NumericULongUpDown`, because the seed has 64 bits and an `int` cannot hold it. A limit of the library (`GraphLimits`) is the maximum of the iterations and of the target.
- **Colours.** An input that a person can change has the background of an editable cell, as in the Activity Manager. The seed has it only when "New seed each run" is off. When that box is on, the seed is read-only and has no background.
- **The empty chart.** A chart with no result had the light theme at the start and after a reset. This was so also when the theme was dark. The chart that has no result now has the theme of the application, as the other charts do.

### What is not done

- Nobody has looked at the three docks in the running application. A headless render of each view looks right. A person must look at them with the real theme, and at the layout of the docks.
- A project does not hold the iterations of a run. The file of the iterations needs a run.
- A job cannot make only some of the CSV files of a simulation. At the end of phase 4, the API had an output for each file. Phase 5 replaced them with the one output `simulation`, which makes the chart and all the files. [TODO](TODO.md) has an entry.

## Work after phase 5

The maintainer chose these items from the list of the known gaps on 2026-10-18. Each item is a commit of its own.

### The result keeps how the run was set up

A result that a project held did not say which seed, distribution and shape value made it. The statistics that `zpp` and the API gave for it came from the settings of the project. A person can change the settings after a run and save the project. Then the statistics named a seed that did not make the numbers next to it.

- **Where.** `SimulationSummaryModel` has `Seed`, `Distribution` and `ModifiedBetaShape`. `SimulationAnalyzer.Analyze` takes the settings of the run and copies the three values. The project file (v0.6.2) holds them, in the same record as the statistics.
- **The shape value is null when the distribution has none.** The settings always have a shape value, but only the modified beta-PERT distribution uses it. The result has the value only for that distribution.
- **Excel.** The sheet "Simulation Statistics" has the columns `Seed` (as text, as in the sheet of the settings), `Distribution` and `ModifiedBetaShape` after `FailedIterationCount`. A workbook from before these columns has the settings of the scenario in their place. The import finds a column by its title, and so the other columns do not move.
- **CSV.** The statistics file has the rows `Seed`, `Distribution` and, for the modified beta-PERT, `ModifiedBetaShape`, after the counts of the iterations. They are there also when every iteration failed.
- **The statistics of the panel.** The panel shows the seed, the distribution and the shape value first, with the values of the result. `zpp` and the server print the same lines, because they print the statistics of the panel. The line for the shape value is new, and it shows only for the modified beta-PERT.
- **The job.** `JobSimulationMetrics` takes the values from the result. Thus a job that loads a project, gives other settings and does not run reports the seed that made the result.
- **The golden files.** The workbook `sample-simulation.xlsx` and its snapshot have the new columns. The other two workbooks did not change, and they are still the files that an older release wrote.

### One Excel workbook for the files of a simulation

A person who wants the files of a simulation had to keep and send five CSV files. The Excel export of the scenario already wrote six sheets of the result, and the TODO list had an entry to explore one workbook for the simulation.

- **The decisions.** The workbook is an output of its own, `simulationWorkbook` (the option `--simulation-workbook-directory` of `zpp`, and the file `<name>-simulation.xlsx`). It is independent of `simulation`: a request can ask for the chart with the CSV files, for the workbook, or for both. The workbook does not replace the CSV files, because a script that reads them must still work. The desktop has a new item in the menu of the chart, "Export Workbook...".
- **The sheets.** The workbook has the sheets that the Excel export of a scenario writes for the simulation ("Simulation Settings", "Simulation Statistics", "Simulation Percentiles", "Simulation Histogram", "Simulation Paths" and "Simulation Criticalities"), written by the same code (`XlsxSimulationSheets`), and so the two cannot differ. A test compares them. A run also has the sheet "Simulation Iterations" (the number, the finish time, and the critical paths of each iteration, as in the CSV file). A project does not hold the iterations, and so the workbook of a result that a project held has six sheets. The import of a scenario does not read the sheet of the iterations, and it is not in the workbook of a scenario.
- **The limits of Excel.** A sheet has 1,048,576 rows, and a run has at most 1,000,000 iterations. They fit, with the row of the titles. The code refuses a result that does not fit, if the maximum of the iterations ever grows. A cell holds 32,767 characters. The critical paths of an iteration, and the labels of the paths in "Simulation Paths", can have more for a very large plan. The text is then cut and ends with an ellipsis. The Excel export of a scenario failed with an exception for such a label before this change.
- **The cost.** The measurement used a build for debugging on four processors, a workbook made in memory (as every workbook of the application is), and paths of about 30 steps:

| Iterations | Activities | Paths | Time, in seconds | Size of the file, in MB | Peak memory of the process, in MB |
| --- | --- | --- | --- | --- | --- |
| 5,000 | 50 | 300 | 0.5 | 0.1 | 109 |
| 100,000 | 50 | 300 | 1.5 | 1.8 | 210 |
| 100,000 | 2,000 | 5,000 | 0.8 | 2.2 | 231 |
| 1,000,000 | 50 | 300 | 8.2 | 17.5 | 1,004 |
| 1,000,000 | 2,000 | 5,000 | 8.7 | 18.7 | 1,148 |

- **What the measurement says.** The cost grows with the iterations, and not with the size of the plan. A run of 100,000 iterations (the default maximum of a server) needs about 110 MB more than the process had, and a run of a million needs about 900 MB more and about 9 seconds. The time stays far below the time limit of a job (120 seconds). A server that raises `MaxSimulationIterations` to a million and runs many jobs at one time needs memory for each: the operator can keep the maximum low, or ask for the CSV files, which are written in a stream.
- **Where.** `SimulationWorkbook.Write` makes the workbook. `ISimulationChartManagerViewModel.WriteSimulationWorkbookAsync` and the command `ExportWorkbookCommand` give it to the desktop and to a job. `JobRequest.SimulationWorkbook` and `JobOutput.SimulationWorkbook` give it to the engine. The warm-up of the server makes it too.

### Ctrl+C stops a run of zpp

At the end of phase 4, Ctrl+C killed `zpp`, and the job did not know. The engine could already stop a simulation between two chunks of its iterations, but `zpp` gave the job no token.

- **Two presses.** The first Ctrl+C (or `SIGTERM`) cancels the token of the run, and `zpp` says so. The second press is not handled, and the system ends the process at once. A person who does not want to wait for a step has a way out.
- **Where.** `InterruptHandler` registers `SIGINT` and `SIGTERM` with `PosixSignalRegistration`, which works on Windows and on Linux. `Program.MainAsync` takes a `CancellationToken` and links it to the handler, so that a test can cancel without a signal. The token goes to `JobRunner.RunAsync`, to `ListScenariosAsync` and to `JobClient.RunAsync`. `zpp serve` does not use the handler, because the host has its own for the server.
- **Exit code 130.** It is the code that a shell gives to a program that `SIGINT` ended (128 + 2), and so a script reads it as it reads the stop of any other program. Code 4 is for a compilation that ran out of time, and it says nothing about a person who stopped the run.
- **Nothing half-way.** The job stops between steps, and it writes one output at a time. The project and the workbook come after the simulation, and so a run that was stopped in the simulation does not write them. The files that came before the stop stay.
- **With `--server`.** The stop cancels the request. The server already cancels its job when the connection closes (`RequestAborted`), and it stops the simulation between two chunks.
- **How it was checked.** The tests cancel the token in a simulation of a million iterations (three seconds, then the run ends at once), and in the wait for a busy server. A run on Linux sent real `SIGINT` and `SIGTERM` signals to a `zpp` process that ran a simulation.

### A simulation of a job takes a share of the processors

A simulation asks the thread pool for as many threads as the machine has processors. A server that runs `MaxJobs` jobs at one time, and that has the default (`MaxJobs` is the number of processors), asked for the processors times the number of the jobs that simulate. The result does not depend on the number of threads.

- **The rule.** `SimulationProcessorShare` counts the simulations that run. A simulation that begins takes the processors divided by that count, itself among them, and at least one. The first takes all the processors. A later one takes less than the one before it, and so the threads that all the simulations ask for add up to less than the processors times the number of simulations. The share is the one that the simulation had when it began, and it does not change while the simulation runs. A static share (the processors divided by `MaxJobs`) would give each job one thread by default, and a server with one user would then be as slow as one thread. The count gives that user all the processors.
- **Where.** `JobRunner` holds the share. It sets `ISimulationChartManagerViewModel.MaxDegreeOfParallelism`, a property of the panel that is not a setting of the scenario, because it depends on the machine and not on the plan. `JobRequest.MaximumSimulationThreads` replaces the share (-1 is all the processors, and the value 0 and the values below -1 are an invalid setting). `zpp` and the API do not set it.
- **No setting for the operator.** A server option for the share was not added. The automatic rule needs none, and an option can be added later without a change of what exists.
- **The measurement.** Four processors, the sample plan, 4000 iterations for each job, all the jobs begin together, the median of three runs. "All" is what happened before (every job asks for all the processors), and "share" is the rule above.

| Jobs | Mode | Time to finish all, in seconds | Slowest job, in seconds | Processor time, in seconds |
| --- | --- | --- | --- | --- |
| 1 | all | 1.72 | 1.72 | 3.7 |
| 1 | share | 1.29 | 1.29 | 3.5 |
| 2 | all | 2.83 | 2.83 | 7.9 |
| 2 | share | 2.82 | 2.81 | 7.1 |
| 4 | all | 5.80 | 5.80 | 15.9 |
| 4 | share | 6.07 | 6.06 | 15.0 |
| 8 | all | 13.42 | 13.39 | 36.8 |
| 8 | share | 12.28 | 12.25 | 32.6 |

- **What the measurement says.** It shows no gain and no loss. The two lines for one job are the same run (all four processors), and they differ by 25 %. Thus the noise of the measurement is larger than the difference in the other lines, which is between 5 % more and 8 % less in time. The processor time is lower with the share in each line (4 to 11 %), and the noise is large there also. A machine with more processors, and a server with more jobs at one time, can show more. Nobody measured them.
- **Why it stays.** The share costs nothing for a single job, and it bounds the threads that a busy server asks for. It did not make anything slower in the measurement.

### A client of the server sees the progress of a simulation

A simulation of a large plan can take minutes. The server wrote the progress to its log, and a client of `zpp --server` waited with no sign. The API had no operation for a job that is in progress. The TODO list gave two choices: a response that streams, or a job that the client can ask about. Both change the API.

- **The choice.** A job that the client can ask about. The guide has a rule for this (ASY-2: a status resource that reports a state and can report progress). A stream would have to report an error after it has sent the status `200`, and then the status no longer says the outcome. A status resource keeps the API as it was for every client that does not ask.
- **What the API got.** `GET /v1/jobs/{requestId}` answers with the state of the job (`running`), when it began, how long it has run, and the progress of the simulation (`done` and `total` iterations, or `null`). It sends `Retry-After: 2`. It does not use one of the places among the jobs, and so it answers when all the jobs run. [API](API.md#ask-how-far-a-job-has-got) and [openapi.yaml](openapi.yaml) have it.
- **The id of a job is the id of its request.** The request already has a trace id, and `zpp` already sends one in a `traceparent` (the same one for each try of a busy server). A client that knows this id can ask. No second id, and no new header, was necessary. A request without a `traceparent` has an id that the server chooses, and its caller does not know it before the answer comes. Two requests in one trace share an id, and the first one has it while it runs.
- **The server stays stateless.** `RunningJobs` holds a job from the moment it has a place until it ends, and it holds a count of iterations and two times. The size of the list is bounded by the places among the jobs. After the job ends, the answer to its request is the only word of it. This is why the deviation from ASY-1 stays: the server does not keep results to continue a job as a `202`.
- **Where.** `JobRequest.Progress` (an `IProgress<JobProgress>`) tells the engine where to report. The panel takes an `IProgress<int>` in `RunSimulationWithSavedSeedAsync`, and it reports as often as it updates its own progress bar (about ten times a second). An observer that throws does not stop the simulation. `ProjectEndpoints` registers each compile in `RunningJobs` under the trace id of the request.
- **The client.** `zpp --server -v` asks after two seconds and then as often as `Retry-After` says, and it writes `Simulation on <server>: <done> of <total> iterations (<percent>)` to its log. It asks only when its log would show the answer, and a question that fails (a server that does not have the operation, say) never fails the run.
- **What is not done.** The status is for the simulation only; the other steps of a job do not report. A client sees nothing of a job that waits for a place. The estimate of the time that is left is not in the answer, and the client does not make one.

### The application uses version 4.0.0 of the library

Version 4.0.0 of the library changes two parts of the API that the application uses. A builder takes an id generator factory in place of an id generator. `ScheduleSimulator` takes a factory object in place of the function that made its builders. The application moved from version 3.3.0 to version 4.0.0 on 2026-10-24. The section "Breaking changes" in the README of the library describes the changes in the library.

- **The packages.** `Zametek.Common.ProjectPlan` names `Zametek.Maths.Graphs.Primitives` 4.0.0, and `Zametek.ViewModel.ProjectPlan` names `Zametek.Maths.Graphs.Compilers` 4.0.0. The local file of [Reading the library source](#reading-the-library-source) is not necessary, because the maintainer published the packages.
- **The builders.** `VertexGraphBuilder` and `ArrowGraphBuilder` take `IIdGeneratorFactory<int>` in place of `IIdGenerator<int>`. Their methods `CreateDependentActivityVertexGraphBuilder` and `CreateDependentActivityArrowGraphBuilder` give `PreviousIdGeneratorFactory<int>`, and so the ids that a builder makes still count down from -1. The library now starts the generator of a builder that loads a graph under the lowest id of that graph. The three computations of that id in the two builders are gone.
- **The factory of the application.** `VertexGraphFactory` (in `GraphCompilers`) implements `IVertexGraphFactory<int, int, int, IDependentActivity>`. `CreateBuilder` gives a new builder of the application, and `CreateCompiler` gives a new `VertexGraphCompiler`. `SimulationChartManagerViewModel` gives a `VertexGraphFactory` to the simulator, where version 3.3.0 took the method `VertexGraphBuilder.CreateDependentActivityVertexGraphBuilder`. The simulator asks for one builder for each thread, and for one compiler for its first check of the plan. Thus a simulation schedules with the engines that a compile uses.
- **One change in the numbers.** The clone of an arrow builder whose graph has no dummy activity now numbers its new dummy activities from -1. The old code started under the lowest id of the graph. That id is the id of an activity, and so the first new id was 0 or higher. No test depended on this.
- **How it was checked.** The checks of the commit hook and a build for release passed. Twelve new tests cover the factory and the two builders (`VertexGraphFactoryTests`, `VertexGraphBuilderTests` and `ArrowGraphBuilderTests`). The team planted nine faults, one at a time, and the tests found all of them. The faults were a shared builder, a compiler of the library, five builders that count up, and two clones that the library makes.

### The statistics are a table of their own

`zpp` printed the statistics of a simulation as more rows of the table of the metrics. A row "Simulation Metrics" with no value said that the rows after it were statistics. The two parts had one width, and so the long rows of the statistics made the table of the metrics wider.

The table library also breaks a cell of more than 40 characters onto more lines. Markdown reads a line that continues a cell as a row of its own. In a plan that shows dates, the chance of the target (51 characters) became two rows. The second row held the end of the name and had no value.

- **The change.** `zpp` prints two tables, in one block of text with a blank line between them. The first is the table of the metrics, and it is the same as for a run with no simulation. The second has the headings "Simulation Metrics" and "Values", and one row for each statistic of the panel. `--metrics-format markdown` and `--metrics-format table` both do this.
- **No limit on the width of a cell.** The library breaks a cell at 40 characters by default. Both tables set this width to the largest number, and so no cell breaks. A statistic stays in one row, and so does a metric. Only a value of more than 40 characters changes the table of the metrics.
- **What did not change.** With `--metrics-format json`, the statistics are still the object `Simulation` after the metrics. The API did not change. `metrics` and `simulation` were separate members already, and only the text of the console (`standardOutput` and the transcript) is new. A client of `zpp --server` plays back that text.
- **One block.** The two tables are one `display` block of the console, and so the transcript of a job has one entry for the result, as before. Two blocks put two blank lines between the tables and add a second entry to the transcript.
- **Where.** `JobConsoleHelper.BuildSimulationTable` builds the second table. `BuildMetricsTable` does not take the simulation any more.
- **The checks.** The checks of the commit hook passed with 3,339 tests. Six of the new tests failed on the code from before the change. The old and the new `zpp` ran on 30 plans: 205 runs of each, in the three formats, with and without `--run-simulation`. The simulation did not run on the largest plan, and it ran on the next one in Markdown only. The 158 runs in which the text must not change are byte for byte the same. They are the runs without a simulation, the runs in JSON, and 20 runs of a plan that did not compile. In the other 47 runs, the first table has the old rows before the row "Simulation Metrics". The second table has the old rows after it, with each broken row joined again. The team planted 23 faults, one at a time, and the tests found 22 of them. The fault that they did not find changes the alignment of numbers, which has no effect because the cells are text.

### The application uses version 4.0.1 of the library

Version 4.0.1 of the library corrects the critical paths of a simulation. The API does not change. The application moved from version 4.0.0 to version 4.0.1 on 2026-11-05.

- **The defect.** Sometimes one resource does two activities in turn, and the plan also ties them through a milestone. Version 4.0.0 then gave two critical paths with the same activities: one with a resource link, and one with a dependency. `SimulationAnalyzer` splits the weight of an iteration among its paths, and so it split the weight of one chain between the two. Each such step doubled the paths. Four steps of the main chain of the sample plan are like this. Thus, one chain of activities was 16 paths, and the eight paths of the chart were all one chain.
- **The effect.** The finish times and the criticality of the activities do not change. The paths change. The numbers here are for 3,000 iterations of the sample plan. The plan has the estimates of the tests: O is 0.75 times and P is 1.6 times the duration. The number of paths goes from 1,832 to 475. "Other paths" goes from 92 % to about 54 %. The six heaviest paths have 7 % to 8 % each. They are the chains through each of the three managers to each of the two last activities.
- **The packages.** `Zametek.Common.ProjectPlan` names `Zametek.Maths.Graphs.Primitives` 4.0.1, and `Zametek.ViewModel.ProjectPlan` names `Zametek.Maths.Graphs.Compilers` 4.0.1.
- **How it was checked.** The new test `RunSimulationAsync_Given_TheSamplePlan_Then_NoTwoPathsOfTheTableHaveTheSameActivities` runs the sample plan with estimates. It finds that no two rows of the table of the paths have the same activities. With version 4.0.0, the 25 rows were four chains only, and the test failed. With version 4.0.1, it passes. The checks of the commit hook passed with 3,658 tests.

### A drag of a bar moves the three estimates

A user drags the end of a bar on the Gantt chart to change the duration of an activity. The drag set the most likely duration (ML). An activity with estimates of its own then showed the expected duration, (O + 4 ML + P) / 6. This was not the length that the user dragged to. The maintainer chose a new rule on 2026-11-06.

- **The rule.** The drag moves the optimistic duration (O), ML and the pessimistic duration (P) by the same number of days. Thus, the expected duration moves by that number of days too, and the bar ends where the user lets go. The spread of the estimates does not change. An O or a P that follows ML moves with ML.
- **The limit.** The estimates stop where O reaches 0, or where ML reaches 1. A drag to a shorter length gives the shortest bar that the estimates allow, and the tooltip of the drag shows that length. A drag cannot make an activity with an O of 0 shorter. To make it shorter, change its estimates in the grid of the activities. An activity with no estimates of its own behaves as before: the drag sets ML, and the bar has 1 day at the least.
- **Why not the other choices.** A drag that keeps ML and moves only O and P moves the expected duration by a third of the drag. A drag that makes O and P follow ML again loses the estimates that the user gave.
- **Where.** `EstimateHelper.MoveForDuration` and `EstimateHelper.ShortestDurationOfADrag` hold the rule. `CoreViewModel.SetActivityDuration` calls `IManagedActivityViewModel.MoveEstimatesForDuration`. Each bar of the chart (`AnnotatedBar`) gives its shortest duration and the point where it ends then, and the drag stops there. A caller that sets `Duration` still sets ML, but the drag does not set it.
- **How it was checked.** Two of the new tests failed on the code from before. There, a drag to 13 days gave 12 days, and a drag to 2 days gave 4 days. A test of the rule goes through 13,728 cases. They are all the estimates with an ML up to 12 days, and durations from -2 to 30 days. The test finds the spread kept, the rule kept, and the duration that the drag asked for, or the shortest. A test of the chart finds where the shortest bar ends, in days and in dates.

### The server keeps threads for its requests

A test of `zpp serve` timed out two times in the commit hook. A request for the status of a job got no answer within one minute, while a simulation ran. [TODO](TODO.md) had an entry to measure this.

- **The measurement.** The machine had four processors and no other load. The server ran from a Debug build. The job was a simulation of 1,000,000 iterations of `website-refresh.zpp`, on four threads. A client asked for the status of the job about four times a second for 150 seconds. Each 15 seconds, eight requests went at the same time.

| Server | Requests | Median | 99th percentile | Longest | Longest of eight at once |
| --- | --- | --- | --- | --- | --- |
| No job | 40 | 1.6 ms | 55 ms | 55 ms | - |
| A simulation, before | 72 | 4.7 ms | 18.9 s | 18.9 s | 10.6 s |
| A simulation, at least 12 threads in the pool (a test only) | 162 | 4.0 ms | 35 ms | 40 ms | 53 ms |
| A simulation, after | 217 | 3.3 ms | 8.4 ms | 21 ms | 28 ms |

- **The cause.** The server took less than 21 ms for each request. The time went before the server started on the request, because the request waited for a thread of the thread pool. The simulator of the library runs its iterations in `Parallel.For`, on the thread pool. The loop gives its next part to the thread that has just finished one. Thus, it keeps each thread that it takes until its end. The pool does not see that it has no free thread, and it adds a thread only now and then.
- **The change.** `zpp serve` raises the minimum of the thread pool when it starts. The pool then starts threads at once, up to the minimum, and a request does not wait. The minimum is a thread for each processor, plus the most threads that the simulations of all the jobs can take (`SimulationProcessorShare.MostThreads`). With four processors and four jobs, this is 4 + (4 + 2 + 1 + 1) = 12. The minimum only goes up.
- **Why not threads of its own.** A scheduler with threads of its own would keep the loop away from the pool, also in the desktop application. But `Parallel.For` does not use the scheduler of the task that calls it, and the library sets no scheduler. [TODO](TODO.md) has an entry for this.
- **How it was checked.** The new test of the server failed on the code from before: the minimum was 4, and the test wanted 11 for three jobs. A test of the share begins and ends simulations 10,000 times in a random order. Their threads never added up to more than `MostThreads`. The runs above do not measure the speed of the simulation, because the client asked more often when the answers came at once.

### The application uses version 4.1.0 of the library

Version 4.1.0 of the library corrects two crashes of the compile and an error of the simulation. It only adds to the API. The application moved from version 4.0.1 to version 4.1.0 on 2026-11-11. The tests of the zpp skill found the three problems.

- **The crashes.** A milestone in a phase after the last activity of the phase that takes time crashed the compile. A maximum LFT that a milestone cannot meet crashed it too, and `zpp` exited with code 1. The first plan now compiles, and the phase of the indirect resource runs to the milestone. The second plan gives `C0010`, and `zpp` exits with code 3.
- **The simulation.** An iteration that cannot meet a maximum LFT gave the maximum as its finish time, and so the statistics were too early. In one plan, the 95th percentile was 12 days, and the real value was 15. A minimum EST and a maximum LFT can hold an activity to a window. A draw longer than the window stopped the whole simulation. Such an iteration now fails, and the statistics leave it out.
- **The outputs.** The library tells why each iteration failed, and which activities missed their maximum LFT. Each output of a simulation now shows this:
  - The table "Statistics" shows the failed iterations with their share of all the iterations. It has a row for each reason that an iteration had, and a row "Missed maximum LFT" for each activity that missed its maximum.
  - The table "Criticalities" also has the activities that missed their maximum, and the column "Missed maximum LFT".
  - Since 0.11.0-beta.2, the table "Statistics" also has the row "Warning" when an iteration missed a maximum. The row says that the statistics are too early, because they leave out the late iterations. `zpp` writes the same warning to its standard error stream, with the number of these iterations.
  - The statistics file has the rows `ResourceSchedulingStallIterations`, `MaximumTimeValueExceededIterations` and `InvalidConstraintsIterations` after `FailedIterations`. The activities file has the column `MaximumLatestFinishTimeMisses`. The iterations file has the column `Failure`, with the reason of each failed iteration.
  - The workbook, the project file, the JSON of `zpp` and the API have the same values. A result from an earlier version has zeros.
  - The test plan `missed-maximum-lft.zpp` has an activity of 8 to 20 days before a milestone with a maximum LFT of 12 days. Some iterations of it fail.
- **The packages.** `Zametek.Common.ProjectPlan` names `Zametek.Maths.Graphs.Primitives` 4.1.0, and `Zametek.ViewModel.ProjectPlan` names `Zametek.Maths.Graphs.Compilers` 4.1.0.
- **How it was checked.** Two new tests of `zpp` run the plans of the two crashes, `milestone-after-phase.zpp` and `unmet-maximum-lft.zpp`. With version 4.0.1, `zpp` exited with code 1 on both. With version 4.1.0, it exits with code 0 and code 3.

### The application uses version 4.1.1 of the library

Version 4.1.1 of the library corrects a crash of the compile. The API does not change. The application moved from version 4.1.0 to version 4.1.1 on 2026-11-14. Phase 3 of the tests of the zpp skill found the crash.

- **The crash.** An activity that must finish by day 0 crashed the compile when no activity finished after day 0. A maximum finish date before the start of the project also gives day 0. `zpp` exited with code 1. The compile now gives `C0010`, and `zpp` exits with code 3.

- **The packages.** `Zametek.Common.ProjectPlan` names `Zametek.Maths.Graphs.Primitives` 4.1.1, and `Zametek.ViewModel.ProjectPlan` names `Zametek.Maths.Graphs.Compilers` 4.1.1.

- **How it was checked.** A new test of `zpp` runs two plans, `maximum-finish-day-0.zpp` and `maximum-finish-date-before-start.zpp`. With version 4.1.0, `zpp` exited with code 1 on both. With version 4.1.1, it exits with code 3 and reports `C0010`.

### The application uses version 4.2.0 of the library

Version 4.2.0 of the library changes the result of a compile in two cases. The API does not change. The application moved from version 4.1.1 to version 4.2.0 on 2026-11-20. An examination of the vertex graph of a plan found the two cases.

- **An activity gives way to one that has no other resource.** An activity that can use one of two or more resources took the first free resource. Sometimes a later activity in the priority list was ready at the same moment, and it had only that resource to use. The later activity then waited, and another resource did nothing. Now the first activity moves to the free resource, and the two start at the same moment. Thus, the schedule of some plans changes, and most of these plans finish earlier. The scheduler does not look ahead: an activity that becomes ready later can still wait.

- **A plan with no resources.** A compile with no resources gave a dependency to each activity that followed another activity on a synthetic resource. Two activities with no connection then had a dependency, and the first lost slack or became critical. Now such a compile gives the times, the slack and the critical activities of the critical path of the plan alone. It gives no resource dependency. The application compiles a plan in this way when the user disables its resources. The text about synthetic resources in other sections of this document ("The lean path against the compile", "Decisions in phase 2" and "The possibilities") describes the library up to version 4.1.1.

- **The simulation.** With no resources, an iteration was already the critical-path calculation alone, and thus a simulation and a compile now give the same critical activities. The setting `ScheduleOntoSyntheticResources` of the library has no effect any more. The application never set it.

- **The packages.** `Zametek.Common.ProjectPlan` names `Zametek.Maths.Graphs.Primitives` 4.2.0, and `Zametek.ViewModel.ProjectPlan` names `Zametek.Maths.Graphs.Compilers` 4.2.0.

- **How it was checked.** All the tests of the application pass with version 4.2.0, with no change to a test or to an expected output. `zpp` also compiled one plan with each version. The plan has 61 activities, and 39 of them can use one of two resources. The schedule data, the graphs and the metrics are the same with version 4.1.1 and with version 4.2.0.

## Performance work to explore later

The maintainer decided that phase 2 builds none of the work in this section. The section records what phase 0 learned, so that the team can start from facts if speed becomes a priority. The library commits `1a73f3a` and `86d6c1e` (branch `mc-sim`) have the measurements. The efforts below are estimates, and nobody measured them. [TODO](TODO.md) has an entry for this section.

### Where the time goes

The priority list is about half of one iteration in a profile of the list alone. Removing it completely made an iteration faster. The factor was 3.1 for the sample plan, 3.2 for a layered plan of 100 activities and 5.5 for a plan of 250 activities. This is the ceiling for any exact change to the list. The profile and the end-to-end figure differ for the sample plan, and nobody has explained the difference.

Inside the list, 80 to 85 % of the time is the incremental update of the critical-path engine. The engine does one update for each activity that the list places. The two scans over all activities are only 4 to 13 %, and the copy of the graph is 1 to 4 %. The incremental update never gave up and fell back to a full calculation in the plans of phase 0. Thus, a better structure for the selection would win little. A faster list needs a faster incremental update.

### The possibilities

| Possibility | Rough effort | Likely gain | Effect on the accuracy |
| --- | --- | --- | --- |
| A mode that keeps the resource order of the compiled plan | 1 to 2 days, with the UI | 430 to 1,400 times | None for plans that the resources do not decide. For a plan that they decide, the mean moved by 2.6 % and the standard deviation by 24 % in one measurement. |
| A faster incremental update in the critical-path engine (about 600 lines of source code) | About a week in C# and a few days for the Rust port | Up to 2 to 3 times for the sample plan. Not proven. | None. The same list comes out. |
| A flat kernel for the list and the scheduler, on arrays and without copies of the graph | 2 to 4 weeks for each language | Not measured | None, if the tests show that it gives the same schedules. |
| An approximate priority list | A few days | Up to the ceiling above | A loss that nobody can predict. The team does not recommend it. |

The first possibility is the cheapest and the largest. The maintainer declined it for now, and it stays possible later. It changes only the panel and the call to the library, because each iteration is then a critical-path calculation with extra dependencies. *(2026-12-02)* The maintainer decided to add this mode, after the faster incremental update. Its label and the documents give its assumption: each resource keeps the order of work of the compiled plan. [TODO](TODO.md) entry T001 has the decision.

The approximations of phase 0 show why the last possibility is not safe. The frozen list is the exact list for the most likely durations, used in every iteration. It gave a different finish in about 30 % of the iterations of the sample plan and of a plan of 100 activities. It was exact for a plan of 250 activities.

The static order sorts the activities once by total slack and then by earliest start. It was exact for the sample plan and for 250 activities. In the plan of 100 activities, the resources decide the schedule. There it was 8.5 % too late on average, in 99.9 % of the iterations. Thus, the same shortcut is exact for one plan and wrong for another.

### What keeps these possibilities cheap

- The scheduling of one iteration stays behind one internal call of the library. The app, the panel, `zpp` and the server then do not change when the team replaces what is behind the call.
- The library does not expose its builder or its copies of the graph in the simulation API.
- The comparison between the lean path and a full compile stays in the test suite. The test `PriorityListEquivalenceTests` already pins the exact priority list, ties included. Together they are the oracle for any exact change.
- The measurement tests of phase 0 stay too, and a later change can show its gain with them.
- Each change is necessary twice, because the Rust port must give the same iterations for the same seed.
- A new kernel must also give the critical activities that a compile gives. For a plan with no resources, the compile uses synthetic resources. Ties can then mark more activities as critical than the plain critical-path calculation does.
