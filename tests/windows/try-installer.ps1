# Installs an older version, lets it find, fetch and install newer ones by itself, and checks that the player's files stay.
# With -Released, it takes the update from the public page instead, and that version must arrive.
param([string]$Built, [string]$Vpk, [string]$Work, [string]$Out, [string]$Released)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
$Work = (New-Item -ItemType Directory -Force $Work).FullName
$Built = (Resolve-Path $Built).Path
$releases = Join-Path $Work 'releases'
$installed = Join-Path $env:LOCALAPPDATA 'PoE2PriceHelperApp'
$exe = Join-Path $installed 'current\PriceHelper.exe'
$own = Join-Path $env:LOCALAPPDATA 'Poe2PriceHelper'
$button = [System.Windows.Automation.ControlType]::Button; $tab = [System.Windows.Automation.ControlType]::RadioButton
New-Item -ItemType Directory -Force $Out | Out-Null
Set-Content (Join-Path $Built 'updates.txt') $(if ($Released) { 'https://github.com/VascoCar/poe2-price-helper' } else { $releases })
function Pack($version) {
    & $Vpk pack --runtime win-x64 --packId PoE2PriceHelperApp --packTitle 'PoE2 price helper' --packVersion $version --packDir $Built --mainExe PriceHelper.exe --icon src/PriceHelper.App/app.ico --noPortable --outputDir $releases
    if ($LASTEXITCODE) { throw "Packing $version failed." }
}
function Until($what, $seconds, [scriptblock]$seen) {
    $end = (Get-Date).AddSeconds($seconds)
    while (-not (& $seen)) { if ((Get-Date) -gt $end) { throw "Not seen in $seconds s: $what" }; Start-Sleep -Milliseconds 500 }
    Write-Output "ok: $what"
}
function Installed-Version { [xml]$x = Get-Content (Join-Path $installed 'current\sq.version') -ErrorAction SilentlyContinue; if ($x) { $x.package.metadata.version } }
function Running { Get-Process PriceHelper -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe -and $_.MainWindowHandle -ne 0 } }
function Find($type, $name) {
    $app = Running; if (-not $app) { return $null }
    $A = [System.Windows.Automation.AutomationElement]
    $is = New-Object System.Windows.Automation.AndCondition @((New-Object System.Windows.Automation.PropertyCondition @($A::ControlTypeProperty, $type)), (New-Object System.Windows.Automation.PropertyCondition @($A::NameProperty, $name)))
    $A::FromHandle($app.MainWindowHandle).FindFirst([System.Windows.Automation.TreeScope]::Descendants, $is)
}
function Open-Settings {
    Until 'Settings is there' 30 { Find $tab 'Settings' }
    (Find $tab 'Settings').GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}
function Push-Button($name) { (Find $button $name).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Save-Desktop($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $p = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($p); $g.CopyFromScreen(0, 0, 0, 0, $p.Size)
    $p.Save((Join-Path $Out "$name.png")); $g.Dispose(); $p.Dispose()
}
try {
    Pack '0.0.1'
    New-Item -ItemType Directory -Force $own | Out-Null
    Set-Content (Join-Path $own 'panel-key.txt') 'F9'
    Set-Content (Join-Path $own 'seen-prices.json') '[]'
    $watch = [Diagnostics.Stopwatch]::StartNew()
    Start-Process (Get-ChildItem $releases -Filter *Setup.exe).FullName
    Until 'the installed app opens by itself' 90 { Running }
    Write-Output "installed in $($watch.Elapsed.TotalSeconds) s"
    if ((Installed-Version) -ne '0.0.1') { throw 'Wrong version installed.' }
    $links = @(Get-ChildItem ([Environment]::GetFolderPath('Desktop')), ([Environment]::GetFolderPath('Programs')) -Recurse -Filter 'PoE2 price helper*.lnk')
    if ($links.Count -ne 2) { throw "Shortcuts: $($links.FullName)" }
    Start-Sleep 5

    if ($Released) {
        Open-Settings
        Until 'the released version is ready' 180 { Find $button 'Restart and update' }
        Save-Desktop 'released-ready'
        Push-Button 'Restart and update'
        Until "version $Released is running" 90 { (Installed-Version) -eq $Released -and (Running) }
        Start-Sleep 8
        Save-Desktop 'released-running'
        return
    }

    # An update waits for the player: quitting installs it, and nothing opens again.
    Pack '0.0.2'
    Stop-Process (Running).Id; Start-Sleep 2
    Start-Process $exe
    Open-Settings
    Until 'the update is ready' 90 { Find $button 'Restart and update' }
    Save-Desktop 'update-ready'
    if ((Installed-Version) -ne '0.0.1') { throw 'The update was installed while the app was in use.' }
    Push-Button 'Quit the app'
    Until 'version 0.0.2 is installed after quitting' 60 { (Installed-Version) -eq '0.0.2' }
    Until 'the updater is done' 30 { -not (Get-Process Update -ErrorAction SilentlyContinue) }
    Start-Sleep 5
    if (Running) { throw 'The app opened again after quitting.' }

    # The player asks for updates; the button then installs it at once and opens the app again.
    Start-Process $exe
    Open-Settings
    Until 'nothing newer is found at the start' 60 { $b = Find $button 'Find updates'; $b -and $b.Current.IsEnabled }
    Save-Desktop 'find-updates'
    Pack '0.0.3'
    Start-Sleep 5
    if (Find $button 'Restart and update') { throw 'It looked for updates by itself after the start.' }
    Push-Button 'Find updates'
    Until 'the next update is ready' 90 { Find $button 'Restart and update' }
    Push-Button 'Restart and update'
    Until 'version 0.0.3 is running' 60 { (Installed-Version) -eq '0.0.3' -and (Running) }
    Start-Sleep 8
    Save-Desktop 'updated'
    if ((Get-Content (Join-Path $own 'panel-key.txt')).Trim() -ne 'F9' -or -not (Test-Path (Join-Path $own 'seen-prices.json'))) { throw 'The settings or prices of the player are gone.' }

    Stop-Process (Running).Id; Start-Sleep 2
    Start-Process (Join-Path $installed 'Update.exe') '--uninstall', '--silent'
    Until 'uninstalling removes the app' 60 { -not (Test-Path $exe) }
    if (-not (Test-Path (Join-Path $own 'panel-key.txt'))) { throw 'Uninstalling removed the settings.' }
    Get-ChildItem $releases | ForEach-Object { "$($_.Name) $([math]::Round($_.Length / 1MB, 1)) MB" }
} catch { Save-Desktop 'installer-failed'; throw }
finally { Copy-Item (Join-Path $own 'log.txt') (Join-Path $Out 'log-installer.txt') -ErrorAction SilentlyContinue; Copy-Item (Join-Path $env:LOCALAPPDATA 'velopack\*.log') $Out -ErrorAction SilentlyContinue }
