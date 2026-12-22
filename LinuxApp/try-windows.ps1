# Temporary: what drawing costs without a graphics card.
New-Item -ItemType Directory -Force shots, "$env:TEMP\try" | Out-Null
$log = @()
$exe = "$pwd\LinuxApp\target\release\basalt.exe"
$env:BASALT_FRAMES = "$env:TEMP\frames.txt"
function Measure-It($name, $sprint) {
  Remove-Item "$env:TEMP\try\*" -Force
  $now = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
  $live = if ($sprint) { ",`"active_sprint`":{`"started`":`"$now`",`"planned_minutes`":25,`"shield`":`"firm`",`"last_seen`":`"$now`"}" } else { '' }
  [IO.File]::WriteAllText("$env:TEMP\try\settings.json", "{`"schema`":1,`"terms_accepted`":`"linux-preview-1`",`"welcomed`":true$live}")
  $b = Start-Process $exe -ArgumentList '--data-dir', "$env:TEMP\try" -PassThru
  Start-Sleep 5
  $f1 = [int](Get-Content $env:BASALT_FRAMES).Split(' ')[0]; $a = (Get-Process -Id $b.Id)
  $t1 = $a.TotalProcessorTime.TotalSeconds; $th = $a.Threads.Count
  Start-Sleep 8
  $text = Get-Content $env:BASALT_FRAMES; $f2 = [int]$text.Split(' ')[0]
  $t2 = (Get-Process -Id $b.Id).TotalProcessorTime.TotalSeconds
  $script:log += "$name sprint=$sprint frames=$($f2-$f1) cpu=$([math]::Round($t2-$t1,2))s threads=$th :: $($text.Substring($text.IndexOf(' ')))"
  Stop-Process -Id $b.Id; Start-Sleep 1
}
foreach ($s in $true, $false) {
  Measure-It 'default' $s
  $env:WGPU_BACKEND = 'dx12'; Measure-It 'dx12' $s
  $env:BASALT_PRESENT = 'now'; Measure-It 'dx12-now' $s
  $env:BASALT_PRESENT = 'one'; Measure-It 'dx12-one' $s
  $env:BASALT_PRESENT = ''; $env:WGPU_BACKEND = 'gl'; Measure-It 'gl' $s
  $env:WGPU_BACKEND = 'vulkan'; Measure-It 'vulkan' $s
  Remove-Item Env:WGPU_BACKEND, Env:BASALT_PRESENT -ErrorAction SilentlyContinue
}
$log | Out-File -Encoding utf8 shots\log.txt
