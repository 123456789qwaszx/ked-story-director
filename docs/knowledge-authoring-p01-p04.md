# Knowledge authoring P01–P04

## P01 — source baseline

The existing Windows/macOS CI uses .NET 10 and VnTool.sln. Reuse tests/Vn.App.Tests/HeadlessUi.cs (Skia, actual App resources) and DirectorBoardViewTests.cs (MainWindow, SessionProbe.Open, GraphEditorView). Build and test results are pending. Headless layout checks do not substitute for screenshot review.

## P02 — baseline review

Inspect both chapter/episode board and script graph: these have distinct coordinates. Record zoom, viewport, clipping, overlapping cards and edge semantics. No screenshot has yet been captured.

## P03 — pilot boards

1. Armature: two trees, Object → Transform/Pose/Data; Mesh Object → Transform/Modifiers/Data. Keep reference cards outside the trees.
2. Mouth: two parallel input lanes X/Y → normalization → properties → composition → four outputs. Preserve existing detours and distinguish historical formulas from final verified ones.
3. Custom Shape: numbered creation and assignment sequence; settings and verification beside the corresponding step.

## P04 — acceptance

Use existing cards and edges first. Preserve IDs, scripts and exports. Compare actual editor screenshots at matching viewport/zoom. Record missing grouping, heading, relation labels and non-narrative validation as candidates, not confirmed defects until observed.

## Execution

Restore, build and test via existing CI on a draft PR. Actual study project is private and must not be copied into this public repository or public CI artifacts. Use a synthetic fixture for public tests; inspect the private project locally or in an authorized private environment.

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
