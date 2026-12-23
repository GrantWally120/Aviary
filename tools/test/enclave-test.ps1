# Beta Prep 3: Wally Secure Enclave in a real Aviary window, on a made-up internet (enclave-site.js). No desktop input, no
# request leaves this computer, and Aviary's window stays behind the others. Every check has a control beside it.
#
#   enclave-test.ps1 [-Part Pages|Settings|Copy] [-Exe <Aviary.exe>] [-Port 9340] [-SitePort 8651] [-KeepOpen]
#
# The parts are independent and can run at the same time on different ports: Pages (stops, downloads, links), Settings
# (its page, Safety Check, letting a site through, a private window), Copy.
# Copy uses the real clipboard, so it runs only while nobody is at the PC (guard.ps1) and only when the clipboard is
# empty or holds plain text, which is put back.
#
# Pictures of what a person sees are kept in .artifact\enclave-shots, to be looked at.
param([ValidateSet("Pages", "Settings", "Copy")][string]$Part = "Pages", [string]$Exe = "", [int]$Port = 9340, [int]$SitePort = 8651, [switch]$KeepOpen)

$sp = $PSScriptRoot
. "$sp\default-exe.ps1"
if (-not $Exe) { $Exe = Get-AviaryDevExe $sp }
$shots = Join-Path $sp "..\..\.artifact\enclave-shots"
$lists = Join-Path $sp "..\..\.artifact\enclave-lists\$Part"
$downloads = Join-Path $sp "..\..\.artifact\enclave-downloads\$Part"
foreach ($d in $shots, $lists, $downloads) { New-Item -ItemType Directory -Force $d | Out-Null }
$lists = (Resolve-Path $lists).Path; $shots = (Resolve-Path $shots).Path; $downloads = (Resolve-Path $downloads).Path
Get-ChildItem $downloads -File | Remove-Item -Force
$seen = Join-Path $lists "site.log"

$script:pass = 0; $script:fail = 0
function Check([string]$what, [bool]$ok, $got = "") {
    if ($ok) { $script:pass++; "PASS $what" } else { $script:fail++; "FAIL $what   got: $got" }
}
function Cdp { $env:CDP_PORT = $Port; & node "$sp\cdp.js" @args 2>&1 | Out-String }
# Parts of a window come and go while it is being read, and uia.ps1's error would end this script: read it again.
function Uia {
    for ($n = 1; $n -le 4; $n++) {
        try { return (& "$sp\uia.ps1" -ProcessId $script:id @args 2>&1 | Out-String) } catch { $last = $_; Start-Sleep -Milliseconds 300 }
    }
    return "UIA: $last"
}
function Shot([string]$name) { & "$sp\peek.ps1" -ProcessId $script:id -Out (Join-Path $shots "$name.png") | Out-Null }
function Seen { $s = [IO.File]::Open($seen, 'Open', 'Read', 'ReadWrite'); $r = New-Object IO.StreamReader($s); $t = $r.ReadToEnd(); $r.Dispose(); $t }
# Waits for something to be true instead of guessing a time.
function Until([scriptblock]$test, [int]$seconds = 8) {
    $end = (Get-Date).AddSeconds($seconds)
    while ((Get-Date) -lt $end) { if (& $test) { return $true }; Start-Sleep -Milliseconds 250 }
    return [bool](& $test)
}
function Panel { Uia -Action Dump }
# Until it is open: Windows closes a popover when another window takes the focus, and other tests may be starting theirs.
function OpenShield { foreach ($try in 1..4) { if ((Panel) -match "Forget this site") { break }; Uia -Id ShieldsButton | Out-Null; Until { (Panel) -match "Forget this site" } 3 | Out-Null }; Start-Sleep -Milliseconds 300 }
function News { Cdp nav "#0" "http://news.example/" | Out-Null; Until { (Cdp list) -match "News page" } | Out-Null; Start-Sleep -Milliseconds 700 }

