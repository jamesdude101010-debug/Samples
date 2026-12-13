# GUI smoke test through Windows UI Automation (built into Windows; no extra packages).
# Dot-sourced by ci-smoke.ps1. It clicks real controls in the running application from outside the process.

function Find-Element($scope, [string]$automationId, [int]$seconds = 10) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $automationId)
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        $found = $scope.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $found) { return $found }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Invoke-Element($element) {
    $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 400
}

# Saves a picture of the screen area occupied by the window. Anything covering the window is captured too,
# so look at the pictures. A failed capture makes the run INCOMPLETE.
function Save-WindowPicture($window, [string]$folder, [string]$name) {
    try {
        New-Item -ItemType Directory -Force -Path $folder | Out-Null
        Start-Sleep -Milliseconds 500
        $box = $window.Current.BoundingRectangle
        $bitmap = New-Object System.Drawing.Bitmap([int]$box.Width, [int]$box.Height)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CopyFromScreen([int]$box.X, [int]$box.Y, 0, 0, $bitmap.Size)
            $bitmap.Save((Join-Parts $folder "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $graphics.Dispose(); $bitmap.Dispose() }
        Add-Result 'PASS' 'GUI screenshot' "$name.png captured from the screen (content needs a visual check)"
    }
    catch { Add-Skip 'GUI screenshot' "$name not captured: $($_.Exception.Message)" }
}

# Returns $true when the window was closed through UI Automation.
function Invoke-GuiSmoke($process, [string]$dataFolder, [string]$expectedDocument, [string]$pictures) {
    Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
    # Without this, window coordinates and screen pixels differ on a scaled display.
    Add-Type -Namespace PocketPdfSmoke -Name Native -MemberDefinition '[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDPIAware();'
    $null = [PocketPdfSmoke.Native]::SetProcessDPIAware()
    $window = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $null = Test-Step ($window.Current.Name -eq 'PocketPDF') 'GUI title' "Window title is '$($window.Current.Name)'" 7
    $box = $window.Current.BoundingRectangle
    $null = Test-Step (-not $window.Current.IsOffscreen -and $box.Width -gt 400 -and $box.Height -gt 300) 'GUI visible' ("Window is on screen, {0:0} x {1:0} pixels" -f $box.Width, $box.Height) 7
    $null = Test-Step ($null -ne (Find-Element $window 'MainMenu')) 'GUI menu' 'Main menu exists' 7

    $pages = 'Home', 'AllTools', 'EditPdf', 'OrganizePages', 'CombineFiles', 'ExportPdf', 'ScanOcr', 'FillSign', 'Comment', 'ProtectPdf', 'Redact', 'CompareFiles', 'BatchTools', 'Settings'
    $missing = @($pages | Where-Object { $null -eq (Find-Element $window "Nav_$_" 3) })
    Assert-Step ($missing.Count -eq 0) 'GUI navigation' "All $($pages.Count) navigation buttons exist $($missing -join ', ')" 7

    foreach ($id in 'ToolbarOpen', 'HomeOpenFile') {
        $button = Find-Element $window $id
        $null = Test-Step ($null -ne $button -and $button.Current.IsEnabled) 'GUI Open File' "$id button exists and is enabled (not clicked: the file dialog is a manual check)" 7
    }
    $null = Test-Step ($null -ne (Find-Element $window 'Page_Home')) 'GUI workspace' 'Home page is shown in the workspace' 7
    Save-WindowPicture $window $pictures '1-home'

    Invoke-Element (Find-Element $window 'Nav_EditPdf')
    $null = Test-Step ($null -ne (Find-Element $window 'Page_Tool')) 'GUI tool page' 'Clicking Edit PDF shows its status page' 7
    Save-WindowPicture $window $pictures '2-tool-page'

    Invoke-Element (Find-Element $window 'Nav_Settings')
    Assert-Step ($null -ne (Find-Element $window 'Page_Settings')) 'GUI settings' 'Clicking Settings opens the Settings page' 7
    $radios = @('ThemeSystem', 'ThemeLight', 'ThemeDark' | ForEach-Object { Find-Element $window $_ })
    Assert-Step (@($radios | Where-Object { $null -ne $_ }).Count -eq 3) 'GUI theme controls' 'The three theme options exist' 7
    $radios[2].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $saved = $false
    foreach ($attempt in 1..20) {
        $settingsFile = Join-Parts $dataFolder 'settings.json'
        if ((Test-Path -LiteralPath $settingsFile) -and (Get-Content -LiteralPath $settingsFile -Raw) -match '"Theme":\s*"Dark"') { $saved = $true; break }
        Start-Sleep -Milliseconds 250
    }
    $null = Test-Step $saved 'GUI theme change' 'Selecting Dark saved the Dark theme (colours themselves need a visual check)' 7
    Save-WindowPicture $window $pictures '3-settings-dark'

    Invoke-Element (Find-Element $window 'Nav_Home')
    $recent = Find-Element $window 'RecentOpen'
    Assert-Step ($null -ne $recent) 'GUI recent list' 'The seeded recent document is listed' 7
    Invoke-Element $recent
    $page = Find-Element $window 'Page_Document'
    $named = $null
    if ($null -ne $page) {
        $byName = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $expectedDocument)
        $named = $page.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $byName)
    }
    $null = Test-Step ($null -ne $named) 'GUI document tab' "Clicking the recent entry opened the document page for $expectedDocument" 7
    Save-WindowPicture $window $pictures '4-document-tab'

    $window.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    return $true
}
