# Shared by the recording scripts of the website and the introduction film: starts AnWa-Pipe with its examples and drives it.
# Needs $Exe and $Work of the calling script.
. "$PSScriptRoot\..\..\..\video-kit\capture.ps1"

$words = @{
    de = @{ Example = 'Beispiel öffnen'; Pool = 'Beispiel mit Pool'; Room = 'Beispielraum'; Auto = 'Leitungen automatisch verlegen'; Accept = 'Variante übernehmen'; Purchase = 'Zuschnitt und Einkauf'; Library = 'Bibliothek'; Turn = 'Um −15° um Y drehen'; Run = 'Leitung 3'; Delete = 'Leitung löschen'; Pipe = 'Rohr 50 x 2,4 PN10, 50 cm'; Search = 'Name oder Artikelnummer suchen'; Flow = 'Strömung'; Undo = 'Rückgängig (Strg+Z)'; Discard = 'Verwerfen'; Device = 'Kugelhahn 2fach Klebemuffe' }
    en = @{ Example = 'Open an example'; Pool = 'Example with pool'; Room = 'Example room'; Auto = 'Lay pipes automatically'; Accept = 'Use this variant'; Purchase = 'Cutting and shopping'; Library = 'Library'; Turn = 'Turn by −15° around Y'; Run = 'Pipe run 3'; Delete = 'Delete the pipe run'; Pipe = 'Pipe 50 x 2.4 PN10, 50 cm'; Search = 'Search name or article number'; Flow = 'Flow'; Undo = 'Undo (Ctrl+Z)'; Discard = 'Discard'; Device = 'Ball valve 2 sockets' }
}

# A settings folder of its own, so that own parts, prices and preferences of the user are neither shown nor changed.
function Start-Program([string]$language, [string]$theme, [string]$folder = $language) {
    $script:settings = Join-Path ([IO.Path]::GetTempPath()) "anwa-pipe-website-$PID"
    $null = New-Item -ItemType Directory -Force $script:settings
    Set-Content "$script:settings\settings.json" "{`"language`":`"$language`",`"theme`":`"$theme`"}"
    Start-Recording -Exe $Exe -Arguments '--settings', $script:settings -Work "$Work\$folder" -MainTitle 'AnWa-Pipe'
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
