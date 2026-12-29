# Release Director, Workbench의 실제 사본 저장 및 내장 합성 결과를 한글 경로에서 비교한다.
param(
    [string]$Workbench = "$PSScriptRoot/../../ked-workbench/src/Kwb.Core/bin/Release/net10.0",
    [string]$Fixture = "$PSScriptRoot/../../ked-launcher/docs/L08/fixtures/classic"
)
$ErrorActionPreference = 'Stop'
$bin = "$PSScriptRoot/../src/Vn.Authoring/bin/Release/net10.0"
foreach ($name in "Ked.Presentation.Core","St.Spec","St.Authoring") {
    [void][Reflection.Assembly]::LoadFrom("$bin/$name.dll")
}
Add-Type -Path "$bin/Ked.AssetKeys.dll"
Add-Type -Path "$bin/Ked.Progression.dll","$bin/Vn.Authoring.dll","$Workbench/Kwb.Protocol.dll","$Workbench/Kwb.Core.dll"
$work = New-Item -ItemType Directory -Path "$PSScriptRoot/../artifacts/L08 연출 $([guid]::NewGuid().ToString('N'))" -Force
$composeMethod = [Kwb.Core.WorkbenchSession].GetMethod('ComposeWorkspace',[Reflection.BindingFlags]'Static,NonPublic')
$roots = @("$work/단독","$work/작업 공간")
$cycle = (Get-Content -Raw -LiteralPath "$Fixture/ked-project.json" | ConvertFrom-Json).template.id -eq 'ked-template-cycle'
if ($cycle) {
    $scene = 'ch_open_room.yarn'
    $unchanged = 'ch_alone_room.yarn'
    $expected = 17
    # Cycle 견본에는 연출이 없어 첫 줄에만 시험용 명령을 추가한다.
    $source = [IO.File]::ReadAllText((Resolve-Path "$Fixture/game/script/$scene")).Replace('---', "---`n<<at in shot_reset_all 0fr>>`n<<at start shot_zoom 2 1.2s OutSine>>")
} else {
    $scene = 'z_depart_room.yarn'
    $unchanged = 'a_arrive_room.yarn'
    $expected = 5
    $source = [IO.File]::ReadAllText((Resolve-Path "$Fixture/story/staging/$scene"))
}
$archive = $scene.Replace('.yarn','.retired.yarn')
foreach ($root in $roots) {
    $null = New-Item -ItemType Directory -Path "$root/story/staging" -Force
    if ($cycle) {
        $null = New-Item -ItemType Directory -Path "$root/game/cycle" -Force
        Copy-Item -LiteralPath "$Fixture/game/cycle/schedule.json" -Destination "$root/game/cycle"
    }
    Copy-Item -LiteralPath "$Fixture/ked-project.json" -Destination $root
    Copy-Item -LiteralPath "$Fixture/story/project.vnproject.json","$Fixture/story/chapters" -Destination "$root/story" -Recurse
}

