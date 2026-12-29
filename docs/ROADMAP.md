# Roadmap

This file gives the order of the work. Two lists give each piece of work: what it is, what the code does today, and what nobody checked. They are [the TODO list](TODO.md) of the repository and [the TODO list of the graph library](../src/Zametek.Graphs.Avalonia/TODO.md). Each entry of this file is one open entry of one of the two lists. It has the number of that entry, a link to it, and its title.

The number of an entry is in the title of the entry in its list. A number of the TODO list of the repository starts with T, for example T035. A number of the list of the graph library starts with G. An entry keeps its number until it is complete or declined, and no later entry gets that number again. An entry that has parts in two stages is in each of them, and each line names its part.

The aim is to do each entry that is worth the work. The maintainer decides what is worth the work. Thus, a stage can have two lists:

- **Planned**: the maintainer agreed to the entry, or the entry corrects a fault.
- **To decide**: the maintainer must still decide if the entry is worth the work. An entry that the maintainer declines leaves this file, and the section "Declined entries" of its list records the decision.

The application and `zpp` are tools. They make it possible to follow a planning method, and they do not enforce one. An entry that gives the user a figure, or a way to state a choice, fits this rule. An entry that puts a rule of a method into the scheduler does not.

A stage is one release, or a small number of releases with one subject. The number of a release is a plan, and it can change. Each open entry of the two lists is in this file, and `RoadmapTests` makes sure of it.

## The rules of a stage

- A stage has one subject. A release that changes the platform does not also add features.
- A release candidate holds all that its final release ships. After a release candidate, only a fault that the candidate shows gets a correction.
- A large change of the file format waits for the stage of the file format. Then one release changes the format one time. A new member that an earlier version of the application can ignore does not wait.
- An entry that needs a decision of the maintainer does not start before the decision. An entry that says "discuss the user experience" does not start before that discussion.
- When an entry is complete, remove it from this file and from its list in the same commit.

## Stage 1: 0.11.0

The release candidate 0.11.0-rc.1 was released on 2026-12-05. The release candidate 0.11.0-rc.2 comes next, and then the final release.

The maintainer decided on 2026-12-22 to put four refinements into 0.11.0-rc.2. One corrects a fault: a drag of the mouse over the text of a cell moved the row, and it selected no text. The other three are additions:

- The menu "Open Recent" shows the file name of a long path.
- A button clears the result of a simulation.
- The dialog "Edit Activities" changes the dependencies of many activities.

Thus, 0.11.0-rc.2 is an exception to the rule for a release candidate.

The release candidate 0.11.0-rc.1 also showed a fault, and 0.11.0-rc.2 corrects it. A shortcut, for example Ctrl+S, did nothing when nothing in the window had the focus. The fault came with 0.10.0.

A stress test of 0.11.0-rc.2 on 2026-12-28 showed three faults with very long durations, and 0.11.0-rc.2 corrects them too. No version before it has the corrections:

- A long plan, or a plan with a duration that the compiler refuses, could take all the memory of the computer in `zpp` and in `zpp serve`. A plan that does not compile now has no tracking series, and the series of a long plan needs little memory (this completed T024).
- A duration of 1,000,000 days stopped the desktop application for more than half a minute. The cells of the activities that hold a number of days now stop at 100,000.
- A plan with a constraint of 1,000,000 days loaded for more than a minute before the compiler refused it. The compiler now refuses it at once. A simulation with a target of 1,000,000 days had the same delay, and the target now stops at 100,000 days.

Four entries in other sections also have a part in this stage. T094 and T080 give two checks: an open cell edit in a hidden grid, and the outputs of a stopped job (both done on 2026-12-04). The release workflow now checks CI for the commit of the tag (T074). The check passed in its first run, at the tag of 0.11.0-rc.1 on 2026-12-05. T020 gives the build of the packages before the tag.

**Planned**

