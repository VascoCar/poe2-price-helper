# Starts the built app beside a stand-in game window that shows a saved screen, presses the
# key once per screen as a player would, and saves what the desktop looks like.
param([string]$App, [string]$Screens, [string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -Namespace Try -Name Keys -MemberDefinition @'
[DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, System.UIntPtr extra);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr window);
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern System.IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int x, int y, uint data, System.UIntPtr extra);
'@
[void][Try.Keys]::SetProcessDPIAware()
New-Item -ItemType Directory -Force $Out | Out-Null
function Wait-Seconds($n) { $end = (Get-Date).AddSeconds($n); while ((Get-Date) -lt $end) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 } }
function Save-Desktop($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $p = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($p); $g.CopyFromScreen(0, 0, 0, 0, $p.Size)
    $p.Save((Join-Path $Out "$name.png")); $g.Dispose(); $p.Dispose()
}
try {
$process = Start-Process $App -PassThru
Wait-Seconds 15   # first start: loading prices
if ($process.HasExited) { throw "The app stopped with code $($process.ExitCode)." }
Save-Desktop 'app-window'
foreach ($file in Get-ChildItem $Screens -Filter *.png) {
    $game = New-Object System.Windows.Forms.Form
    $game.Text = 'Path of Exile 2'; $game.FormBorderStyle = 'None'; $game.StartPosition = 'Manual'
    $picture = [System.Drawing.Image]::FromFile($file.FullName)
    $game.Location = '0,0'; $game.Size = $picture.Size
    $game.BackgroundImage = $picture; $game.BackgroundImageLayout = 'None'
    $game.Show(); $game.Activate(); [void][Try.Keys]::SetForegroundWindow($game.Handle); Wait-Seconds 2
    [Try.Keys]::keybd_event(0x75, 0, 0, [UIntPtr]::Zero); [Try.Keys]::keybd_event(0x75, 0, 2, [UIntPtr]::Zero)
    Wait-Seconds 2
    Save-Desktop $file.BaseName
    $game.Close(); Wait-Seconds 1
    Save-Desktop "$($file.BaseName)-after"
    Wait-Seconds 8
}
# One copied item, then the panel with a search, over the stand-in game; Escape goes back to it.
function Press($code) { [Try.Keys]::keybd_event($code, 0, 0, [UIntPtr]::Zero); [Try.Keys]::keybd_event($code, 0, 2, [UIntPtr]::Zero) }
$game = New-Object System.Windows.Forms.Form
$game.Text = 'Path of Exile 2'; $game.FormBorderStyle = 'None'; $game.StartPosition = 'Manual'; $game.Location = '0,0'; $game.Size = '1920,1080'; $game.BackColor = 'DarkSlateGray'
$game.Show(); $game.Activate(); [void][Try.Keys]::SetForegroundWindow($game.Handle); Wait-Seconds 1
[System.Windows.Forms.Cursor]::Position = '1500,700'
foreach ($side in 'buy-1-1', 'sell-1-12.5', 'sell-1-4') {
    $game.BackgroundImage = [System.Drawing.Image]::FromFile((Resolve-Path "tests/fixtures/exchange/$side.png")); $game.BackgroundImageLayout = 'None'
    Wait-Seconds 1; Press 0x75; Wait-Seconds 3; Save-Desktop "exchange-$side"
}
$game.BackgroundImage = $null
[System.Windows.Forms.Cursor]::Position = '900,400'
# The window shows its price list first; one copy is enough to get a card.
$items = [ordered]@{
    'item-currency' = "Item Class: Stackable Currency`r`nRarity: Currency`r`nGreater Orb of Transmutation`r`n--------`r`nStack Size: 4/20`r`n"
    'item-unique' = "Item Class: Amulets`r`nRarity: Unique`r`nAstramentis`r`nStellar Amulet`r`n--------`r`nItem Level: 81`r`n"
    'item-rare-short' = "Item Class: Rings`r`nRarity: Rare`r`nRune Loop`r`nPrismatic Ring`r`n--------`r`nItem Level: 79`r`n--------`r`n+8% to all Elemental Resistances (implicit)`r`n--------`r`n+143 to Evasion Rating`r`n+12 to Strength`r`n8% increased Mana Regeneration Rate`r`n5% increased Light Radius`r`n+15% to Cold Resistance`r`n"
    'item-rare' = "Item Class: Crossbows`r`nRarity: Rare`r`nDragon Core`r`nSiege Crossbow`r`n--------`r`nItem Level: 82`r`n--------`r`n{ Prefix Modifier `"Merciless`" (Tier: 1) }`r`n173(170-179)% increased Physical Damage`r`n{ Prefix Modifier `"Dictator's`" (Tier: 1) }`r`n78(75-79)% increased Physical Damage`r`n+175(175-200) to Accuracy Rating`r`n{ Prefix Modifier `"Flaring`" (Tier: 1) }`r`nAdds 54(37-55) to 94(63-94) Physical Damage`r`n{ Suffix Modifier `"of Infamy`" }`r`n25(23-25)% increased Attack Speed`r`n{ Suffix Modifier `"of the Sniper`" (Tier: 1) }`r`n+7 to Level of all Projectile Skills`r`n{ Suffix Modifier `"of Bursting`" (Tier: 1) }`r`nLoads 2 additional bolts`r`n"
}
foreach ($name in $items.Keys) { [System.Windows.Forms.Clipboard]::SetText($items[$name]); Wait-Seconds 2; Save-Desktop $name }
Press 0x76; Wait-Seconds 2
foreach ($c in 'OMEN SIN'.ToCharArray()) { Press ([byte]$c) }
Wait-Seconds 1; Press 0x09; Press 0x28; Wait-Seconds 2; Save-Desktop 'panel'
function Click($x, $y) { [System.Windows.Forms.Cursor]::Position = "$x,$y"; [Try.Keys]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); [Try.Keys]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero); Wait-Seconds 2 }
Click 815 266; Click 800 382; Save-Desktop 'panel-checked'
Click 1013 266; Save-Desktop 'panel-settings'
Press 0x1B; Wait-Seconds 2; Save-Desktop 'panel-closed'
if ([Try.Keys]::GetForegroundWindow() -ne $game.Handle) { throw 'The game did not get the focus back.' }
# One farm run: start it, copy loot in the game, finish it.
Press 0x76; Wait-Seconds 1; Click 915 266; Save-Desktop 'farms'; Click 600 400; Click 978 358; Save-Desktop 'farm-started'
Press 0x1B; Wait-Seconds 2
foreach ($name in 'item-currency', 'item-unique', 'item-rare') { [System.Windows.Forms.Clipboard]::SetText($items[$name]); Wait-Seconds 2; Save-Desktop "farm-$name" }
Press 0x76; Wait-Seconds 1; Click 915 266; Save-Desktop 'farm-loot'
Click 1245 372; Save-Desktop 'farm-finished'
if (-not (Test-Path (Join-Path $env:LOCALAPPDATA 'Poe2PriceHelper/farm-runs.json'))) { throw "The farm run was not saved." }
# What the player owns: read in the game, then listed in the window.
Press 0x1B; Wait-Seconds 1
$list = New-Object System.Drawing.Bitmap 1920, 1080
$drawn = [System.Drawing.Image]::FromFile((Resolve-Path 'tests/fixtures/exchange/owned.png'))
$g = [System.Drawing.Graphics]::FromImage($list); $g.Clear([System.Drawing.Color]::FromArgb(30, 24, 20)); $g.DrawImage($drawn, 300, 200, $drawn.Width, $drawn.Height); $g.Dispose()
$game.BackgroundImage = $list; Wait-Seconds 1; Press 0x75; Wait-Seconds 3; Save-Desktop 'stash-read'
Press 0x76; Wait-Seconds 1; Click 947 266; Save-Desktop 'stash'
$kept = Join-Path $env:LOCALAPPDATA 'Poe2PriceHelper/stash.json'
if (-not (Test-Path $kept) -or @(Get-Content $kept -Raw | ConvertFrom-Json).Count -lt 1) { throw 'The stash was not saved.' }
$game.Close()
if ($process.HasExited) { throw "The app stopped with code $($process.ExitCode)." }
Stop-Process -Id $process.Id
} finally { $log = Join-Path $env:LOCALAPPDATA 'Poe2PriceHelper/log.txt'; if (Test-Path $log) { Copy-Item $log $Out; Get-Content $log } }
