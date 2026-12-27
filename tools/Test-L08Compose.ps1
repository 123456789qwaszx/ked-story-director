param(
    [Parameter(Mandatory)][string]$St,
    [string]$Fixture = "$PSScriptRoot/../../ked-launcher/docs/L08/fixtures/classic"
)
$ErrorActionPreference = 'Stop'
$bin = "$PSScriptRoot/../src/Vn.Authoring/bin/Release/net10.0"
Add-Type -Path "$bin/Ked.AssetKeys.dll"
Add-Type -Path "$bin/Ked.Progression.dll"
Add-Type -Path "$bin/Vn.Authoring.dll"
$work = New-Item -ItemType Directory -Path "$PSScriptRoot/../artifacts/L08 합성 $([guid]::NewGuid().ToString('N'))"
Copy-Item -LiteralPath $Fixture -Destination "$work/classic" -Recurse -Force
Set-Content -LiteralPath "$work/st.txt" -Value (Resolve-Path $St).Path -Encoding utf8
$story = [Vn.Authoring.Serialization.KedProject]::Require("$work/classic/story/project.vnproject.json")
$project = [Vn.Authoring.Serialization.ProjectStore]::Load($story.Manifest).Project
$editor = [Vn.Authoring.Editing.ProjectEditor]::new($project)
$null = $editor.ApplyScenarioText($project.StartNodeId, '새 문장')
$composer = [Vn.Authoring.Composing.StComposer]::new([Vn.Authoring.Composing.StOutside]::new($work.FullName))
$result = [Vn.Authoring.Serialization.DirectorSave]::Save($story.Manifest, $project, $story.ProjectHash, $false, $false, $composer)
$game = $story.GameFolder
$first = Get-Content -Raw -LiteralPath "$game/z_depart_room.yarn"
foreach ($part in '새 문장','shot_reset_all','shot_zoom','#line:demo_001') {
    if (!$first.Contains($part)) { throw $part }
}
if ((Get-FileHash "$game/a_arrive_room.yarn").Hash -ne (Get-FileHash "$Fixture/game/script/a_arrive_room.yarn").Hash) {
    throw 'demo_002'
}
$result.Composed
$work.FullName
Get-ChildItem "$work/classic" -Recurse -File -Force | ForEach-Object {
    "$([IO.Path]::GetRelativePath("$work/classic", $_.FullName).Replace('\','/')) $((Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant())"
}
