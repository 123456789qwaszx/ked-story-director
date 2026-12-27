param([Parameter(Mandatory)][string]$Directory)
$ErrorActionPreference = 'Stop'
$deps = Get-Content -LiteralPath (Join-Path $Directory 'StoryDirector.deps.json') -Raw | ConvertFrom-Json -AsHashtable
$target = $deps.targets[$deps.runtimeTarget.name]
$app = @($target.Keys | Where-Object { $_ -like 'StoryDirector/*' })
if ($app.Count -ne 1) { throw 'StoryDirector target missing or ambiguous' }
$version = $target[$app[0]].dependencies['Ked.AssetKeys']
$key = "Ked.AssetKeys/$version"
if (!$version -or !$deps.libraries.Contains($key) -or !$target[$key].runtime.Contains('Ked.AssetKeys.dll')) {
    throw "StoryDirector runtime dependency missing: $key"
}
$expected = (Get-FileHash "$PSScriptRoot/../lib/Ked.AssetKeys/Ked.AssetKeys.dll").Hash
if ((Get-FileHash -LiteralPath (Join-Path $Directory 'Ked.AssetKeys.dll')).Hash -ne $expected) {
    throw 'Ked.AssetKeys.dll differs from the pinned assembly'
}
"PASS $Directory $key $expected"
