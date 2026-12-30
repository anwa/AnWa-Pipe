<#
Takes the pictures of the website again, in German and English, with the examples that come with the program.
pwsh docs\website\screenshots.ps1 -Exe <folder>\AnWa-Pipe.exe
The picture "attach" needs one click with the real mouse; do not touch the mouse meanwhile.
#>
param([Parameter(Mandatory)][string]$Exe, [string[]]$Languages = @('de', 'en'), [string]$Work = "$PSScriptRoot\..\..\dist\website\work")
. "$PSScriptRoot\..\videos\program.ps1"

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
