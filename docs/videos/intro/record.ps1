<#
Captures the views of the introduction film with the examples that come with the program, in the dark theme.
pwsh docs\videos\intro\record.ps1 -Exe <folder>\AnWa-Pipe.exe -Language de
Three clicks need the real mouse; do not touch the mouse meanwhile.
#>
param([Parameter(Mandatory)][string]$Exe, [ValidateSet('de', 'en')][string]$Language = 'de', [string]$Work = "$PSScriptRoot\..\..\..\dist\videos\work")
. "$PSScriptRoot\..\program.ps1"
$w = $words[$Language]
$t = @{
    de = @{ Drawings = 'Zeichnungen'; Parts = 'Stückliste'; Elbow = 'Winkel 45° 50 mm: Rechts'; Right = 'Um 15° im Uhrzeigersinn drehen'; Insert = 'Teil einsetzen'; Fixed = 'Befestigt an'; Clip = 'Rohrschelle 50 mm'; Cutting = 'Zuschnittliste'; Split = 'Rohraufteilung'; Heat = 'Wärmepumpe Silverline'; New = 'Neu mit KI'; Prices = 'Preise aktualisieren'; Measure = 'Gemessene Maße eingeben' }
    en = @{ Drawings = 'Drawings'; Parts = 'Parts list'; Elbow = 'Elbow 45° 50 mm: Right'; Right = 'Turn by 15° clockwise'; Insert = 'Insert a part'; Fixed = 'Screwed to'; Clip = 'Pipe clip 50 mm'; Cutting = 'Cutting list'; Split = 'Pipe distribution'; Heat = 'Heat pump Silverline'; New = 'New with AI'; Prices = 'Update prices'; Measure = 'Enter measured dimensions' }
}[$Language]
$folder = @{ de = 'intro'; en = 'intro-en' }[$Language]

# The rows of the box have no name of their own, only the text inside them has.
function Add-Part([string]$name) {
    $box = Find-Element $t.Insert 'ComboBox'
    (Get-Pattern $box ExpandCollapse).Expand()
    Start-Sleep -Milliseconds 800
    $row = $box.FindFirst($script:Inside, (Get-Condition $script:AE::NameProperty $name))
    while ($row.Current.ClassName -ne 'ListBoxItem') { $row = [Windows.Automation.TreeWalker]::RawViewWalker.GetParent($row) }
    (Get-Pattern $row SelectionItem).Select()
}
function Select-Match([string]$pattern) {
    $row = $script:main.FindAll($script:Inside, (Get-Condition $script:AE::ClassNameProperty 'ListBoxItem')) | Where-Object { $_.Current.Name -match $pattern } | Select-Object -First 1
    if (!$row) { throw "No row: $pattern" }
    (Get-Pattern $row SelectionItem).Select()
    Start-Sleep 1
}

try {
    Start-Program $Language 'dark' $folder
    Save-Point 'auto' $w.Auto 'Button'
    foreach ($tab in 'Purchase', 'Library') { Save-Point $tab.ToLower() $w[$tab] 'TabItem' }
    Save-Point 'drawings' $t.Drawings 'TabItem'

    # Pool, devices and the list of problems
    Open-Example $w.Pool
    Save-Still 'pool'
    Open-Example $w.Room
    Save-Still 'plain'
    Select-Row 'BADU Magic II 6'
    Save-Still 'device'
    Invoke-Button $w.Turn
    Start-Sleep 1
    Save-Still 'turned'
    Invoke-Button $w.Undo

    # A pipe clip at the wall
    Select-Row ($w.Run -replace '3', '1')
    Select-Match '^2: '
    Add-Part $t.Clip
    Start-Sleep 1
    Set-Scroll 70
    Save-Point 'm-clip' $t.Fixed 'ComboBox'
    Save-Still 'clip'
    Open-Example $w.Room

    # Two connections and building by hand
    Select-Row $w.Run
    Invoke-Button $w.Delete
    Invoke-Click 585 653
    Invoke-Click 702 663
    Save-Still 'two'
    Open-Example $w.Room
    Select-Row $w.Run
    Invoke-Button $w.Delete
    Invoke-Click 585 653
    Invoke-Button $w.Pipe
    Save-Still 'attach'
    Save-Point 'elbow' $t.Elbow 'Button'
    Invoke-Button $t.Elbow
    Invoke-Button $t.Right
    Save-Still 'slant'
    Open-Example $w.Room

    # Automatic laying and its variants
    Invoke-Button $w.Auto
    (Get-Pattern (Find-Window $w.Auto) Transform).Resize(1440, 900)
    $accept = Find-Element $w.Accept 'Button'
    foreach ($try in 1..60) { if ($accept.Current.IsEnabled) { break }; Start-Sleep -Milliseconds 500 }
    Start-Sleep 2
    Save-Point 'accept' $w.Accept 'Button' 0 $w.Auto
    Save-Still 'variants' $w.Auto
    Invoke-Button $w.Accept
    Start-Sleep 2
    Save-Still 'laid'
    Select-Tab $w.Flow
    Save-Still 'flow'
    Select-Tab $t.Parts
    Save-Still 'pieces'

    Select-Tab $w.Purchase
    Start-Sleep 1
    Save-Point 'cutting' $t.Cutting 'ListBoxItem'
    Save-Still 'shopping'
    Select-Row $t.Cutting
    Save-Still 'cutting'
    Select-Row $t.Split
    Save-Still 'split'
    Select-Tab $t.Drawings
    Start-Sleep 3
    Save-Still 'drawings'

    Select-Tab $w.Library
    Set-Field $w.Search $w.Device
    Start-Sleep 1
    Select-Match $w.Device
    Save-Point 'new' $t.New 'Button'
    Save-Point 'prices' $t.Prices 'Button'
    Save-Point 'measure' $t.Measure 'Button'
    Save-Still 'part'
    Set-Field $w.Search $t.Heat
    Start-Sleep 1
    Select-Match $t.Heat
    Save-Still 'heat'

    # Areas that are framed in the film
    Set-Point 'm-variants' 24 $(if ($Language -eq 'de') { 244 } else { 226 }) 382 346
    Set-Point 'm-align' 1050 340 376 146
    Set-Point 'm-flow' 1050 200 376 260
    Set-Point 'm-problems' 14 646 216 242
    Set-Point 'm-dimensions' 1048 512 360 260
}
finally { Stop-Program }
