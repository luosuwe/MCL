param(
    [string]$ProcessName = "MCL",
    [string]$WindowTitle = "MCL - Minecraft Launcher",
    [Parameter(Mandatory = $true)][string]$Name,
    [int]$Index = 0
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$proc = Get-Process -Name $ProcessName -ErrorAction SilentlyContinue |
    Where-Object { $_.MainWindowTitle -eq $WindowTitle } | Select-Object -First 1
if (-not $proc) { throw "Window not found: $ProcessName / $WindowTitle" }
$root = [System.Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
$buttonType = [System.Windows.Automation.ControlType]::Button
$nameCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::NameProperty, $Name)
$typeCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ControlTypeProperty, $buttonType)
$condition = New-Object System.Windows.Automation.AndCondition($nameCondition, $typeCondition)
$elements = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
if ($elements.Count -le $Index) { throw "Button not found: $Name [$Index] (found $($elements.Count))" }
$element = $elements.Item($Index)
$invoke = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
$invoke.Invoke()
Write-Output "Invoked button '$Name' [$Index]"
