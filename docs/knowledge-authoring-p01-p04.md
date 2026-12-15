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
