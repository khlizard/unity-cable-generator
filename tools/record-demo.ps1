<#
.SYNOPSIS
紹介動画のカットを、Unity を自動で操作しながら録画する。

.DESCRIPTION
このリポジトリを Unity で開き（開いていなければ起動する）、Assets/CableGeneratorDev/Demo の演出スクリプトに
カットの番号を伝えて、その間の画面を ffmpeg で録画する。カーソルも映る。

録画する範囲は、主画面の左上から 1920×1080。Unity の窓は、演出スクリプトがこの範囲に合わせる。
録画中は本物のマウスカーソルが動くので、マウスとキーボードに触れないこと。
やめるときは Esc を押すか、マウスを動かす。

出力は promo/video/recordings/cutNN_日時.mp4。撮り直しても、前のファイルは消さない。
コンテは promo/video/storyboard.md。

.EXAMPLE
pwsh tools/record-demo.ps1 -Cut 4

.EXAMPLE
pwsh tools/record-demo.ps1 -All

.EXAMPLE
pwsh tools/record-demo.ps1 -Cut 2 -NoRecord    # 録画せずに動きだけ確かめる
#>
param(
    # 撮るカットの番号（1〜12）
    [int]$Cut = 0,
    # 全カットを順に撮る
    [switch]$All,
    # 撮影用のシーンを作り直す（DemoSceneBuilder.cs を直したあとに使う）
    [switch]$BuildScene,
    # 録画せずに、操作だけを実行する
    [switch]$NoRecord,
    [int]$Fps = 30,
    # Unity.exe の場所（省くと、ProjectSettings の版から Unity Hub の既定の場所を探す）
    [string]$UnityPath = ''
)

$ErrorActionPreference = 'Stop'

$CUT_COUNT = 12
# 録画する範囲。演出スクリプト（DemoDirector.cs）の FRAME_* と同じ値にする
$FRAME_X = 0
$FRAME_Y = 0
$FRAME_WIDTH = 1920
$FRAME_HEIGHT = 1080

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$temp = Join-Path $repo 'Temp'
$alive = Join-Path $temp 'demo-alive.txt'
$cutFile = Join-Path $temp 'demo-cut.txt'
$ready = Join-Path $temp 'demo-ready.txt'
$go = Join-Path $temp 'demo-go.txt'
$done = Join-Path $temp 'demo-done.txt'
$outDir = Join-Path $repo 'promo\video\recordings'

if ($BuildScene) { $cuts = @() }
elseif ($All) { $cuts = 1..$CUT_COUNT }
elseif ($Cut -ge 1 -and $Cut -le $CUT_COUNT) { $cuts = @($Cut) }
else { throw "-Cut に 1〜$CUT_COUNT を指定するか、-All を付けてください。" }

$ffmpeg = $null
if (-not $NoRecord) {
    $command = Get-Command ffmpeg -ErrorAction SilentlyContinue
    if (-not $command) { throw 'ffmpeg が見つかりません。PATH に入れてください。' }
    $ffmpeg = $command.Source
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}

# 演出スクリプトは 0.25 秒ごとに印のファイルを書く。新しければ、Unity は合図を受け取れる
function Test-UnityAlive {
    if (-not (Test-Path -LiteralPath $alive)) { return $false }
    return ((Get-Date) - (Get-Item -LiteralPath $alive).LastWriteTime).TotalSeconds -lt 3
}

function Wait-File {
    param([string[]]$Paths, [int]$TimeoutSeconds)
    $limit = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $limit) {
        foreach ($path in $Paths) {
            if (Test-Path -LiteralPath $path) { return $path }
        }
        Start-Sleep -Milliseconds 100
    }
    return $null
}

# ---------- Unity を用意する ----------

