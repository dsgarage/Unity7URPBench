# 作業コピー C:\Users\dsgar\U7C を指定のブランチの先頭にそろえる。ビルド専用のコピーで、ここからはコミットしない。
# 初回は cs_common.ps1 がまだ無いので、このスクリプトは単体で動くようにしてある(scp で好きな場所に送って実行する)。
param([Parameter(Mandatory = $true)][string]$Ref)

[Console]::OutputEncoding = [Text.Encoding]::UTF8
$Root = 'C:\Users\dsgar\U7C'
$Url = 'https://github.com/dsgarage/Unity7URPBench.git'

if (-not (Test-Path (Join-Path $Root '.git'))) {
    git clone $Url $Root
    if ($LASTEXITCODE -ne 0) { Write-Host "[CsSync] clone failed (exit=$LASTEXITCODE)"; exit 1 }
}
git -C $Root fetch origin
if ($LASTEXITCODE -ne 0) { Write-Host "[CsSync] fetch failed (exit=$LASTEXITCODE)"; exit 1 }
git -C $Root checkout -f --detach "origin/$Ref"
if ($LASTEXITCODE -ne 0) { Write-Host "[CsSync] checkout failed: origin/$Ref (exit=$LASTEXITCODE)"; exit 1 }
$head = (git -C $Root rev-parse HEAD)
Write-Host "[CsSync] ref=$Ref HEAD=$head"
