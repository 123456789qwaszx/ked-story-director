param(
    [string]$Docs = "$PSScriptRoot/../../ked-launcher/docs"
)
$ErrorActionPreference = 'Stop'
$bin = "$PSScriptRoot/../src/Vn.Authoring/bin/Release/net10.0"
foreach ($name in "Ked.Presentation.Core","St.Spec","St.Authoring") {
    [void][Reflection.Assembly]::LoadFrom("$bin/$name.dll")
}
Add-Type -Path "$bin/Ked.AssetKeys.dll","$bin/Ked.Progression.dll","$bin/Vn.Authoring.dll"
$keys = Get-Content "$Docs/R03/fixtures/keys.json" -Raw | ConvertFrom-Json
$portrait = $keys.valid | Where-Object { $_[0] -eq 'Portrait' } | Select-Object -First 1
$id = $portrait[1].Split('/')[2]
$expected = $portrait[2].Split('/')[0]
$work = New-Item -ItemType Directory -Path "$PSScriptRoot/../artifacts/R03 화자 $([guid]::NewGuid().ToString('N'))" -Force
foreach ($template in 'classic','cycle') {
    $root = "$work/$template"
    Copy-Item -LiteralPath "$Docs/L08/fixtures/$template" -Destination $root -Recurse -Force
    $story = [Vn.Authoring.Serialization.KedProject]::Require("$root/story/project.vnproject.json")
    $scene = if ($template -eq 'classic') { 'z_depart_room.yarn' } else { 'ch_open_room.yarn' }
    $source = "$root/story/staging/$scene"
    if ($template -eq 'cycle') {
        $null = New-Item -ItemType Directory -Path $story.StagingFolder -Force
        $text = [IO.File]::ReadAllText("$root/game/script/$scene")
        [IO.File]::WriteAllText($source,$text.Replace('---',"---`n<<at start shot_zoom 2 1.2s OutSine>>"))
    }
    # 수동 연출의 인물은 표시 이름으로 추론하지 않는다.
    $manual = "<<at in cast s1 $expected a 1>>"
    $staging = [IO.File]::ReadAllText($source).Replace('<<at start shot_zoom', "<<at in slot s1>>`n$manual`n<<at start shot_zoom")
    [IO.File]::WriteAllText($source,$staging)
    $hash = (Get-FileHash $source).Hash
    $model = [Vn.Authoring.Serialization.ProjectStore]::Load($story.Manifest).Project
    $editor = [Vn.Authoring.Editing.ProjectEditor]::new($model)
    $name = '야간 열차 승객'
    $null = $editor.AddSpeaker($name)
    $null = $editor.SetSpeakerCharacterId($name,$id)
    foreach ($line in '첫 문장','다시 쓴 문장') {
        $null = $editor.SetScriptLineText($model.StartNodeId,'demo_001',$name,$line,$model.FindDialogue($model.StartNodeId).Script.PrimaryLocale)
        $run = [Vn.Authoring.Serialization.DirectorSave]::Save($story.Manifest,$model,$story.ProjectHash)
        if (!$run.Composed -or (Get-FileHash $source).Hash -ne $hash) { throw "$template 연출 손상" }
        $model = [Vn.Authoring.Serialization.ProjectStore]::Load($story.Manifest).Project
        if ($model.FindSpeakerCharacterId($name) -cne $expected) { throw "$template ID 불일치" }
        $editor = [Vn.Authoring.Editing.ProjectEditor]::new($model)
        $final = [IO.File]::ReadAllText("$root/game/script/$scene")
        foreach ($part in $manual, "${name}: $line", 'shot_zoom 2 1.2s OutSine', '#line:demo_001') {
            if (!$final.Contains($part)) { throw "$template 누락 $part" }
        }
    }
    $usage = [St.Authoring.Reading.ScriptAssets]::Read($root, [Ked.Presentation.Core.StageCommandSpecTable]::Default)
    $marker = Get-Content "$root/ked-project.json" -Raw | ConvertFrom-Json
    $index = Get-Content "$root/game/script/index.json" -Raw | ConvertFrom-Json
    $scripts = @(Get-ChildItem "$root/game/script" -Filter '*.yarn' -File)
    $paths = [Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
    foreach ($file in @('index.json') + $index.chapters + $scripts.Name) {
        $null = $paths.Add("game/script/$file")
    }
    $rows = foreach ($path in $paths) { "$path`t$((Get-FileHash "$root/$path").Hash.ToLowerInvariant())`n" }
    $digest = [Convert]::ToHexStringLower([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($rows -join ''))))
    if ($usage.project -cne [IO.Path]::GetFullPath($root) -or $usage.projectId -cne $marker.projectId -or
        $usage.scripts -ne $scripts.Count -or $usage.fingerprint -cne $digest) { throw "다른 작품 또는 출력 기록 $work" }
    $casts = @($usage.uses | Where-Object { $_.line -ceq 'demo_001' -and $_.command -ceq 'cast' -and $_.resolved.kind -ceq 'Portrait' -and $_.resolved.Value -ceq $portrait[2] })
    if ($usage.problems.Count -or $casts.Count -ne 1) { throw "$template 판독 실패 $work" }
    "PASS $template $name $expected staging=$hash final=$((Get-FileHash "$root/game/script/$scene").Hash)"
}
$work.FullName