if (-not (Test-UnityAlive)) {
    if (-not $UnityPath) {
        $versionLine = Get-Content -LiteralPath (Join-Path $repo 'ProjectSettings\ProjectVersion.txt') | Where-Object { $_ -match '^m_EditorVersion:' } | Select-Object -First 1
        $version = ($versionLine -split ':')[1].Trim()
        $UnityPath = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
    }
    if (-not (Test-Path -LiteralPath $UnityPath)) { throw "Unity が見つかりません: $UnityPath（-UnityPath で指定してください）" }
    $opened = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object {
        $_.CommandLine -and $_.CommandLine -notmatch '-batch[mM]ode' -and
        ($_.CommandLine -replace '/', '\').ToLowerInvariant().Contains($repo.ToLowerInvariant())
    }
    if (-not $opened) {
        Write-Host 'Unity を起動します…'
        Start-Process -FilePath $UnityPath -ArgumentList @('-projectPath', "`"$repo`"")
    }
    Write-Host 'Unity の準備を待っています…'
    $limit = (Get-Date).AddMinutes(8)
    while (-not (Test-UnityAlive)) {
        if ((Get-Date) -gt $limit) { throw 'Unity の準備ができません（コンパイルエラーや、開いたままのダイアログが無いか確かめてください）。' }
        Start-Sleep -Seconds 1
    }
    # 起動直後は、窓の並びがまだ落ち着いていない
    Start-Sleep -Seconds 5
}

if ($BuildScene) {
    Remove-Item -LiteralPath $done -ErrorAction SilentlyContinue
    Set-Content -LiteralPath $cutFile -Value 'build' -NoNewline
    $hit = Wait-File -Paths @($done) -TimeoutSeconds 300
    $result = if ($hit) { (Get-Content -LiteralPath $done -Raw).Trim() } else { '応答がありません' }
    if ($result -ne 'ok') { throw "シーンを作り直せませんでした: $result" }
    Write-Host 'シーンを作り直しました。'
    exit 0
}

# ---------- 撮る ----------

$results = @()
foreach ($number in $cuts) {
    Write-Host ''
    Write-Host ("カット {0}：マウスとキーボードから手を離してください（Esc かマウスを動かすと中断）" -f $number)
    foreach ($count in 3..1) {
        Write-Host "  $count"
        Start-Sleep -Seconds 1
    }

    Remove-Item -LiteralPath $ready, $go, $done -ErrorAction SilentlyContinue
    Set-Content -LiteralPath $cutFile -Value $number -NoNewline

    # 演出スクリプトが、カットの始まりの状態を作り終えるまで待つ
    $hit = Wait-File -Paths @($ready, $done) -TimeoutSeconds 300
    if ($hit -ne $ready) {
        $reason = if ($hit) { (Get-Content -LiteralPath $done -Raw) } else { '準備が終わりません' }
        Write-Host "  撮れませんでした: $reason"
        $results += [pscustomobject]@{ Cut = $number; Result = $reason; File = '' }
        break
    }

    $process = $null
    $file = ''
    if (-not $NoRecord) {
        $file = Join-Path $outDir ('cut{0:00}_{1}.mp4' -f $number, (Get-Date -Format 'yyyyMMdd_HHmmss'))
        $info = New-Object System.Diagnostics.ProcessStartInfo
        $info.FileName = $ffmpeg
        $info.Arguments = "-y -loglevel error -f gdigrab -framerate $Fps -draw_mouse 1 -offset_x $FRAME_X -offset_y $FRAME_Y " +
            "-video_size ${FRAME_WIDTH}x${FRAME_HEIGHT} -i desktop -c:v libx264 -preset veryfast -crf 18 -pix_fmt yuv420p `"$file`""
        $info.UseShellExecute = $false
        $info.RedirectStandardInput = $true
        $process = [System.Diagnostics.Process]::Start($info)
        # ffmpeg が録り始めるまでの間
        Start-Sleep -Milliseconds 1200
    }
    Set-Content -LiteralPath $go -Value 'go' -NoNewline

    $hit = Wait-File -Paths @($done) -TimeoutSeconds 600
    $result = if ($hit) { (Get-Content -LiteralPath $done -Raw).Trim() } else { '終わりの合図が来ません' }

    if ($process) {
        Start-Sleep -Milliseconds 300
        # q を送ると、ffmpeg はファイルを閉じて終わる
        $process.StandardInput.Write('q')
        $process.StandardInput.Flush()
        if (-not $process.WaitForExit(15000)) { $process.Kill() }
    }

    Write-Host "  結果: $result"
    if ($file) { Write-Host "  $file" }
    $results += [pscustomobject]@{ Cut = $number; Result = $result; File = $file }
    if ($result -ne 'ok') { break }
}

Write-Host ''
$results | Format-Table -AutoSize | Out-Host
if ($results | Where-Object { $_.Result -ne 'ok' }) { exit 1 }
exit 0
