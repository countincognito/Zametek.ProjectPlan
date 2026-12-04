# TODO - Zametek.Graphs.Avalonia

This file lists the items for the library only. It stays with the folder when the library moves to its own repository. Items that apply to all of the repository belong in the file `docs/TODO.md`. Put a date on each entry when you add it. Delete the entry when you complete the work.

[The roadmap](../../docs/ROADMAP.md) of the repository gives the order of the work, and it names each open entry of this file by its number. When you delete an entry, remove its line from the roadmap in the same commit.

Each open entry has a number in its title, for example G003, and an anchor with the same name in lower case (`g003`). An entry keeps its number until it is complete or declined, and no later entry gets that number again. A new entry takes the next free number. When the maintainer declines an entry, the entry leaves the list. A section "Declined entries" at the end of this file then keeps one line for it.

The next free number is G006.

- [ ] <a id="g005"></a>**G005. Move the library to a dedicated repository** *(2026-08-02)*:
  - Keep the name `Zametek.Graphs.Avalonia`. Do not use `Zametek.Avalonia.Graphs`. That name captures the `Avalonia` namespace and breaks unqualified references.
  - Make a new `.slnx` file and a CI workflow for the library. Add the NuGet packaging metadata to the csproj file: PackageId, license, readme, icon and source link.
  - Move `test/Zametek.Graphs.Avalonia.Tests` and `test/Zametek.Graphs.Avalonia.TestApp` with the library. The `InternalsVisibleTo("Zametek.Graphs.Avalonia.Tests")` declaration continues to work if the name of the test assembly does not change.
  - Change Zametek.ProjectPlan to use the published package and not the project reference.

- [ ] <a id="g004"></a>**G004. Do three things before the library has consumers** *(2026-11-23, from the review of `src`, `test` and `pkg`)*

  1. **Classes with no namespace.** `Serialization/Schema/GraphmlSchemaClass.cs` has no namespace. It gives each consumer 23 public classes in the global namespace, with names such as `data`, `graphml` and `ShapeNode`. `GraphMLBuilder.ToGraphML` is public and returns `graphml`. Put the file in a namespace, and make the classes and the builders internal. `IGraphSerializer` is the public way to the format.
  2. **A diagram with a fault.** `MsaglGraphLayoutEngine` does no check of the diagram. An edge to a node that does not exist gives a `KeyNotFoundException`, and two nodes with one id give an `ArgumentException`. `NodeLabelFontSize` divides by the length of the text, and thus an empty text gives a font size with no limit. Do one check at the start of the layout, with clear messages.
  3. **Long work on the UI thread.** For a High Fidelity export, `InteractiveGraphRasterRenderer` encodes the bitmap as PNG and decodes it again on the UI thread. The bitmap can have 67 megapixels. `ResetLayout` of `InteractiveGraphViewModel` runs the MSAGL layout on the UI thread, and `Refresh` runs the same layout on a different thread. Nobody measured the two.

- [ ] <a id="g003"></a>**G003. Route the lines of a node again when the window loses the pointer capture** *(2026-11-28, from the release checks of 0.11.0-beta.3 in the built application)*

  During the drag of a node, the lines of that node use an approximate route. A release calls `OnNodeMoved`, and that routes the lines again (`RerouteEdges`). A lost capture stops the drag in `GraphNodeDragBehavior.OnPointerCaptureLost`. It puts the node back at its start position, but it routes nothing. Thus, the lines of that node keep the approximate route of the drag.

  The check used an arrow graph at the zoom 0.9x. After the lost capture, the node was at its start position and not selected. Later moves did nothing, and the title of the window had no star. But the lines of that node had curves where they were straight before the drag. The image had 5,906 pixels that were different from the image before the drag. The application saved nothing.

  The check sent window messages (`WM_LBUTTONDOWN` and `WM_MOUSEMOVE`) to the Release x64 build of 34ef6823, and `WM_CANCELMODE` took the capture away. Nobody did this with a real mouse and a real Alt+Tab. A check with a release gave the star, as expected.

  Route the lines again after a lost capture. Add a test to `GraphNodeDragBehaviorTests`.

## Declined entries

The maintainer declined these entries. Each line keeps the number of its entry, and no later entry gets that number. G001 left the list for a different reason, and its line says where it went.

- **G002. Report the 32-bit byte count of a bitmap to Avalonia** *(declined on 2026-12-03)* No report goes to Avalonia or to SkiaSharp. `RasterSizeLimit` keeps each bitmap of the library at 256 MiB or less, and thus the library does not get to the fault. The limit stays. The comment of `RasterSizeLimit.cs` keeps the facts of the fault of Avalonia and of the JPEG encoder of SkiaSharp.
- **G001. System.Reactive is an explicit dependency by design** *(moved on 2026-12-03)* This is a decision and not work. Its text is now in [the README of the library](README.md#systemreactive-is-a-dependency-by-design), in the section "System.Reactive is a dependency by design".
