# Registers a daily Windows task that runs the whole suite on LOCAL B.
#   .\register_nightly.ps1              every day at 02:00
#   .\register_nightly.ps1 -At 23:30
#   .\register_nightly.ps1 -Remove
param([string]$At = '02:00', [switch]$Remove)

$name = 'CafeHub E2E nightly'
if ($Remove) { Unregister-ScheduledTask -TaskName $name -Confirm:$false; Write-Host 'removed'; return }

$run = Join-Path $PSScriptRoot 'run_e2e.ps1'
$action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$run`"" -WorkingDirectory $PSScriptRoot
$trigger = New-ScheduledTaskTrigger -Daily -At $At
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 1) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Force | Out-Null
Get-ScheduledTask -TaskName $name | Get-ScheduledTaskInfo | Select-Object TaskName, NextRunTime
