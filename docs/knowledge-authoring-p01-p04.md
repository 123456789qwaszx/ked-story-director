# Knowledge authoring P01–P04

## P01 — editor and validation

Built VnTool.sln in Release on Linux with .NET SDK 10.0.405 and Avalonia 12.1.1. The desktop application opened a project on an isolated X11 display. The comparison tool renders the real MainWindow with HeadlessUi and Skia. It follows the tab and project-opening path used by DirectorBoardViewTests. The test suite includes 941 authoring tests and 826 app tests, including one new capture test. The production editor, file formats and runtime were left unchanged.

| Area | Where the behavior lives | Consequence for authoring |
|---|---|---|
| Project and edits | ProjectStore, ProjectEditor, ProjectSnapshotCodec | Batch a logical edit, compare undo and redo snapshots, then reopen the saved project. |
| Layout | ChapterGraphView.DisplayPlacement, GraphEditorView, NodeLayout | Episode positions belong to Structure. The script canvas has independent node positions, widths, writing heights and automatic fitting. |
| Text | ProjectEditor.Scripts, ProjectEditor.WriterMarks | SetScriptLineText advances an edited primary line's revision. Source synchronization has its own revision and hash. Style marks are separate from text. |
| Edges | ChapterEdge, ExitPort, EdgeShapeRouter | A choice changes progression. A detour belongs to a line. Editing a bend only changes the route on screen. |
| Validation and output | ChapterValidator, ChapterExportService, ChapterProgressionExporter, ChapterYarnExporter | Structure can refresh derived files on open. Scene notes and episode instructions can enter Yarn comments. |

## P02–P04 — observed behavior and workarounds

Only the synthetic fixture belongs in CI. Project data, screenshots, paths, measured positions and sample-specific design notes stay in the private workspace.

| Classification | Observation from the rendered editor | Current practice |
|---|---|---|
| Supported | Scene frames, styled lines, per-card width and height fitting, hierarchy navigation and selection focus already work. | Use short titles, a bold first line and explicit instructions. Reuse F to focus a selection. |
| Awkward | A chapter fit reduces short cards to blocks. A good layout in one tab can still be scattered in the other. Dense connectors compete with the automatic progression label. | Review the overview and 100% view separately, lay out both tabs, reroute lines and check the result again. |
| Missing | A heading or reference cannot stand on its own on the canvas without becoming a story element. | Use detached reference cards for the pilot. They still participate in narrative validation. |
| Narrative conflict | Empty choices attract warnings. Naming a relation using a choice gives it runtime semantics. Parallel dependencies are not mutually exclusive actions. | Use this workaround only on authoring-only content. Keep existing delivery files isolated. |
| Model change needed | A reusable region inside a scene and a named relation independent of progression need their own identity and persistence. | Keep all pilot data readable by the current release. Introduce these types in a separate change. |

The three accepted patterns are a pair of parallel hierarchies with an independent reference area, two input lanes with a shared calculation and separate results, and a numbered procedure with adjacent settings and observable completion criteria.

## Follow-up scope

The following items are acceptance criteria for future work. None changes the current runtime contract.

| Phase | First implementation and acceptance check |
|---|---|
| P05 | Give editorial items stable IDs, an owning board and geometry independent of episode and node IDs. Load old documents with no new items. Decide version handling before writing the first new field. Adding only editorial content must leave progression and Yarn bytes unchanged, including comments. |
| P06 | Support a named flat frame inside a scene, explicit membership, resize, background and z-order. Moving a frame moves its members once. Deleting the frame retains its members. Test save, reopen, undo and redo. Defer nesting. |
| P07 | Use one text model with heading and note styles. Support references, warnings and explanations without a speaker, choice slots, entry point or Yarn node. Verify visibility at fit and reading zoom. |
| P08 | Reuse width, fitting, formatting and pinning. Add predictable wrapping for expressions and settings, a compact key/value layout and controls for narrative chrome. Test Korean, long identifiers and narrow cards. Defer a general spreadsheet editor. |
| P09 | Add directed editorial relations with labels, type and line style. Keep endpoints and routing independent of ChapterEdge and detours. Test parallel inputs, cycles, deletion, reconnect and the effect of bending a route on its label. |
| P10 | Reuse multi-selection, scene navigation, fit and F. Extend these to editorial items. Add edge alignment and equal spacing first, then optional grid snapping. Treat a group move as one undo step. Defer full automatic layout. |
| P11 | Default to the existing narrative policy. Only editorial items bypass narrative checks and delivery. Check missing endpoints, duplicate IDs and membership independently. Existing episodes, including those in mixed boards, keep all current validation and export rules. |

For P12, repeat the same views and compare the number of moves, unreadable titles, crossings and unintended runtime changes. Keep full-project conversion and release separate.

## Repeating a local comparison

Build with .NET 10. Run `dotnet restore VnTool.sln`, `dotnet build VnTool.sln -c Release --no-restore` and `dotnet test VnTool.sln -c Release --no-build`. On Linux, use a Fontconfig profile with a working OpenType or TrueType default font and Korean coverage. A WOFF2-only default can fail before the first window appears. The line-weight test now measures its baseline at 100% because the opening fit varies with the viewport.

The default `BoardCaptureProbe` test opens the synthetic hierarchy fixture, renders both tabs through App, MainWindow and Skia, checks the scale, then removes its temporary screenshots. For a local inspection, use a copy of the project outside this checkout. Put the following JSON in an external file and replace the example paths and coordinates.

```json
{
  "Manifest": "/private/copy/project.vnproject.json",
  "Output": "/private/captures/run-01",
  "HideEmpty": true,
  "Shots": [
    { "Chapter": "ch01", "Structure": false, "Zoom": 0.75, "X": 700, "Y": 450 },
    { "Chapter": "ch01", "Structure": true, "Zoom": 1, "X": 400, "Y": 300 }
  ]
}
```

```sh
VN_TEST_THEME=clear-sky VN_BOARD_CAPTURE=/private/run.json \
  dotnet test tests/Vn.App.Tests -c Release --no-build --filter FullyQualifiedName~BoardCaptureProbe
```

Use a new output folder for each run. The probe opens a 1920 × 1200 window, expands the boards, folds the inspector, hides the minimap and uses names in Structure. X and Y denote the desired center in that tab's canvas units. Structure subtracts the minimum episode coordinates per chapter. Script uses the shared canvas. The viewport clamps at its edges. The optional HideEmpty setting applies the existing hide-empty-choice preference to cards in the isolated test session. An optional Node selects a card by ID. Compare the PNGs by sequence and check the actual zoom, viewport and scroll offset in views.tsv. Opening Structure can refresh exports. The probe loads the supplied manifest, serializes the authoring model into a disposable folder, and opens that copy. It excludes delivery configuration and leaves the original project and its exports alone. Keep the request, images and measurements private. Run it alone and locally. External input is rejected when CI is set.
