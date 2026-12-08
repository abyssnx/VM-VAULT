# UI smoke helper (UI Automation). Drives a running VM Vault window and captures screenshots.
# Usage: . .\tools\ui-smoke.ps1 ; Find-VV ; Set-VVText ... ; Invoke-VV "Desbloquear" ; Save-VVShot out.png
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class W { [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
 [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L,T,R,B; } }
"@
$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]

function Find-VV([string]$title = "VM Vault") {
    $p = Get-Process VMVault -ErrorAction Stop | Select-Object -First 1
    $cond = New-Object System.Windows.Automation.PropertyCondition($AE::ProcessIdProperty, $p.Id)
    $wins = $AE::RootElement.FindAll($TS::Children, $cond)
    $script:Win = $wins | Where-Object { $_.Current.Name -like "*$title*" } | Select-Object -First 1
    if (-not $script:Win) { $script:Win = $wins | Select-Object -First 1 }
    $script:Win
}

function Get-VVAll { $script:Win.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) }

function Set-VVPassword([int]$index, [string]$value) {
    $pw = Get-VVAll | Where-Object { $_.Current.IsPassword }
    $e = @($pw)[$index]; $e.SetFocus()
    [System.Windows.Forms.SendKeys]::SendWait($value)
}

function Set-VVText([string]$name, [string]$value) {
    $e = Get-VVAll | Where-Object { $_.Current.Name -eq $name -and $_.Current.ControlType.ProgrammaticName -eq "ControlType.Edit" } | Select-Object -First 1
    $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}

function Invoke-VV([string]$name) {
    $e = Get-VVAll | Where-Object { $_.Current.Name -eq $name -and ($_.Current.ControlType.ProgrammaticName -in "ControlType.Button","ControlType.ListItem","ControlType.TabItem","ControlType.MenuItem") } | Select-Object -First 1
    if (-not $e) { throw "No encontrado: $name" }
    $pat = $null
    if ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat)) { $pat.Invoke() }
    elseif ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) { $pat.Select() }
}

function Save-VVShot([string]$path) {
    $h = [IntPtr][int]$script:Win.Current.NativeWindowHandle; if ($h -eq [IntPtr]::Zero) { $h = (Get-Process VMVault).MainWindowHandle }
    [W]::SetForegroundWindow($h) | Out-Null; Start-Sleep -Milliseconds 600
    $r = New-Object W+RECT; [W]::GetWindowRect($h, [ref]$r) | Out-Null
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size); $bmp.Save($path); $g.Dispose(); $bmp.Dispose()
    $path
}