- [T073](TODO.md#t073) Make sure that the MSI does not repair itself for a second user. *A check at the install of the final release.*
- [T043](TODO.md#t043) Install the MSI of the final 0.11.0 over a 0.11.0 pre-release. *A check at the install of the final release.*

## Stage 2: 0.11.1, the small corrections

Corrections from the reviews, and three small additions to the outputs. No change of the file format. The entries for the desktop and the files come first, then the import, then the server and the outputs, then the tests. A second patch release is possible when one part is complete before the others.

**Planned**

- [T094](TODO.md#t094) Examine the other behaviors of a grid that Dock keeps, and keep the sort of a grid. *The check of an open cell edit in a hidden grid was done in stage 1, on 2026-12-04.*
- [T079](TODO.md#t079) Do two smaller things for the desktop application.
- [T099](TODO.md#t099) Let the user set the time between two recovery copies. *The maintainer asked for the entry on 2026-12-04.*
- [T101](TODO.md#t101) Examine the place of the main window with two screens, with a scaling other than 100 %, and on macOS and Linux. *The maintainer asked for the entry on 2026-12-04.*
- [T067](TODO.md#t067) Do three smaller things from the review of 0.11.0-beta.2.
- [T065](TODO.md#t065) Find where an exception of a `DispatcherTimer` goes.
- [T068](TODO.md#t068) Do the checks of the dates in the application. *The maintainer decided on 2026-12-02 to do this.*
- [T060](TODO.md#t060) Do two smaller things for input that is not trusted.
- [T083](TODO.md#t083) Read a project file one time.
- [T081](TODO.md#t081) Let one reader read the holiday rules.
- [T080](TODO.md#t080) Stop the work of the calendar in each program. *The correction of the outputs of a stopped job was done in stage 1, on 2026-12-04. The time limit of a load needs a design.*
- [T046](TODO.md#t046) Stop the cache of non-working days from taking a gap as known.
- [T037](TODO.md#t037) Let the date of the target in the dock "Simulation" write the target date.
- [T036](TODO.md#t036) Put Inter into the chart SVG files.
- [T100](TODO.md#t100) Examine a tracker percentage outside 0 to 100 that comes from a file. *The maintainer asked for the entry on 2026-12-04.*
- [T006](TODO.md#t006) Show the problems of an import in a window of their own.
- [T005](TODO.md#t005) Write the report of the import problems from `zpp`.
- [T004](TODO.md#t004) Report the problems of an MS Project import in the same way.
- [T003](TODO.md#t003) Say where a bad date is in a workbook that counts from 1904.
- [T082](TODO.md#t082) Find the status code of a body that arrives too slowly.
- [T077](TODO.md#t077) Read the answer of the server after a send that fails, in `zpp --server`.
- [T069](TODO.md#t069) Do not let a slow download hold a place of a job.
- [T042](TODO.md#t042) Give the headcount for each day in the data output. *A new file of the data output.*
- [T040](TODO.md#t040) Give the days on critical activities for each resource. *One change with the headcount. An activity is critical when its total slack is zero (a proposal, the maintainer confirms it in the work).*
- [T038](TODO.md#t038) Keep the late iterations in the statistics of a simulation (change a). *The chance of the target over all the iterations, where a failed iteration is a miss.*
- [T078](TODO.md#t078) Wait for a signal, and not for a time, in the tests.
- [T076](TODO.md#t076) Throw at each step of a load in the tests of a load that fails.
- [T075](TODO.md#t075) Do two smaller things for the tests.
- [G003](../src/Zametek.Graphs.Avalonia/TODO.md#g003) Route the lines of a node again when the window loses the pointer capture. *A fault from the release checks of 0.11.0-beta.3.*

## The build, CI and the packages

This work changes nothing that a user sees. It goes with the stage that is open. The first three entries of this list make each later stage safer, and thus they come with stage 2.

**Planned**

- [T054](TODO.md#t054) Make a compiler warning stop the build. *Do this first: it protects each later stage.*
- [T053](TODO.md#t053) Keep the versions of the packages in one file, and let Dependabot watch NuGet. *Do this before stage 3: the upgrade of the platform changes many versions.*
- [T052](TODO.md#t052) Build and test on Windows in CI, and collect the coverage. *Do this before stage 3.*
- [T074](TODO.md#t074) Let the release workflow check CI, and decide on provenance and signatures. *The release workflow checks CI for the commit of the tag. The first run of this check passed in stage 1, at the tag of 0.11.0-rc.1, on 2026-12-05. A signature costs money, and the maintainer decides.*
- [T020](TODO.md#t020) Build the packages as a step of each release. *A step of each release that has an MSI or an MSIX. The MSI in the release workflow is a possible change.*
- [T072](TODO.md#t072) Keep the notices of the other parties current. *The maintainer decided to keep the single file (the LGPL of MPXJ).*
- [T071](TODO.md#t071) Do three smaller things for the build and the packages.
- [T051](TODO.md#t051) Map the paths of the XAML files in the symbols of a release.
- [T044](TODO.md#t044) Build with the .NET 11 SDK.

## Stage 3: 0.12.0, the platform

The upgrade to Avalonia 12.2 with Dock 12.2 and Xaml.Behaviors.Avalonia 12.2, and to the ReactiveUI that the newer Dock needs. Dock changes how a tab floats and how it keeps a view, and the faults of 2026-12-02 were there. Thus, this stage has no other subject. Examine the Browser head again in this stage.

**Planned**

- [T098](TODO.md#t098) Upgrade to Avalonia 12.2 and Dock 12.2. *The first entry of this stage. Svg.Controls.Skia.Avalonia stays at 12.0.0.13. The first step is a trial of Avalonia 12.2 with that version, on Windows and on Linux. If the trial fails, the stage stops, and the maintainer decides again.*
- [T031](TODO.md#t031) Remove System.Reactive when DynamicData and Dock have no dependency on Rx. *Only when the two packages permit it.*
- [T030](TODO.md#t030) Remove `SyncedMultiComboBox` when Ursa follows `SelectedItems`. *Only when Ursa permits it.*
- [T048](TODO.md#t048) Give the controls names for a screen reader.
- [T091](TODO.md#t091) Show one panel on the full screen for a short time, with a key. *Issue 125. After the upgrade of Dock. The design selects between a floating window and a main window that hides its other docks.*

## Stage 4: 0.13.0, the threads and the locks

The rules of ARCHITECTURE section 7 for the locks and for the subscriptions. Also three checks that a machine does: the read-only collections, the Debug assertion and the analyzer. No feature.

**Planned**

- [T050](TODO.md#t050) Make `Zametek.ViewModel.ProjectPlan` smaller. *Steps 2 and 3. Do step 3 first: the entries of this stage change `ProjectScenarioManagerViewModel`. The maintainer declined step 1.*
- [T018](TODO.md#t018) Add a Debug assertion for the locks that the application holds when it announces a change. *It finds the sites for the other entries.*
- [T063](TODO.md#t063) Do not read `OrderableActivities` on the thread of a compile.
- [T062](TODO.md#t062) Raise the properties of `DateTimeCalculator` after the release of its lock.
- [T061](TODO.md#t061) Arm the tracked metrics without a check of `IsBusy`.
- [T027](TODO.md#t027) Reduce UI-thread reads of locked view-model getters.
- [T025](TODO.md#t025) Surgery for rule 6: no notifications and no calls to foreign components under a lock. *The largest entry of the list.*
- [T017](TODO.md#t017) Audit every deferred subscription for §7 rule 7: handlers must read the live state again and not act on the payload.
- [T049](TODO.md#t049) Make the collections of the models read-only. *Try one model first, to see what the mappers and the file reader need.*
- [T016](TODO.md#t016) Write a Roslyn analyzer for §7 rule 7: STANDALONE WORK, NOT A TAIL ON THE AUDIT. *A full analyzer, as the entry says. One analyzer project can also hold the check of the locks.*

## Stage 5: 0.14.0, the speed

After stage 4, because a change of the locks changes the times. Four entries need one release of Zametek.Maths.Graphs, in C# and in Rust.

**Planned**

- [T055](TODO.md#t055) Measure the smaller costs that the review reported. *Do this first: measure before a change.*
- [T047](TODO.md#t047) Bound the work after the compile.
- [T059](TODO.md#t059) Change a day number to a date for a chart without a count from the project start.
- [T058](TODO.md#t058) Raise each compiled property of an activity one time for each publish.
- [T057](TODO.md#t057) Do not make a model of each activity for each booked day at each revision of the trackers.
- [T011](TODO.md#t011) Stop a job from compiling its plan two times.
- [T056](TODO.md#t056) Build a chart or a graph only when its tab shows, and before each export. *The maintainer decided this with no measurement first.*
- [T010](TODO.md#t010) Run the parallel loop of the simulation on threads of its own. *An option of Zametek.Maths.Graphs, and a release of the library.*
- [T008](TODO.md#t008) Count the criticality of the activities with the bits of the library. *In the same release of the library.*
- [T001](TODO.md#t001) Make the schedule simulation faster. *Possibilities A and B. B first (the same results, faster). A is a second mode: its label gives its assumption, that each resource keeps the order of work of the compiled plan. The maintainer declined C and D.*
- [T038](TODO.md#t038) Keep the late iterations in the statistics of a simulation (change c). *The option of the library that schedules a failed iteration again without its maximum finish. In the same release of the library.*

## Stage 6: 0.15.0, the planning features

New outputs, and new parts of the charts and the views. The outputs come first. The two marks of a scenario are one small version of the file. This stage is one release or two.

**Planned**

- [T002](TODO.md#t002) Let a job make only some of the CSV files of a simulation. *A list of parts in the output `simulation`. The workbook of the simulation gets no list.*
- [T015](TODO.md#t015) Show the saved arrangement in the graph exports with no user interface. *It is the default when the scenario has one. An option forces the fixed layout. An input with no saved arrangement gives the same image as today.*
- [T039](TODO.md#t039) Let a fit of the scenario chart ignore some tracked scenarios. *A mark on the scenario. A new member of the file, with the baseline of the next entry.*
- [T033](TODO.md#t033) Compare the tracked scenarios with a baseline. *A mark in the plan. Discuss the user experience with the maintainer before the work.*
- [T034](TODO.md#t034) Give the minimum, the maximum and the inflection point of each fit of the scenario chart. *As data. The points that need the model of the method stay with a client.*
- [T087](TODO.md#t087) Show the dependencies of the selected activity in each view. *Issue 9. Step 1 is one selection that the views share, and step 2 is the colors. The mark under the pointer waits. Discuss the user experience with the maintainer before the work.*
- [T093](TODO.md#t093) Give a range of probability to the forecast of the earned value. *Issue 131. The last entry of the stage. A design comes first, and it selects the source of the range.*

## After stage 6: the graph library in a repository of its own

The entries of stages 3 to 6 change the library. Thus, the move comes after them.

**Planned**

- [T029](TODO.md#t029) Spin out Zametek.Graphs.Avalonia into its own repository.
- [G004](../src/Zametek.Graphs.Avalonia/TODO.md#g004) Do three things before the library has consumers. *Before the move.*
- [G005](../src/Zametek.Graphs.Avalonia/TODO.md#g005) Move the library to a dedicated repository. *The checklist of the move.*

## Stage 7: the next version of the file format

One release changes the file format one time, for all of these entries. The API of `zpp serve` stays 1.0.0 until a production release.

**Planned**

- [T035](TODO.md#t035) Do not save the calculated `Duration` in the next version of the file format.
- [T089](TODO.md#t089) Track the progress of an activity through its sub-activities. *Issue 65, in a reduced form. Sub-activities with weights are optional. A completion on a day writes the percentage of that day into its tracker. The grid of the percentages stays. Discuss the user experience with the maintainer before the work.*
- [T090](TODO.md#t090) Let an activity target a group of resources. *Issue 74. The application changes a group to its members before the compile. A target with no member is an error. Discuss the name and the user experience with the maintainer before the work.*

## Outside the stages

These entries are not in the line of the releases. Each one starts when the maintainer says so.

### `zpp serve` as a product

- [T013](TODO.md#t013) Package `zpp serve`. *The maintainer waits for what the users of the server ask for.*
- [T012](TODO.md#t012) Decide if `zpp serve` adds a culture or a time zone for each request, and a cache of answers. *The maintainer declined points 1, 2 and 3. Decide together with T013.*

### The Browser head

The Browser head is an experiment. It builds in CI, and it gets no other work.

- [T023](TODO.md#t023) Bring the browser head up to the desktop application.
- [T022](TODO.md#t022) Decide how to host and deploy the web app.
- [T021](TODO.md#t021) Reconsider single-threaded WebAssembly when the browser head does real work.
- [T019](TODO.md#t019) Find why a publish of the Browser head waits in the workload restore.
- [T007](TODO.md#t007) Run the schedule simulation in small batches in the web host.
