# Temporary. Starts a Firm sprint against three stand-in apps and writes down
# what happens to each. Uses its own data folder.
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force shots, "$env:TEMP\apps", "$env:TEMP\try" | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Make($name, $body) {
  $src = "using System; using System.Windows.Forms; class P : Form { bool stay = $body; protected override void OnFormClosing(FormClosingEventArgs e) { if (stay) { e.Cancel = true; Hide(); } base.OnFormClosing(e); } [STAThread] static void Main() { Application.Run(new P { Text = `"$name`", Width = 300, Height = 160, StartPosition = FormStartPosition.Manual }); } }"
  Add-Type -TypeDefinition $src -OutputType WindowsApplication -OutputAssembly "$env:TEMP\apps\$name.exe" -ReferencedAssemblies System.Windows.Forms, System.Drawing
}
Make 'PoliteApp' 'false'; Make 'TrayApp' 'true'; Make 'BystanderApp' 'false'
function Shot($n) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($i); $g.CopyFromScreen(0,0,0,0,$i.Size); $i.Save("$pwd\shots\$n.png")
}
$now = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
$apps = 'PoliteApp','TrayApp' | ForEach-Object { "{`"name`":`"$_`",`"programs`":[`"$($_.ToLower())`"],`"icon`":`"`"}" }
$json = "{`"schema`":1,`"terms_accepted`":`"linux-preview-1`",`"welcomed`":true,`"theme`":`"THEME`",`"blocked_apps`":[$($apps -join ',')],`"active_sprint`":{`"started`":`"$now`",`"planned_minutes`":25,`"shield`":`"firm`",`"last_seen`":`"$now`"}}"
[IO.File]::WriteAllText("$env:TEMP\try\settings.json", $json.Replace('THEME','dark'))
$p = @{}
foreach ($n in 'PoliteApp','TrayApp','BystanderApp') { $p[$n] = Start-Process "$env:TEMP\apps\$n.exe" -PassThru }
Start-Sleep 2
$t = [Diagnostics.Stopwatch]::StartNew()
$b = Start-Process "$pwd\LinuxApp\target\release\basalt.exe" -ArgumentList '--data-dir', "$env:TEMP\try" -PassThru
$gone = @{}; $shots = @(6, 14, 27); $log = @()
while ($t.Elapsed.TotalSeconds -lt 34) {
  foreach ($n in $p.Keys) { if (-not $gone[$n] -and $p[$n].HasExited) { $gone[$n] = $true; $log += "$n gone after $([int]$t.Elapsed.TotalSeconds) s" } }
  if ($shots.Count -and $t.Elapsed.TotalSeconds -ge $shots[0]) { Shot "sprint-$($shots[0])s"; $shots = @($shots | Select-Object -Skip 1) }
  Start-Sleep -Milliseconds 250
}
foreach ($n in $p.Keys) { if (-not $gone[$n]) { $log += "$n still open at the end" } }
$log += "basalt running: $(-not $b.HasExited)"
$log += "memory: $([int]((Get-Process -Id $b.Id).WorkingSet64/1MB)) MB, processor time: $((Get-Process -Id $b.Id).TotalProcessorTime.TotalSeconds) s"
function Cpu($what) { $a = (Get-Process -Id $b.Id).TotalProcessorTime.TotalSeconds; Start-Sleep 8; $z = (Get-Process -Id $b.Id).TotalProcessorTime.TotalSeconds; "$what uses $([math]::Round(($z-$a)/8*100)) percent of one core" }
$log += Cpu 'a sprint on screen'
Copy-Item "$env:TEMP\try\settings.json" shots\after.json
# A second copy must refuse to open. Its message is a window, so close it after.
$two = Start-Process "$pwd\LinuxApp\target\release\basalt.exe" -ArgumentList '--data-dir', "$env:TEMP\try" -PassThru
Start-Sleep 3; Shot 'second-copy'; if (-not $two.HasExited) { Stop-Process -Id $two.Id }
Stop-Process -Id $b.Id; Start-Sleep 1
# Idle, light, small.
Remove-Item "$env:TEMP\try\*"
[IO.File]::WriteAllText("$env:TEMP\try\settings.json", "{`"schema`":1,`"terms_accepted`":`"linux-preview-1`",`"welcomed`":true,`"theme`":`"light`"}")
$b = Start-Process "$pwd\LinuxApp\target\release\basalt.exe" -ArgumentList '--data-dir', "$env:TEMP\try" -PassThru
Start-Sleep 5; Shot 'today-light'; $log += Cpu 'idle on screen'
$sh = New-Object -ComObject WScript.Shell; [void]$sh.AppActivate($b.Id)
[System.Windows.Forms.SendKeys]::SendWait('^2'); Start-Sleep 2; Shot 'page-2'
[System.Windows.Forms.SendKeys]::SendWait('^4'); Start-Sleep 2; Shot 'page-4'
$sh2 = New-Object -ComObject Shell.Application; $sh2.MinimizeAll(); Start-Sleep 2; $log += Cpu 'minimised'
Stop-Process -Id $b.Id
if (Test-Path "$env:APPDATA\Basalt Preview") { $log += 'PROBLEM: wrote outside its test folder' }
if (Test-Path "$env:APPDATA\FlowShield") { $log += 'PROBLEM: touched the installed app folder' }
$log | Out-File -Encoding utf8 shots\log.txt
