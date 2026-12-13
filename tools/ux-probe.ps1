<#
.SYNOPSIS
開いている Unity の画面を、外から見て操作する（使いやすさを確かめるための道具）。

.DESCRIPTION
Scene ビュー（左）とケーブル生成ウィンドウ（右）を 1 枚に並べた画像を返し、その画像の座標で操作を受け取る。
本物のマウスカーソルは動かさず、キーも押さない。受け口は Assets/CableGeneratorDev/Demo/Editor/UxProbe.cs。

  shot                    今の画面を撮る
  click X Y               その位置をクリックする
  hover X Y               その位置にマウスを乗せる（押さない）
  drag X1 Y1 X2 Y2        押したまま動かして離す（スライダーなど）
  type "文字"             直前にクリックした入力欄の中身を、この文字に置き換える
  scroll X Y 量           その位置でホイールを回す（正で下へ。3 で 1 目盛りほど）
  view orbit 横 縦        3D の視点を回す（度）
  view zoom 倍率          寄る（2 で 2 倍に寄る、0.5 で引く）
  view pan 横 縦          視点を平行に動かす（メートル。画面の右と上が正）
  select 番号             直前にクリックしたドロップダウンから選ぶ
  select 分類 番号        分類（▶ の付いた項目）のあるドロップダウンで、分類の中から選ぶ
  dialog "ボタンの名前"   開いているダイアログのボタンを押す

どの操作も、終わったあとの画面の画像（PNG の場所）を返す。座標は、その画像の左上を (0, 0) とした画素。
#>
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

if ($args.Count -eq 0) {
    Get-Help $PSCommandPath -Full | Out-String | Write-Host
    exit 1
}

$list = @($args | ForEach-Object { "$_" })
# reset・status・nomark・refresh・lang は進行役だけが使う
$admin = $false
if ($list[0] -eq 'admin') {
    $admin = $true
    $list = @($list | Select-Object -Skip 1)
}
$cmd = $list[0]
if (-not $admin -and ($cmd -eq 'reset' -or $cmd -eq 'status' -or $cmd -eq 'nomark' -or $cmd -eq 'refresh' -or $cmd -eq 'lang')) {
    Write-Host "分からない命令です: $cmd"
    exit 1
}
$rest = @($list | Select-Object -Skip 1)

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$temp = Join-Path $repo 'Temp'
# 受け口は 1 秒ごとに印のファイルを書く。先頭の語が、今の受け口の印
$alive = Join-Path $temp 'ux-alive.txt'
if (-not (Test-Path -LiteralPath $alive) -or ((Get-Date) - (Get-Item -LiteralPath $alive).LastWriteTime).TotalSeconds -gt 10) {
    Write-Host '応答がありません（Unity が開いていないか、止まっています）。'
    exit 1
}
$generation = ((Get-Content -LiteralPath $alive -Raw) -split ' ')[0]
$cmdFile = Join-Path $temp "ux-in-$generation.json"
$resultFile = Join-Path $temp 'ux-result.json'

$id = [guid]::NewGuid().ToString('N')
$json = [ordered]@{ id = $id; cmd = $cmd; args = $rest } | ConvertTo-Json -Compress
Remove-Item -LiteralPath $resultFile -ErrorAction SilentlyContinue
[System.IO.File]::WriteAllText("$cmdFile.tmp", $json, (New-Object System.Text.UTF8Encoding($false)))
Move-Item -LiteralPath "$cmdFile.tmp" -Destination $cmdFile -Force

$limit = (Get-Date).AddSeconds(180)
$result = $null
while ((Get-Date) -lt $limit) {
    if (Test-Path -LiteralPath $resultFile) {
        try {
            $read = Get-Content -LiteralPath $resultFile -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($read.id -eq $id) { $result = $read; break }
        } catch { }
    }
    Start-Sleep -Milliseconds 100
}
if (-not $result) {
    Write-Host '応答がありません（Unity が開いていないか、止まっています）。'
    exit 1
}

if ($result.message) { Write-Host $result.message }
if ($result.dialog) {
    Write-Host '--- ダイアログ ---'
    Write-Host $result.dialog
    Write-Host ('ボタン: ' + (($result.buttons | ForEach-Object { "「$_」" }) -join ' '))
}
if ($result.menu) {
    Write-Host '--- 一覧 ---'
    $result.menu | ForEach-Object { Write-Host $_ }
}
if ($result.image) { Write-Host "画像: $($result.image)" }
if (-not $admin) { Write-Host "残りの操作: $($result.stepsLeft) 回" }
if (-not $result.ok) { exit 2 }
exit 0
