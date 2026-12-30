<#
Takes the pictures of the website again, in German and English, with the examples that come with the program.
pwsh docs\website\screenshots.ps1 -Exe <folder>\AnWa-Pipe.exe
The picture "build" needs one click with the real mouse; do not touch the mouse meanwhile.
#>
param([Parameter(Mandatory)][string]$Exe, [string[]]$Languages = @('de', 'en'), [string]$Work = "$PSScriptRoot\..\..\dist\website\work")
. "$PSScriptRoot\..\..\..\video-kit\capture.ps1"

$words = @{
    de = @{ Example = 'Beispiel öffnen'; Pool = 'Beispiel mit Pool'; Room = 'Beispielraum'; Auto = 'Leitungen automatisch verlegen'; Accept = 'Variante übernehmen'; Purchase = 'Zuschnitt und Einkauf'; Library = 'Bibliothek'; Turn = 'Um −15° um Y drehen'; Run = 'Leitung 3'; Delete = 'Leitung löschen'; Pipe = 'Rohr 50 x 2,4 PN10, 50 cm'; Search = 'Name oder Artikelnummer suchen'; Flow = 'Strömung'; Undo = 'Rückgängig (Strg+Z)'; Discard = 'Verwerfen'; Device = 'Kugelhahn 2fach Klebemuffe' }
    en = @{ Example = 'Open an example'; Pool = 'Example with pool'; Room = 'Example room'; Auto = 'Lay pipes automatically'; Accept = 'Use this variant'; Purchase = 'Cutting and shopping'; Library = 'Library'; Turn = 'Turn by −15° around Y'; Run = 'Pipe run 3'; Delete = 'Delete the pipe run'; Pipe = 'Pipe 50 x 2.4 PN10, 50 cm'; Search = 'Search name or article number'; Flow = 'Flow'; Undo = 'Undo (Ctrl+Z)'; Discard = 'Discard'; Device = 'Ball valve 2 sockets' }
}

# A settings folder of its own, so that own parts, prices and preferences of the user are neither shown nor changed.
function Start-Program([string]$language, [string]$theme) {
    $script:settings = Join-Path ([IO.Path]::GetTempPath()) "anwa-pipe-website-$PID"
    $null = New-Item -ItemType Directory -Force $script:settings
    Set-Content "$script:settings\settings.json" "{`"language`":`"$language`",`"theme`":`"$theme`"}"
    Start-Recording -Exe $Exe -Arguments '--settings', $script:settings -Work "$Work\$language" -MainTitle 'AnWa-Pipe'
    Start-Sleep 3
}

function Stop-Program {
    # Closing asks about the changed example, so the program that was started here is ended.
    if ($script:app -and !$script:app.HasExited) { $script:app.Kill(); $script:app.WaitForExit() }
    Remove-Item $script:settings -Recurse -Force -ErrorAction SilentlyContinue
}

function Open-Example([string]$name) {
    Invoke-Button $w.Example
    $item = Find-Element $name 'MenuItem'
    # A changed example is asked about first, therefore in the background.
    $null = Start-ThreadJob { param($e) $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() } -ArgumentList $item
    Start-Sleep 1
    $discard = $script:AE::RootElement.FindFirst($script:Inside, [Windows.Automation.AndCondition]::new((Get-Condition $script:AE::ProcessIdProperty $script:app.Id), (Get-Condition $script:AE::NameProperty $w.Discard), (Get-Condition $script:AE::ClassNameProperty 'Button')))
    if ($discard) { (Get-Pattern $discard Invoke).Invoke() }
    Start-Sleep 2
}

function Select-Row([string]$name) {
    (Get-Pattern (Find-Element $name 'ListBoxItem') SelectionItem).Select()
    Start-Sleep 1
}

# Brings the program to the front and clicks a place of its window. One script at a time uses the mouse.
function Invoke-Click([int]$x, [int]$y) {
    $lock = [Threading.Mutex]::new($false, 'AnWaPipeMouse')
    $null = $lock.WaitOne()
    $old = [VideoKit+Spot]::new()
    [void][VideoKit]::GetCursorPos([ref]$old)
    try {
        $window = Get-Pattern $script:main Window
        foreach ($try in 1..4) {
            $window.SetWindowVisualState('Minimized'); Start-Sleep -Milliseconds 500
            $window.SetWindowVisualState('Normal'); $script:main.SetFocus(); Start-Sleep -Milliseconds 800
            $box = $script:main.Current.BoundingRectangle
            if ([VideoKit]::Owns($script:app.Id, [int]($box.Left + $x), [int]($box.Top + $y))) { break }
        }
        Invoke-Drag @([int]($box.Left + $x), [int]($box.Top + $y)) $null
    }
    finally { [void][VideoKit]::SetCursorPos($old.X, $old.Y); $lock.ReleaseMutex() }
    Start-Sleep 1
}

foreach ($language in $Languages) {
    $w = $words[$language]
    try {
        Start-Program $language 'light'
        Open-Example $w.Pool
        Save-Still 'pool'

        Open-Example $w.Room
        Select-Row 'BADU Magic II 6'
        Invoke-Button $w.Turn
        Start-Sleep 1
        Save-Still 'turned'
        Invoke-Button $w.Undo

        # The pump gets a free connection, and a pipe is attached to it.
        Select-Row $w.Run
        Invoke-Button $w.Delete
        Invoke-Click 585 653
        Invoke-Button $w.Pipe
        Save-Still 'attach'
        Open-Example $w.Room
        Invoke-Button $w.Auto
        $window = Find-Window $w.Auto
        (Get-Pattern $window Transform).Resize(1440, 900)
        $accept = Find-Element $w.Accept 'Button'
        foreach ($try in 1..60) { if ($accept.Current.IsEnabled) { break }; Start-Sleep -Milliseconds 500 }
        Start-Sleep 2
        Save-Still 'compare' $w.Auto
        Invoke-Button $w.Accept
        Start-Sleep 2
        Select-Tab $w.Flow
        Save-Still 'room'

        Select-Tab $w.Purchase
        Start-Sleep 1
        Save-Still 'shopping'
    }
    finally { Stop-Program }
    try {
        Start-Program $language 'dark'
        Select-Tab $w.Library
        Set-Field $w.Search $w.Device
        Start-Sleep 1
        $row = $script:main.FindAll($script:Inside, (Get-Condition $script:AE::ClassNameProperty 'ListBoxItem')) | Where-Object { $_.Current.Name -match $w.Device } | Select-Object -First 1
        (Get-Pattern $row SelectionItem).Select()
        Start-Sleep 2
        Save-Still 'parts'
    }
    finally { Stop-Program }
    foreach ($name in 'room', 'pool', 'compare', 'attach', 'turned', 'shopping', 'parts') { Copy-Item "$Work\$language\clips\$name\0000.png" "$PSScriptRoot\screenshots\$name.$language.png" }
}