function Get-ProjectHashes([string]$root, [switch]$ContentOnly) {
    foreach ($dir in 'game','story') {
        if (!(Test-Path -LiteralPath "$root/$dir")) { continue }
        Get-ChildItem -LiteralPath "$root/$dir" -Recurse -Force -File | Sort-Object FullName | ForEach-Object {
            $name = [IO.Path]::GetRelativePath($root,$_.FullName).Replace('\','/')
            if (!$ContentOnly -or $name -notin 'story/.ked-sync.json','story/.ked-stage-basis.json') { "$name $((Get-FileHash -LiteralPath $_.FullName).Hash)" }
        }
    }
}

function Test-StageSave([string]$step, [bool]$active, [bool]$approved = $false, [bool]$reject = $false) {
    foreach ($root in $roots) {
        $story = [Vn.Authoring.Serialization.KedProject]::Require("$root/story/project.vnproject.json")
        $model = [Vn.Authoring.Serialization.ProjectStore]::Load($story.Manifest).Project
        $model.Title = $step
        $before = Get-ProjectHashes $root
        $flags = @{exported=0; composed=0}
        $export = [Action[string]]{
            param($copy)
            $flags.exported++
            $null = [Vn.Authoring.Serialization.DirectorSave]::ExportCopy("$copy/story/project.vnproject.json",$model,$story.ProjectHash,$approved)
        }
        $compose = [Func[string,Kwb.Core.StageCheck]]{
            param($copy)
            $flags.composed++
            return $composeMethod.Invoke($null,@($copy))
        }
        try {
            if ($root -eq $roots[0]) {
                $run = [Vn.Authoring.Serialization.DirectorSave]::Save($story.Manifest,$model,$story.ProjectHash,$false,$approved)
                if (($null -ne $run.Composed) -ne $active) { throw "단독 합성 횟수 · $step" }
            } else {
                $result = $sync.Save('demo_001',$export,$compose,$null)
                if (!$result.Saved -or $flags.exported -ne 1 -or $flags.composed -ne [int]$active) { throw "Workbench 합성 횟수 · $step" }
            }
            if ($reject) { throw "승인 없이 저장됨 · $step" }
        } catch {
            if (!$reject -or $_.Exception.ToString() -notmatch 'StagingRemovalException') { throw }
            if (Compare-Object $before (Get-ProjectHashes $root)) { throw "승인 전 변경 · $step" }
        }
        if ($cycle -and (Get-FileHash "$root/game/cycle/schedule.json").Hash -ne (Get-FileHash "$Fixture/game/cycle/schedule.json").Hash) {
            throw "Cycle 일정 변경 · $step"
        }
        $ledger = "$root/story/staging/.composed.json"
        $delivered = (Get-Content -Raw -LiteralPath "$root/story/exported/.delivered.json" | ConvertFrom-Json).files
        $claims = @{}
        foreach ($entry in $delivered) {
            if ($entry.folder -cne '../../game/script' -or ($active -and $entry.format -eq 'DialogueYarn')) { throw $entry.name }
            $claims.Add($entry.name,$entry.sha256)
        }
        if ($active -ne (Test-Path -LiteralPath $ledger)) { throw "합성 기록 · $step" }
        if ($active) {
            $known = (Get-Content -Raw -LiteralPath $ledger | ConvertFrom-Json -AsHashtable).files
            foreach ($name in $known.Keys) { $claims.Add($name,$known[$name]) }
        }
        $files = @(Get-ChildItem "$root/game/script" -File)
        if ($claims.Count -ne $files.Count -or $files.Count -ne $expected) { throw "파일 수 · $step" }
        foreach ($file in $files) {
            if ($claims[$file.Name] -cne (Get-FileHash -LiteralPath $file.FullName).Hash.ToLowerInvariant()) { throw $file.Name }
        }
        $text = [IO.File]::ReadAllText("$root/game/script/$scene")
        if ($text.Contains('shot_zoom') -ne $active -or ($step -eq '수정' -and !$text.Contains('shot_zoom 3 '))) { throw $step }
        if ((Get-FileHash "$root/game/script/$unchanged").Hash -ne (Get-FileHash "$Fixture/game/script/$unchanged").Hash) { throw $unchanged }
    }
    $diff = Compare-Object (Get-ProjectHashes $roots[0] -ContentOnly) (Get-ProjectHashes $roots[1] -ContentOnly)
    if ($diff) { throw ($diff | Out-String) }
    "PASS $step · 연출=$active · 승인=$approved · 거부=$reject"
}

# 이미 내보낸 작품을 비교한다. 새 장면의 첫 저장은 Workbench가 기본 슬롯을 추가한다.
foreach ($root in $roots) {
    $story = [Vn.Authoring.Serialization.KedProject]::Require("$root/story/project.vnproject.json")
    $model = [Vn.Authoring.Serialization.ProjectStore]::Load($story.Manifest).Project
    $null = [Vn.Authoring.Serialization.DirectorSave]::Save($story.Manifest,$model,$story.ProjectHash)
}
$sync = [Kwb.Core.StorySync]::new($roots[1])
Test-StageSave '연출 없음' $false
foreach ($root in $roots) { [IO.File]::WriteAllText("$root/story/staging/$scene",$source) }
Test-StageSave '추가' $true
foreach ($root in $roots) { [IO.File]::WriteAllText("$root/story/staging/$scene",$source.Replace('shot_zoom 2 ','shot_zoom 3 ')) }
Test-StageSave '수정' $true
foreach ($root in $roots) { Move-Item -LiteralPath "$root/story/staging/$scene" -Destination "$root/$scene" }
Test-StageSave '마지막 제거 보류' $true $false $true
Test-StageSave '마지막 제거 승인' $false $true
foreach ($root in $roots) { Move-Item -LiteralPath "$root/$scene" -Destination "$root/story/staging/$scene" }
Test-StageSave '재추가' $true
foreach ($root in $roots) { Move-Item -LiteralPath "$root/story/staging/$scene" -Destination "$root/story/staging/$archive" }
# 열려 있는 세션에서 외부 도구가 보관 파일을 새로 만들면 호스트가 먼저 차단한다.
$beforeRenameSave = Get-ProjectHashes $roots[1]
try {
    $null = $sync.Save('demo_001',[Action[string]]{ throw '예상하지 않은 내보내기' },$null,$null)
    throw '외부 변경을 감지하지 못함'
} catch {
    if ($_.Exception.GetBaseException().Message -notmatch '외부 변경') { throw }
}
if (Compare-Object $beforeRenameSave (Get-ProjectHashes $roots[1])) { throw '외부 변경 차단 중 파일 변경' }
'PASS 열린 Workbench에서 보관 파일 신규 생성 감지 · 재열기'
$sync = [Kwb.Core.StorySync]::new($roots[1])
Test-StageSave '제거 보류' $true $false $true
Test-StageSave '제거 승인' $false $true
Test-StageSave '보관 파일만 존재' $false
foreach ($root in $roots) {
    if ([IO.File]::ReadAllText("$root/story/staging/$archive") -cne $source.Replace('shot_zoom 2 ','shot_zoom 3 ')) { throw '보관 원본 손상' }
}
# 같은 작품을 서로 다른 편집기에서 이어서 저장할 때 호스트의 검증 상태도 확인한다.
$current = [Kwb.Core.StorySync].GetMethod('CheckCurrent',[Reflection.BindingFlags]'Static,NonPublic')
foreach ($root in $roots) { $current.Invoke($null,@($root)) }
$hostRoot = $roots[1]
$receipt = "$hostRoot/story/.ked-sync.json"
$stamp = (Get-FileHash $receipt).Hash
$story = [Vn.Authoring.Serialization.KedProject]::Require("$hostRoot/story/project.vnproject.json")
$model = [Vn.Authoring.Serialization.ProjectStore]::Load($story.Manifest).Project
$model.Title = '단독 수정'
$null = [Vn.Authoring.Serialization.DirectorSave]::Save($story.Manifest,$model,$story.ProjectHash)
if ((Get-FileHash $receipt).Hash -ne $stamp) { throw '호스트 기록 변경' }
try {
    $current.Invoke($null,@($hostRoot))
    throw '이전 호스트 기록을 현재 상태로 인정함'
} catch {
    if ($_.Exception.GetBaseException() -isnot [IO.InvalidDataException]) { throw }
}
$sync = [Kwb.Core.StorySync]::new($roots[1])
Test-StageSave '다시 저장' $false
$current.Invoke($null,@($hostRoot))
'PASS Workbench 기록 검증 · 단독 수정 뒤 차단 및 재저장 뒤 정상'
$work.FullName