function ShowPane([string]$id) { Cdp eval "Settings" "(document.querySelector('#nav button[data-target=$id]').click(),1)" | Out-Null; Start-Sleep -Milliseconds 600 }
function PaneText([string]$id) { Cdp eval "Settings" "document.getElementById('pane-$id').innerText" }
if ($Part -eq "Copy") {
    & "$sp\guard.ps1"
    if ($LASTEXITCODE -ne 0) { "SKIP somebody is at the PC, and this part uses the clipboard"; exit 0 }
    Add-Type -AssemblyName System.Windows.Forms
    $held = [System.Windows.Forms.Clipboard]::GetDataObject()
    $kinds = if ($held) { @($held.GetFormats()) } else { @() }
    if ($kinds.Count -and ($kinds | Where-Object { $_ -notmatch "Text|Locale|String" })) { "SKIP the clipboard holds more than plain text"; exit 0 }
    $script:keep = [System.Windows.Forms.Clipboard]::GetText()
    $env:AVIARY_TEST_ENCLAVE_COPY = "ordinary text from a page"
}
$net = "--host-resolver-rules=`"MAP * 127.0.0.1:$SitePort`" --no-proxy-server"

$site = Start-Process node -ArgumentList "`"$sp\enclave-site.js`" $SitePort `"$lists`"" -WindowStyle Hidden -PassThru -RedirectStandardOutput $seen
try {
    Start-Sleep -Milliseconds 800
    $env:AVIARY_TEST_ENCLAVE_DIR = $lists
    $settings = @{ enableDiagnostics = "true"; askDownload = "false"; httpsOnly = "false"; downloadDir = $downloads } | ConvertTo-Json -Compress
    $said = & "$sp\launch-quiet.ps1" -Profile "enclave-$Part" -Fresh -Port $Port -Exe $Exe -SettingsJson $settings -ExtraArgs $net
    "$said"
    $script:id = [int]([regex]::Match("$said", "TEST PID (\d+)").Groups[1].Value)

    if ($Part -eq "Pages") {
    # ── background requests ──
    News
    if ((Cdp list) -notmatch "News page") { "STOP the made-up page did not open"; Cdp list; return }
    $r = (Cdp eval "News page" "JSON.stringify(window.results)")
    Check "a part from a listed site did not run; an ordinary one did" ($r -match 'listed part\\":false' -and $r -match 'ordinary part\\":true') $r
    Check "the router and this computer were out of reach" ($r -match 'router\\":\\"refused' -and $r -match 'this computer\\":\\"refused') $r
    $asked = Seen
    Check "and none of the three ever left Aviary" ($asked -match "cdn.example /part.js" -and $asked -notmatch "malware-host|192\.168|127\.0\.0\.1") $asked
    $d = Panel
    Check "the shield's badge counts the three" ($d -match "ShieldCountText\s+3") $d
    OpenShield
    Start-Sleep -Milliseconds 700
    $d = Panel
    Check "the shield's popover names them, with reasons" ($d -match "malware-host.example" -and $d -match "3 requests stopped on this page" -and $d -match "Let this site through") $d
    & "$sp\popup-shot.ps1" -ProcessId $script:id -Out (Join-Path $shots "popover.png") 2>&1 | Out-Null
    Uia -Name "Light Dismiss" | Out-Null

    # ── pages ──
    Cdp click "News page" "#bad" | Out-Null
    $ok = Until { (Panel) -match "Wally Secure Enclave stopped this site" }
    $d = Panel
    Check "a link to a listed site shows the panel, with the site and the list" ($ok -and $d -match "bad-sign-in.example" -and $d -match "Phishing.Database" -and $d -match "Open Anyway") $d
    Check "and it was never asked for" ((Seen) -notmatch "bad-sign-in") (Seen)
    Shot "stopped-page"
    Uia -Name "Go Back" | Out-Null
    Check "Go Back returns to the page underneath, still there" ((Until { (Panel) -notmatch "stopped this site" }) -and (Cdp list) -match "News page") (Cdp list)

    Cdp click "News page" "#fake" | Out-Null
    $ok = Until { (Panel) -match "stopped this site" }
    $d = Panel
    Check "a name made to look like PayPal is stopped by our own check" ($ok -and $d -match "PayPal" -and (Seen) -notmatch "paypal-login") $d
    Uia -Name "Go Back" | Out-Null
    Until { (Panel) -notmatch "stopped this site" } | Out-Null

    Cdp click "News page" "#hop" | Out-Null
    $ok = Until { (Panel) -match "stopped this site" }
    Check "a short link that leads to a listed site is stopped at the second step" ($ok -and (Seen) -match "short.example /go" -and (Seen) -notmatch "after-a-hop") (Seen)
    Uia -Name "Go Back" | Out-Null
    Until { (Panel) -notmatch "stopped this site" } | Out-Null

    Cdp click "News page" "#router" | Out-Null
    $ok = Until { (Panel) -match "reaching your home network" }
    Check "a link to the router is stopped, even though the privacy step rewrites that address" ($ok -and (Seen) -notmatch "192\.168") (Seen)
    Uia -Name "Go Back" | Out-Null
    Until { (Panel) -notmatch "home network" } | Out-Null

    Cdp click "News page" "#routertab" | Out-Null
    Start-Sleep -Milliseconds 1200
    Check "nor in a new tab" ((Seen) -notmatch "192\.168" -and ([regex]::Matches((Cdp list), "(?m)^page").Count -eq 1)) ((Cdp list) + (Seen))
    $d = Panel
    if ($d -match "home network") { Uia -Name "Go Back" | Out-Null; Until { (Panel) -notmatch "home network" } | Out-Null }

    Cdp nav "News page" "http://192.168.1.1/status" | Out-Null
    Check "control: the router typed by the person opens" (Until { (Cdp list) -match "192\.168\.1\.1" }) (Cdp list)
    News

    Cdp click "News page" "#bad" | Out-Null
    Until { (Panel) -match "Open Anyway" } | Out-Null
    Uia -Name "Open Anyway" | Out-Null
    Check "Open Anyway opens it" ((Until { (Cdp list) -match "bad-sign-in.example" }) -and (Seen) -match "bad-sign-in.example /login") (Cdp list)
    News
    Cdp click "News page" "#bad" | Out-Null
    Check "but only until it was left: the next visit is stopped again" (Until { (Panel) -match "stopped this site" }) (Cdp list)
    Uia -Name "Go Back" | Out-Null
    Until { (Panel) -notmatch "stopped this site" } | Out-Null

    # ── links and copied text ──
    Cdp click "News page" "#tool" | Out-Null
    $ok = Until { (Panel) -match "stopped this link" }
    $d = Panel
    Check "a link that starts a Windows tool is refused, with no way round it" ($ok -and $d -notmatch "Open Anyway") $d
    # The engine reports the refused link as a broken page a moment later, which once covered the reason.
    Start-Sleep -Milliseconds 2500
    $d = Panel
    Check "and the reason stays, instead of This page didn't load" ($d -match "stopped this link" -and $d -notmatch "didn't load") $d
    Shot "stopped-link"
    Uia -Name "Go Back" | Out-Null
    Until { (Panel) -notmatch "stopped this link" } | Out-Null

    Cdp eval "News page" "(window.appLink(),1)" | Out-Null
    Start-Sleep -Milliseconds 2500
    $d = Panel
    Check "a page that tries to start a program by itself is refused quietly: the page stays" ($d -notmatch "didn't load" -and (Cdp list) -match "News page") $d

    # ── downloads ──
    Cdp click "News page" "#pdf" | Out-Null
    Check "control: an ordinary file is saved" (Until { Test-Path (Join-Path $downloads "notes.pdf") }) (Get-ChildItem $downloads | Out-String)
    Cdp click "News page" "#dressed" | Out-Null
    $ok = Until { (Panel) -match "held back a download" }
    $d = Panel
    Check "a program dressed as a PDF is held back, with a question" ($ok -and $d -match "invoice.pdf.exe" -and $d -match "Save Anyway") $d
    Shot "held-download"
    Uia -Name "Don't Save" | Out-Null
    Start-Sleep -Milliseconds 900
    Check "Don't Save leaves nothing behind" (@(Get-ChildItem $downloads -File | Where-Object Name -ne "notes.pdf").Count -eq 0) (Get-ChildItem $downloads | Out-String)
    Cdp click "News page" "#dressed" | Out-Null
    Until { (Panel) -match "Save Anyway" } | Out-Null
    Uia -Name "Save Anyway" | Out-Null
    Check "Save Anyway saves it" (Until { Test-Path (Join-Path $downloads "invoice.pdf.exe") }) (Get-ChildItem $downloads | Out-String)

    Cdp click "News page" "#dressedtab" | Out-Null
    $ok = Until { (Panel) -match "photo.jpg.scr" }
    Uia -Name "Don't Save" | Out-Null
    Check "one that opened a tab of its own takes that tab with it" ($ok -and (Until { [regex]::Matches((Cdp list), "(?m)^page").Count -eq 1 })) (Cdp list)

    }

    if ($Part -eq "Settings") {
    # ── letting a site through, from the shield ──
    News
    OpenShield
    Check "the popover offers to let the site through" (Until { (Panel) -match "Let this site through" }) (Panel)
    Start-Sleep -Milliseconds 400
    foreach ($try in 1..4) { $clicked = Uia -Name "Let this site through"; if ($clicked -notmatch "NOT FOUND") { break }; OpenShield }
    $ok = Until { (Seen) -match "malware-host.example /part.js" }
    Check "Let this site through: the page loads again, whole" $ok ($clicked + (Seen))
    $now = Cdp eval "News page" "JSON.stringify(window.results)"
    Check "and what it loads is not checked any more" ($now -match 'listed part\\":true') $now
    foreach ($try in 1..4) { OpenShield; $d = Panel; if ($d -match "Check this site again") { break } }
    Check "the popover says so, and offers to check it again" ($d -match "You let this site through" -and $d -match "Check this site again") $d
    Shot "popover-let-through"
    Uia -Name "Light Dismiss" | Out-Null

    # ── its page in Settings ──
    Cdp key "News page" "ctrl+Comma" | Out-Null
    Until { (Cdp list) -match "Settings" } | Out-Null
    Start-Sleep -Milliseconds 900
    ShowPane "enclave"
    $w = PaneText "enclave"
    Check "Settings lists the site that was let through" ($w -match "news.example" -and $w -match "Check it again") $w
    Check "and what was stopped, the list with its day, and what it cannot do" ($w -match "3 background requests" -and $w -match "3 sites reported for phishing. The list came with this version of Aviary" -and $w -match "What it cannot do") $w
    Shot "settings"
    Cdp eval "Settings" "document.querySelector('#enclists').scrollIntoView({block:'start'}); document.querySelector('#pane-enclave details').open = true" | Out-Null
    Start-Sleep -Milliseconds 400
    $w = PaneText "enclave"
    Check "and which lists they are, from which day" ($w -match "Phishing.Database" -and $w -match "from 1 December 2026" -and $w -match "Majestic") $w
    Shot "settings-lower"
    Cdp click "Settings" "button[data-enclave-site]" | Out-Null
    Check "Check it again takes it off the list" (Until { (PaneText "enclave") -match "None. Every site is checked" }) (PaneText "enclave")

    ShowPane "safety"
    Start-Sleep -Milliseconds 900
    $w = PaneText "safety"
    Check "Safety Check counts it" ($w -match "Harmful sites are stopped before they open") $w

    # ── the main switch, with a listed page already on screen ──
    ShowPane "enclave"
    Cdp click "Settings" ".sw[data-key=enclave]" | Out-Null
    Start-Sleep -Milliseconds 500
    ShowPane "safety"
    Start-Sleep -Milliseconds 900
    $w = PaneText "safety"
    Check "off, Safety Check says so and offers to turn it on" ($w -match "Harmful sites are not stopped" -and $w -match "Stop them") $w
    Shot "safety-off"
    Uia -Id NewTabButton | Out-Null
    Start-Sleep -Milliseconds 900
    $blank = ([regex]::Match((Cdp list), "(?m)^page\s+(\S+)\s+Aviary")).Groups[1].Value
    Cdp nav $blank "http://bad-sign-in.example/login" | Out-Null
    Check "off, a listed site opens" (Until { (Cdp list) -match "bad-sign-in.example" }) (Cdp list)
    ShowPane "enclave"
    Cdp click "Settings" ".sw[data-key=enclave]" | Out-Null
    Check "on again, the page already on screen is stopped" (Until { (Panel) -match "stopped this site" }) (Panel)

    # ── a private window ──
    Cdp key "Settings" "ctrl+shift+KeyN" | Out-Null
    $before = (Cdp list)
    Until { (Uia -Action Dump -Window "Private") -match "AddressBox" } | Out-Null
    Start-Sleep -Milliseconds 1200
    $ids = [regex]::Matches((Cdp list), "(?m)^page\s+(\S+)\s+(.{40})") | ForEach-Object { $_.Groups[1].Value + "|" + $_.Groups[2].Value.Trim() }
    $private = ($ids | Where-Object { $_ -match "Private|\|Aviary" } | Select-Object -Last 1)
    Cdp nav ($private -split "\|")[0] "http://bad-sign-in.example/private" | Out-Null
    $ok = Until { (Uia -Action Dump -Window "Private") -match "stopped this site" }
    Check "a private window stops it as well" ($ok -and (Seen) -notmatch "/private") ((Cdp list) + (Uia -Action Dump -Window "Private"))
    }

    if ($Part -eq "Copy") {
    News
    Cdp click "News page" "#copyplain" | Out-Null
    $ok = Until { (Panel) -match "took a command off your clipboard" }
    Check "text a page copied is seen, and what counts as a command is taken off" ($ok -and [System.Windows.Forms.Clipboard]::GetText() -eq "") (Panel)
    Shot "copied-command"
    Uia -Name "Put It Back" | Out-Null
    Check "Put It Back puts it back, and is not asked about again" ((Until { [System.Windows.Forms.Clipboard]::GetText() -eq "ordinary text from a page" }) -and (Panel) -notmatch "took a command") (Panel)
    Cdp click "News page" "#copyplain" | Out-Null
    Until { (Panel) -match "took a command off" } | Out-Null
    Uia -Name "Keep It Off" | Out-Null
    Start-Sleep -Milliseconds 600
    Check "Keep It Off leaves it off" ([System.Windows.Forms.Clipboard]::GetText() -eq "") ""
    [System.Windows.Forms.Clipboard]::SetText("ordinary text from a page")
    Start-Sleep -Milliseconds 900
    Check "control: the same text from another program is left alone" ([System.Windows.Forms.Clipboard]::GetText() -eq "ordinary text from a page" -and (Panel) -notmatch "took a command") (Panel)
    }

    ""
    "$($script:pass) passed, $($script:fail) failed"
} finally {
    $env:AVIARY_TEST_ENCLAVE_DIR = $null; $env:AVIARY_TEST_ENCLAVE_COPY = $null
    if ($Part -eq "Copy") { if ($script:keep) { [System.Windows.Forms.Clipboard]::SetText($script:keep) } else { [System.Windows.Forms.Clipboard]::Clear() } }
    if (-not $KeepOpen) {
        if ($script:id) { Stop-Process -Id $script:id -Force -ErrorAction SilentlyContinue }
        Stop-Process -Id $site.Id -Force -ErrorAction SilentlyContinue
    }
}
exit $script:fail
