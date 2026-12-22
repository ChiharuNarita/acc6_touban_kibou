# マニュアルの PDF を作る（build_manual.py で HTML を作り、Edge で印刷して wwwroot/docs に置く）
param([switch]$NoCopy)
$d = $PSScriptRoot
$edge = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
$out = Join-Path $env:TEMP 'claude\manualpdf'
New-Item -ItemType Directory -Force $out | Out-Null
py -I (Join-Path $d 'build_manual.py')
foreach ($k in 'user', 'admin') {
  $src = ([Uri](Join-Path $d "manual_$k.html")).AbsoluteUri
  Start-Process -FilePath $edge -ArgumentList @('--headless=new', '--disable-gpu', '--no-pdf-header-footer', "--user-data-dir=$out\profile", "--print-to-pdf=$out\manual_$k.pdf", $src) -Wait -WindowStyle Hidden
  $b = [IO.File]::ReadAllText("$out\manual_$k.pdf", [Text.Encoding]::GetEncoding(28591))
  "$k : " + ([regex]::Matches($b, '/Type\s*/Page[^s]')).Count + ' pages'
}
if (-not $NoCopy) {
  $docs = Join-Path $d '..\acc6_touban_kibou\wwwroot\docs'
  Copy-Item "$out\manual_user.pdf" (Join-Path $docs 'PFtoubanKibou_manual.pdf') -Force
  Copy-Item "$out\manual_admin.pdf" (Join-Path $docs 'PFtoubanKibou_admin_manual.pdf') -Force
  'copied to wwwroot/docs'
}
