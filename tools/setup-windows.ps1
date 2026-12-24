<#
.SYNOPSIS
  Sets up the City Block Demo Unity project on a Windows PC, builds the scene, tests it and presses Play.

.DESCRIPTION
  Run it from PowerShell (no admin needed; Windows asks for permission when an installer needs it):

    irm https://raw.githubusercontent.com/alexbaillie/city-block-demo/main/tools/setup-windows.ps1 -OutFile $env:TEMP\city-setup.ps1
    powershell -ExecutionPolicy Bypass -File $env:TEMP\city-setup.ps1

  What it does, in order. Every step checks first and skips itself if it's already done, so you can
  run the script again after fixing a problem.
    1. Checks Windows, winget, disk space and that the folder isn't synced by OneDrive.
    2. Installs Git and Unity Hub with winget (asks before each one).
    3. Pauses while you sign in to Unity Hub and activate the free Personal license.
    4. Installs the latest Unity 6 LTS editor through Unity Hub (asks first).
    5. Creates the Unity project and merges this GitHub repo into it (SETUP_GUIDE Part 4).
    6. Adds URP, the Input System and the Test Framework, and switches the project to URP.
    7. Opens Unity so you can import the free Starter Assets - ThirdPerson package (needs your Unity account).
    8. Builds the city scene and checks it (player, camera, materials).
    9. Runs a play-mode test: the character must stand on the street, walk and respawn.
   10. Opens the scene in Unity and presses Play for you.
   11. Checks your Xbox 360 controller (Windows sees it, joy.cpl, then the F1 panel).
   12. Offers to commit everything and push it to GitHub (main).

  Logs go to C:\UnityProjects\CityBlockDemo-setup-logs (outside the project, so they're never committed).
#>
[CmdletBinding()]
param(
    [string]$ParentFolder = 'C:\UnityProjects',
    [string]$ProjectName = 'CityBlockDemo',
    # Leave empty to use an installed Unity 6 editor, or else the newest Unity 6 LTS. Example: 6000.3.5f1
    [string]$UnityVersion = '',
    [string]$RepoUrl = 'https://github.com/alexbaillie/city-block-demo.git',
    [string]$Branch = 'main'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2

$ProjectPath = Join-Path $ParentFolder $ProjectName
$LogDir = Join-Path $ParentFolder ($ProjectName + '-setup-logs')
$HubExe = $null   # found (or installed) in step 2
$script:HubPathFile = Join-Path $LogDir 'unity-hub-path.txt'   # remembers a path you typed in
$script:UnityPathFile = Join-Path $LogDir 'unity-editor-path.txt'
$script:UnityExe = $null
$script:Results = New-Object System.Collections.Generic.List[string]
$script:StepNumber = 0
$script:LastUnityLog = ''
$script:GitExe = $null

# =====================================================================
# Small helpers
# =====================================================================

function Write-Step([string]$Title) {
    $script:StepNumber++
    Write-Host ''
    Write-Host ('=' * 70) -ForegroundColor DarkCyan
    Write-Host (' Step {0}: {1}' -f $script:StepNumber, $Title) -ForegroundColor Cyan
    Write-Host ('=' * 70) -ForegroundColor DarkCyan
}

function Write-Ok([string]$Message)   { Write-Host ('  [OK]   ' + $Message) -ForegroundColor Green;  $script:Results.Add('OK    ' + $Message) }
function Write-Warn([string]$Message) { Write-Host ('  [!!]   ' + $Message) -ForegroundColor Yellow; $script:Results.Add('WARN  ' + $Message) }
function Write-Bad([string]$Message)  { Write-Host ('  [FAIL] ' + $Message) -ForegroundColor Red;    $script:Results.Add('FAIL  ' + $Message) }
function Write-Info([string]$Message) { Write-Host ('         ' + $Message) }

function Read-YesNo([string]$Question, [bool]$Default = $true) {
    $hint = '[y/N]'
    if ($Default) { $hint = '[Y/n]' }
    while ($true) {
        $answer = (Read-Host ('  ' + $Question + ' ' + $hint)).Trim().ToLowerInvariant()
        if ($answer -eq '') { return $Default }
        if ($answer -eq 'y' -or $answer -eq 'yes') { return $true }
        if ($answer -eq 'n' -or $answer -eq 'no') { return $false }
    }
}

function Wait-Enter([string]$Message = 'Press Enter when you have done that') {
    [void](Read-Host ('  >> ' + $Message))
}

function Stop-Setup([string]$Message) {
    Write-Bad $Message
    Show-Summary
    Write-Host ''
    Write-Host '  Setup stopped. Fix the problem above and run the script again; finished steps are skipped.' -ForegroundColor Red
    exit 1
}

function Show-Summary {
    Write-Host ''
    Write-Host ('=' * 70) -ForegroundColor DarkCyan
    Write-Host ' Summary' -ForegroundColor Cyan
    Write-Host ('=' * 70) -ForegroundColor DarkCyan
    foreach ($line in $script:Results) {
        $colour = 'Green'
        if ($line.StartsWith('WARN')) { $colour = 'Yellow' }
        if ($line.StartsWith('FAIL')) { $colour = 'Red' }
        Write-Host ('  ' + $line) -ForegroundColor $colour
    }
    Write-Host ('  Logs: ' + $LogDir)
}

function Update-PathFromRegistry {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = $machine + ';' + $user
}

function Get-GitExe {
    $cmd = Get-Command git.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($candidate in @((Join-Path $env:ProgramFiles 'Git\cmd\git.exe'), (Join-Path $env:LOCALAPPDATA 'Programs\Git\cmd\git.exe'))) {
        if (Test-Path $candidate) { return $candidate }
    }
    return $null
}

function Invoke-Git {
    # Runs git in the project folder. Returns the exit code; output is shown as it runs.
    # (A plain function with $args, so git options like -b and -u pass straight through.)
    $gitArgs = $args
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'   # git writes progress to stderr; that's not an error
    try {
        & $script:GitExe -C $ProjectPath @gitArgs 2>&1 | ForEach-Object { Write-Info ([string]$_) }
        return $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
}

function Install-WithWinget([string]$Id, [string]$Name) {
    if (-not (Read-YesNo ("$Name isn't installed. Install it now with winget ($Id)?"))) {
        Stop-Setup "$Name is needed. Install it yourself or run the script again and answer Y."
    }
    Write-Info "Installing $Name. Windows may ask for permission; click Yes."
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    # Out-Host so winget's messages are shown (a function's output would otherwise be swallowed).
    & winget install --id $Id -e --source winget --accept-source-agreements --accept-package-agreements | Out-Host
    $code = $LASTEXITCODE
    $ErrorActionPreference = $previous
    Update-PathFromRegistry
    # 0x8A15002B / 0x8A150061: already installed, nothing newer to upgrade to. That's fine.
    if ($code -eq -1978335189 -or $code -eq -1978335135) {
        Write-Info "winget says $Name is already installed."
        $code = 0
    } elseif ($code -ne 0) {
        Write-Warn ("winget finished with code $code while installing $Name" + ' (0x{0:X8}).' -f $code)
    }
    return $code
}

function Find-UnityHub {
    # Unity Hub can be installed for all users (Program Files) or just for you (AppData).
    $candidates = New-Object System.Collections.Generic.List[string]
    $candidates.Add((Join-Path $env:ProgramFiles 'Unity Hub\Unity Hub.exe'))
    if (${env:ProgramFiles(x86)}) { $candidates.Add((Join-Path ${env:ProgramFiles(x86)} 'Unity Hub\Unity Hub.exe')) }
    $candidates.Add((Join-Path $env:LOCALAPPDATA 'Programs\Unity Hub\Unity Hub.exe'))
    $uninstallKeys = @(
        'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*',
        'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*')
    foreach ($entry in @(Get-ItemProperty $uninstallKeys -ErrorAction SilentlyContinue |
            Where-Object { $_.PSObject.Properties['DisplayName'] -and $_.DisplayName -like 'Unity Hub*' })) {
        if ($entry.PSObject.Properties['InstallLocation'] -and $entry.InstallLocation) {
            $candidates.Add((Join-Path $entry.InstallLocation.Trim('"') 'Unity Hub.exe'))
        }
        if ($entry.PSObject.Properties['DisplayIcon'] -and $entry.DisplayIcon) {
            $candidates.Add(($entry.DisplayIcon -replace ',\d+$', '').Trim('"'))
        }
    }
    # "App Paths" registration and Start menu shortcuts point at wherever it really is.
    foreach ($key in @('HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Unity Hub.exe',
                       'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Unity Hub.exe')) {
        $item = Get-ItemProperty $key -ErrorAction SilentlyContinue
        if ($item -and $item.PSObject.Properties['(default)']) { $candidates.Add(([string]$item.'(default)').Trim('"')) }
    }
    $menus = @((Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs'),
               (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'),
               (Join-Path $env:PUBLIC 'Desktop'), [Environment]::GetFolderPath('Desktop'))
    $shell = $null
    foreach ($lnk in @(Get-ChildItem $menus -Filter 'Unity Hub*.lnk' -Recurse -ErrorAction SilentlyContinue)) {
        try {
            if (-not $shell) { $shell = New-Object -ComObject WScript.Shell }
            $candidates.Add($shell.CreateShortcut($lnk.FullName).TargetPath)
        } catch { }
    }
    if (Test-Path $script:HubPathFile) { $candidates.Add((Get-Content $script:HubPathFile -Raw).Trim()) }
    # Microsoft Store (MSIX) version: lives in the protected WindowsApps folder.
    foreach ($pkg in @(Get-AppxPackage -Name 'UnityTechnologies.UnityHub' -ErrorAction SilentlyContinue)) {
        if ($pkg.InstallLocation) { $candidates.Add((Join-Path $pkg.InstallLocation 'app\Unity Hub.exe')) }
    }
    # If Hub is running, Windows knows exactly where its exe is.
    foreach ($proc in @(Get-Process -Name 'Unity Hub' -ErrorAction SilentlyContinue)) {
        try { if ($proc.Path) { $candidates.Add($proc.Path) } } catch { }
    }

    foreach ($c in $candidates) {
        if ($c -and $c -like '*Unity Hub.exe' -and (Test-Path $c)) { return $c }
    }
    return $null
}

function Test-StoreHub {
    return ($HubExe -and $HubExe -like '*\WindowsApps\*')
}

function Start-Hub {
    # The Microsoft Store version of Unity Hub can't be started from its exe path; start it as an app.
    try {
        if (Test-StoreHub) {
            $pkg = Get-AppxPackage -Name 'UnityTechnologies.UnityHub' | Select-Object -First 1
            $appId = @((Get-AppxPackageManifest $pkg).Package.Applications.Application)[0].Id
            Start-Process ('shell:AppsFolder\' + $pkg.PackageFamilyName + '!' + $appId)
        } else {
            Start-Process -FilePath $HubExe
        }
    } catch {
        Write-Warn 'Could not start Unity Hub automatically. Open it yourself: Windows key, type "Unity Hub", Enter.'
    }
}

function Format-Arg([string]$Value) {
    if ($Value -match '[\s"]') { return '"' + ($Value -replace '"', '\"') + '"' }
    return $Value
}

function Start-AndWait([string]$Exe, [string[]]$Arguments) {
    # Start-Process -Wait would also wait for helpers Unity leaves running (licensing client),
    # so wait for the main process only.
    $argLine = ($Arguments | ForEach-Object { Format-Arg $_ }) -join ' '
    $p = Start-Process -FilePath $Exe -ArgumentList $argLine -PassThru
    $null = $p.Handle   # makes ExitCode available after the process ends
    $p.WaitForExit()
    return $p.ExitCode
}

function Get-UnityLogLines([string]$LogFile, [string]$Pattern) {
    if (-not (Test-Path $LogFile)) { return @() }
    return @(Select-String -Path $LogFile -Pattern $Pattern | ForEach-Object { $_.Line.Trim() })
}

function Invoke-UnityBatch([string]$Name, [string[]]$UnityArgs, [switch]$NoProject) {
    # Runs Unity without a window. Returns $true if it exited with 0 and nothing failed to compile.
    $log = Join-Path $LogDir ($Name + '.log')
    if (Test-Path $log) { Remove-Item $log -Force }
    $all = @('-batchmode', '-logFile', $log)
    if (-not $NoProject) { $all += @('-projectPath', $ProjectPath) }
    $all += $UnityArgs
    Write-Info "Running Unity in the background ($Name). This can take several minutes; the first time is slowest."
    $code = Start-AndWait $script:UnityExe $all
    $script:LastUnityLog = $log

    $compileErrors = @(Get-UnityLogLines $log 'error CS\d+')
    if ($compileErrors.Count -gt 0) {
        Write-Bad "C# compile errors (see $log):"
        $compileErrors | Select-Object -Unique -First 15 | ForEach-Object { Write-Info $_ }
        Write-Info 'Copy these lines into a Claude chat and ask for a fix, then run this script again.'
        return $false
    }
    foreach ($line in @(Get-UnityLogLines $log '^\[CityDemo\]') | Select-Object -Unique) { Write-Info $line }
    if ($code -ne 0) {
        Write-Info "Unity exited with code $code. Last lines of $log :"
        if (Test-Path $log) { Get-Content $log -Tail 25 | ForEach-Object { Write-Info $_ } }
        return $false
    }
    return $true
}

function Test-LicenseProblem([string]$LogFile) {
    $hits = @(Get-UnityLogLines $LogFile '(?i)(no valid unity editor license|license is not active|licens\w* (error|failed|not found|is invalid)|unable to (acquire|activate).*licen|sign in to unity hub|com\.unity\.editor\.headless)')
    return ($hits.Count -gt 0)
}

function Get-UnityVersionFromExe([string]$Exe) {
    # ...\6000.3.5f1\Editor\Unity.exe -> 6000.3.5f1 (folder name, else the file's version info).
    if (-not $Exe -or -not (Test-Path $Exe)) { return $null }
    $folder = Split-Path (Split-Path $Exe -Parent) -Parent
    $name = Split-Path $folder -Leaf
    if ($name -match '^\d+\.\d+\.\d+[a-z]\d+$') { return $name }
    $info = (Get-Item $Exe).VersionInfo
    if ($info.ProductVersion -match '(\d+\.\d+\.\d+[a-z]\d+)') { return $Matches[1] }
    return $null
}

function Get-InstalledUnity6 {
    $roots = New-Object System.Collections.Generic.List[string]
    $roots.Add((Join-Path $env:ProgramFiles 'Unity\Hub\Editor'))
    $roots.Add((Join-Path $env:ProgramFiles 'Unity\Editors'))
    # Hub's "install location" setting. The Store version keeps its settings in a private AppData copy.
    $settings = @(Join-Path $env:APPDATA 'UnityHub\secondaryInstallPath.json')
    $settings += @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -Filter 'UnityTechnologies.UnityHub_*' -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'LocalCache\Roaming\UnityHub\secondaryInstallPath.json' })
    foreach ($secondary in $settings) {
        if (-not (Test-Path $secondary)) { continue }
        try {
            $p = (Get-Content $secondary -Raw | ConvertFrom-Json)
            if ($p -is [string] -and $p.Trim() -ne '') { $roots.Add($p.Trim()) }
        } catch { }
    }
    $found = @()
    # An editor path you pasted in earlier.
    if (Test-Path $script:UnityPathFile) {
        $exe = (Get-Content $script:UnityPathFile -Raw).Trim()
        $ver = Get-UnityVersionFromExe $exe
        if ($ver -like '6000.*') { $found += [pscustomobject]@{ Version = $ver; Exe = $exe } }
    }
    foreach ($root in $roots) {
        if (-not (Test-Path $root)) { continue }
        foreach ($dir in (Get-ChildItem $root -Directory -Filter '6000.*' -ErrorAction SilentlyContinue)) {
            $exe = Join-Path $dir.FullName 'Editor\Unity.exe'
            if (Test-Path $exe) { $found += [pscustomobject]@{ Version = $dir.Name; Exe = $exe } }
        }
    }
    return @($found | Sort-Object { ConvertTo-SortableVersion $_.Version } -Descending)
}

function ConvertTo-SortableVersion([string]$Version) {
    # 6000.3.5f1 -> 06000.00003.00005.f.00001 so versions sort correctly as text.
    if ($Version -match '^(\d+)\.(\d+)\.(\d+)([a-z])(\d+)') {
        return ('{0:D5}.{1:D5}.{2:D5}.{3}.{4:D5}' -f [int]$Matches[1], [int]$Matches[2], [int]$Matches[3], $Matches[4], [int]$Matches[5])
    }
    return $Version
}

function Get-LatestUnity6Lts {
    # Unity's public release API. Returns @{ Version; Changeset } or $null.
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $url = 'https://services.api.unity.com/unity/editor/release/v1/releases?stream=LTS&platform=WINDOWS&architecture=X86_64&limit=25&order=RELEASE_DATE_DESC'
        $response = Invoke-RestMethod -Uri $url -UseBasicParsing -TimeoutSec 30
        $release = $response.results | Where-Object { $_.version -like '6000.*' } |
            Sort-Object { ConvertTo-SortableVersion $_.version } -Descending | Select-Object -First 1
        if ($release) { return @{ Version = [string]$release.version; Changeset = [string]$release.shortRevision } }
    } catch {
        Write-Info ('Could not ask Unity for the latest LTS version: ' + $_.Exception.Message)
    }
    return $null
}

function Wait-ForUnityToClose {
    # Waits until no Unity editor has this project open (Unity sometimes restarts itself after an import).
    $quietSince = $null
    while ($true) {
        $open = @(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" -ErrorAction SilentlyContinue |
            Where-Object { $_.CommandLine -and $_.CommandLine -like ('*' + $ProjectName + '*') })
        if ($open.Count -gt 0) {
            $quietSince = $null
        } elseif ($null -eq $quietSince) {
            $quietSince = Get-Date
        } elseif (((Get-Date) - $quietSince).TotalSeconds -ge 15) {
            return
        }
        Start-Sleep -Seconds 3
    }
}

function Test-UnityHasProjectOpen {
    $open = @(Get-CimInstance Win32_Process -Filter "Name = 'Unity.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -like ('*' + $ProjectName + '*') })
    return ($open.Count -gt 0)
}

# =====================================================================
# 1. Checks
# =====================================================================

Write-Host ''
Write-Host ' City Block Demo - Windows setup' -ForegroundColor Cyan
Write-Host (' Project folder: ' + $ProjectPath)

Write-Step 'Check this PC'

if ($env:OS -ne 'Windows_NT') { Stop-Setup 'This script is for Windows.' }

foreach ($oneDrive in @($env:OneDrive, $env:OneDriveConsumer, $env:OneDriveCommercial)) {
    if ($oneDrive -and $ParentFolder.StartsWith($oneDrive, [StringComparison]::OrdinalIgnoreCase)) {
        Stop-Setup "$ParentFolder is inside OneDrive ($oneDrive). Use a folder like C:\UnityProjects instead (-ParentFolder)."
    }
}
Write-Ok "$ParentFolder is outside OneDrive."

$drive = Get-PSDrive -Name ($ParentFolder.Substring(0, 1)) -ErrorAction SilentlyContinue
if ($drive) {
    $freeGb = [math]::Round($drive.Free / 1GB)
    if ($freeGb -lt 25) { Write-Warn "Only $freeGb GB free on $($drive.Name):. Unity needs about 25 GB." } else { Write-Ok "$freeGb GB free on $($drive.Name):." }
}

if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    Stop-Setup "winget isn't available. Install 'App Installer' from the Microsoft Store, then run this again."
}
Write-Ok 'winget is available.'

New-Item -ItemType Directory -Force -Path $ParentFolder | Out-Null
New-Item -ItemType Directory -Force -Path $LogDir | Out-Null

# =====================================================================
# 2. Git and Unity Hub
# =====================================================================

Write-Step 'Git and Unity Hub'

$script:GitExe = Get-GitExe
if (-not $script:GitExe) {
    $null = Install-WithWinget 'Git.Git' 'Git'
    $script:GitExe = Get-GitExe
    if (-not $script:GitExe) { Stop-Setup 'Git still isn''t found after installing. Close this window, open a new PowerShell and run the script again.' }
}
Write-Ok ('Git: ' + ((& $script:GitExe --version) -join ' '))

$HubExe = Find-UnityHub
if (-not $HubExe) {
    $null = Install-WithWinget 'Unity.UnityHub' 'Unity Hub'
    for ($i = 0; $i -lt 10 -and -not $HubExe; $i++) {
        $HubExe = Find-UnityHub
        if (-not $HubExe) { Start-Sleep -Seconds 3 }   # the installer can take a moment to finish
    }
    if (-not $HubExe) {
        Write-Warn 'Unity Hub is installed but the script cannot find Unity Hub.exe.'
        Write-Info 'Easiest: open Unity Hub, then in a second PowerShell window run'
        Write-Info '  (Get-Process "Unity Hub" | Select-Object -First 1).Path'
        Write-Info 'and paste the line it prints here. Or press Enter to skip this.'
        $typed = (Read-Host '  Paste the full path to Unity Hub.exe').Trim().Trim('"')
        if ($typed -and (Test-Path $typed) -and $typed -like '*Unity Hub.exe') {
            $HubExe = $typed
            Set-Content -Path $script:HubPathFile -Value $typed
        } elseif ($typed) {
            Write-Warn "That path doesn't point to Unity Hub.exe."
        }
    }
    while (-not $HubExe) {
        Write-Warn 'Unity Hub was not found after the winget install (see its messages above).'
        Write-Info 'Install it by hand instead:'
        Write-Info '  1. In the browser that opens, click "Download for Windows" under Unity Hub.'
        Write-Info '  2. Run the downloaded UnityHubSetup.exe and click through it (the defaults are fine).'
        Write-Info '  3. Untick "Run Unity Hub" at the end if it is offered; this script opens it later.'
        Start-Process 'https://unity.com/download'
        Wait-Enter 'Press Enter when Unity Hub is installed'
        $HubExe = Find-UnityHub
        if (-not $HubExe -and -not (Read-YesNo 'Still not found. Look again?')) {
            Stop-Setup 'Unity Hub is needed. Install it, then run this script again.'
        }
    }
}
Write-Ok "Unity Hub: $HubExe"

# =====================================================================
# 3. Unity sign-in and license (needs you)
# =====================================================================

Write-Step 'Sign in to Unity and activate the free Personal license (you do this part)'

$licenseFiles = @(@(
    (Join-Path $env:ProgramData 'Unity\Unity_lic.ulf'),
    (Join-Path $env:ProgramData 'Unity\licenses')
) | Where-Object { Test-Path $_ })

if ($licenseFiles.Count -gt 0 -and -not (Read-YesNo 'A Unity license seems to be on this PC already. Open Unity Hub to check anyway?' $false)) {
    Write-Ok 'Using the Unity license already on this PC.'
} else {
    Start-Hub
    Write-Info 'Unity Hub is opening. In Unity Hub:'
    Write-Info '  1. Click "Sign in" (top left, or the person icon). Sign in or create a free Unity ID in the browser,'
    Write-Info '     then let the browser open Unity Hub again.'
    Write-Info '  2. If Hub offers a license, choose "Unity Personal" and accept.'
    Write-Info '     If it doesn''t: gear icon (Preferences) > Licenses > Add > "Get a free personal license".'
    Write-Info '  3. If Hub offers to install an editor, click Skip. This script installs the right one.'
    Write-Info '  The Projects list in Hub is empty for now. That is normal: the script creates the project later.'
    Wait-Enter 'Press Enter when you are signed in and the Personal license shows under Licenses'
    Write-Ok 'Unity sign-in done (checked again when the project is created).'
}

# =====================================================================
# 4. Unity 6 LTS editor
# =====================================================================

Write-Step 'Unity 6 LTS editor'

$installed = @(Get-InstalledUnity6)
if ($UnityVersion) { $installed = @($installed | Where-Object { $_.Version -eq $UnityVersion }) }

if ($installed.Count -gt 0) {
    $script:UnityExe = $installed[0].Exe
    Write-Ok ('Unity ' + $installed[0].Version + ' is installed.')
} else {
    $target = $null
    if ($UnityVersion) {
        $target = @{ Version = $UnityVersion; Changeset = '' }
    } else {
        $target = Get-LatestUnity6Lts
    }

    $installedOk = $false
    if ($target -and (Test-StoreHub)) {
        Write-Info ('Newest Unity 6 LTS: ' + $target.Version)
        Write-Info 'Your Unity Hub is the Microsoft Store version, which this script cannot drive from the command line.'
        $target = $null
    }
    if ($target) {
        Write-Info ('Newest Unity 6 LTS: ' + $target.Version)
        if (Read-YesNo ('Install Unity ' + $target.Version + ' through Unity Hub now? It is a large download (several GB).')) {
            Write-Info 'Unity Hub must be closed for this. Close it now: right-click its icon in the taskbar tray (bottom right) > Quit.'
            Wait-Enter 'Press Enter when Unity Hub is closed'
            $hubArgs = @('--', '--headless', 'install', '--version', $target.Version)
            if ($target.Changeset) { $hubArgs += @('--changeset', $target.Changeset) }
            Write-Info 'Downloading and installing. This can take 20-60 minutes; Windows may ask for permission.'
            $null = Start-AndWait $HubExe $hubArgs
            $installed = @(Get-InstalledUnity6)
            if ($installed.Count -gt 0) { $installedOk = $true }
        }
    }

    if (-not $installedOk) {
        Write-Warn 'Install the editor by hand in Unity Hub instead:'
        Write-Info '  Unity Hub > Installs (left) > Install Editor > pick the Unity 6 version marked LTS > Install.'
        Write-Info '  On "Add modules" you can tick Microsoft Visual Studio Community (optional).'
        Start-Hub
        while ($installed.Count -eq 0) {
            Wait-Enter 'Press Enter when the editor install has finished'
            $installed = @(Get-InstalledUnity6)
            if ($installed.Count -eq 0) {
                Write-Warn 'The script cannot find a Unity 6 editor yet.'
                Write-Info 'If Hub shows it as installed: Installs > the gear or three dots next to it > Show in Explorer.'
                Write-Info 'Open the Editor folder, Shift + right-click Unity.exe > Copy as path, and paste it here (or press Enter to wait).'
                $typed = (Read-Host '  Path to Unity.exe').Trim().Trim('"')
                if ($typed) {
                    $ver = Get-UnityVersionFromExe $typed
                    if ($ver -like '6000.*') {
                        Set-Content -Path $script:UnityPathFile -Value $typed
                        $installed = @([pscustomobject]@{ Version = $ver; Exe = $typed })
                    } else {
                        Write-Warn "That isn't a Unity 6 Unity.exe (version: $ver)."
                    }
                }
            }
        }
    }
    $script:UnityExe = $installed[0].Exe
    Write-Ok ('Unity ' + $installed[0].Version + ' is installed.')
}

# =====================================================================
# 5. Project folder and GitHub repo
# =====================================================================

Write-Step 'Create the Unity project and merge the GitHub repo into it'

$versionFile = Join-Path $ProjectPath 'ProjectSettings\ProjectVersion.txt'
if (Test-Path $versionFile) {
    Write-Ok "Unity project already exists at $ProjectPath."
} else {
    if ((Test-Path $ProjectPath) -and (Get-ChildItem $ProjectPath -Force | Select-Object -First 1)) {
        Stop-Setup "$ProjectPath exists, has files in it, but isn't a Unity project. Move or rename it, then run this again."
    }
    $created = $false
    for ($attempt = 1; $attempt -le 3 -and -not $created; $attempt++) {
        $ok = Invoke-UnityBatch 'create-project' @('-quit', '-createProject', $ProjectPath) -NoProject
        if ($ok -and (Test-Path $versionFile)) { $created = $true; break }
        if (Test-LicenseProblem $script:LastUnityLog) {
            Write-Warn 'Unity says there is no active license.'
            Start-Hub
            Write-Info 'In Unity Hub: sign in, then gear icon > Licenses > Add > "Get a free personal license".'
            Wait-Enter 'Press Enter to try again'
        } elseif ($attempt -lt 3) {
            if (-not (Read-YesNo 'Creating the project failed. Try again?')) { break }
        }
        if ((Test-Path $ProjectPath) -and -not (Test-Path $versionFile)) {
            Remove-Item $ProjectPath -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    if (-not $created) { Stop-Setup "Couldn't create the Unity project. See $script:LastUnityLog" }
    Write-Ok "Created the Unity project at $ProjectPath."
}

if (-not (Test-Path (Join-Path $ProjectPath '.git'))) {
    $code = Invoke-Git init -b $Branch
    if ($code -eq 0) { $code = Invoke-Git remote add origin $RepoUrl }
    if ($code -eq 0) { $code = Invoke-Git pull origin $Branch }
    if ($code -eq 0) { $code = Invoke-Git branch -u ('origin/' + $Branch) }
    if ($code -ne 0) { Stop-Setup 'Merging the GitHub repo into the project failed (see the git messages above).' }
    Write-Ok "Merged $RepoUrl ($Branch) into the project."
} else {
    $code = Invoke-Git pull --ff-only origin $Branch
    if ($code -eq 0) { Write-Ok 'Project is a git clone and is up to date with GitHub.' }
    else { Write-Warn 'Could not fast-forward from GitHub (local changes?). Carrying on with what is here.' }
}

if (-not (Test-Path (Join-Path $ProjectPath 'Assets\CityDemo\Editor\CityDemoAutomation.cs'))) {
    Stop-Setup 'Assets\CityDemo\Editor\CityDemoAutomation.cs is missing, so the repo merge did not work.'
}

$versionLine = (Get-Content $versionFile | Where-Object { $_ -like 'm_EditorVersion:*' } | Select-Object -First 1)
Write-Info ("Project's Unity version: " + ($versionLine -replace 'm_EditorVersion:\s*', ''))

if (Test-UnityHasProjectOpen) {
    Write-Warn 'Unity has this project open. Close Unity (File > Exit) so the next steps can run.'
    Wait-ForUnityToClose
}

# =====================================================================
# 6. Packages and URP
# =====================================================================

Write-Step 'Add URP, the Input System and the Test Framework'

if (-not (Invoke-UnityBatch 'install-packages' @('-executeMethod', 'CityDemo.EditorTools.CityDemoAutomation.InstallPackages'))) {
    Stop-Setup "Installing packages failed. See $script:LastUnityLog"
}
Write-Ok 'Packages are installed.'

if (-not (Invoke-UnityBatch 'configure-urp' @('-executeMethod', 'CityDemo.EditorTools.CityDemoAutomation.ConfigureUrp'))) {
    Stop-Setup "Switching the project to URP failed. See $script:LastUnityLog"
}
Write-Ok 'The project uses URP (Universal Render Pipeline).'

# =====================================================================
# 7. Starter Assets (needs you)
# =====================================================================

Write-Step 'Import Starter Assets - ThirdPerson (you do this part)'

$starterAssets = Join-Path $ProjectPath 'Assets\StarterAssets'
while (-not (Test-Path $starterAssets)) {
    Write-Info 'Starter Assets is a free Unity package, but it comes from the Asset Store, so it needs your Unity account.'
    Write-Info ''
    Write-Info '  A. In the browser that opens: sign in (same Unity ID), search "Starter Assets Third Person",'
    Write-Info '     open the one by Unity Technologies and click "Add to My Assets". (Skip if you did this before.)'
    Write-Info '  B. Unity opens with the Package Manager and a box listing the steps:'
    Write-Info '     My Assets > Starter Assets - ThirdPerson > Download > Import > Import.'
    Write-Info '     Say Yes / Install to any "install dependencies" or "enable input system" question.'
    Write-Info '  C. When the import has finished, close Unity (File > Exit). This script then carries on.'
    Wait-Enter 'Press Enter to open the Asset Store and Unity'

    Start-Process 'https://assetstore.unity.com/'
    $p = Start-Process -FilePath $script:UnityExe -ArgumentList ('-projectPath ' + (Format-Arg $ProjectPath) + ' -executeMethod CityDemo.EditorTools.CityDemoAutomation.OpenForStarterAssets') -PassThru
    Write-Info 'Waiting for you to import Starter Assets and close Unity...'
    $p.WaitForExit()
    Wait-ForUnityToClose

    if (-not (Test-Path $starterAssets)) {
        Write-Warn 'Assets\StarterAssets still is not there.'
        if (-not (Read-YesNo 'Try the import again?')) { Stop-Setup 'Starter Assets is needed for the character.' }
    }
}
Write-Ok 'Starter Assets is imported.'

# =====================================================================
# 8. Build the scene and check it
# =====================================================================

Write-Step 'Build the city scene and check it'

if (-not (Invoke-UnityBatch 'build-scene' @('-executeMethod', 'CityDemo.EditorTools.CityDemoAutomation.BuildAndCheck'))) {
    Stop-Setup "Building or checking the scene failed. See $script:LastUnityLog"
}
Write-Ok 'Built Assets/Scenes/CityBlock.unity: city, player, camera and materials look right.'

# =====================================================================
# 9. Play-mode test
# =====================================================================

Write-Step 'Play-mode test: stand, walk and respawn'

$testResults = Join-Path $LogDir 'playmode-results.xml'
if (Test-Path $testResults) { Remove-Item $testResults -Force }
$testOk = Invoke-UnityBatch 'playmode-test' @('-runTests', '-testPlatform', 'PlayMode', '-assemblyNames', 'CityDemo.Tests', '-testResults', $testResults)

$playPassed = $false
if (Test-Path $testResults) {
    [xml]$xml = Get-Content $testResults -Raw
    $run = $xml.SelectSingleNode('/test-run')
    $total = 0
    $failed = 0
    if ($run) {
        $total = [int]$run.GetAttribute('total')
        $failed = [int]$run.GetAttribute('failed')
    }
    if ($total -gt 0 -and $failed -eq 0) {
        $playPassed = $true
        Write-Ok "Play-mode test passed ($total test): the character stands on the street, walks and respawns."
    } else {
        Write-Bad "Play-mode test: $failed of $total failed."
        foreach ($case in $xml.SelectNodes('//test-case[@result="Failed"]')) {
            $msg = $case.SelectSingleNode('failure/message')
            Write-Info ($case.GetAttribute('name') + ': ' + $(if ($msg) { $msg.InnerText.Trim() } else { 'no message' }))
        }
    }
} else {
    Write-Bad "The play-mode test didn't run (no results file). See $script:LastUnityLog"
}
if (-not $playPassed) {
    if (-not (Read-YesNo 'Open the game in Unity anyway so you can look?')) { Stop-Setup 'The play-mode test failed.' }
}

# =====================================================================
# 10. Open the scene and press Play
# =====================================================================

Write-Step 'Open the game in Unity and press Play'

Start-Process -FilePath $script:UnityExe -ArgumentList ('-projectPath ' + (Format-Arg $ProjectPath) + ' -executeMethod CityDemo.EditorTools.CityDemoAutomation.OpenSceneAndPlay') | Out-Null
Write-Info 'Unity is opening the CityBlock scene and will press Play by itself (about a minute).'
Write-Info 'Click inside the Game view, then:'
Write-Info '  Move: W A S D / left stick     Look: mouse / right stick     Jump: Space / A'
Write-Info '  Sprint: Left Shift             Respawn: R / Back             Help panel: F1'
Write-Info '  Esc gives you the mouse back. Press the Play button (top centre) again to stop.'
$walked = Read-YesNo 'Once it is running: can you walk up and down the street with the keyboard and mouse?'
if ($walked) { Write-Ok 'You walked around in Play mode.' } else { Write-Warn 'Walking in Play mode did not work for you.' }

# =====================================================================
# 11. Xbox 360 controller
# =====================================================================

Write-Step 'Xbox 360 controller'

$padOk = $false
if (Read-YesNo 'Check your wired Xbox 360 controller now?') {
    $pads = @()
    for ($try = 1; $try -le 3; $try++) {
        $pads = @(Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object { $_.FriendlyName -match 'Xbox|XINPUT|Game ?controller' })
        if ($pads.Count -gt 0) { break }
        Write-Warn 'Windows does not see a controller yet.'
        Write-Info 'Plug it into a USB port on the PC itself (not a hub). The ring of lights should stop spinning and light one quarter.'
        Wait-Enter 'Press Enter to check again'
    }
    if ($pads.Count -gt 0) {
        Write-Ok ('Windows sees: ' + (($pads | ForEach-Object { $_.FriendlyName } | Select-Object -Unique) -join ', '))
        Write-Info 'Opening joy.cpl: select "Controller (Xbox 360 For Windows)" > Properties and move the sticks and buttons.'
        Start-Process control.exe -ArgumentList 'joy.cpl'
        Write-Info 'Then in Unity (Play mode): the F1 panel top left should say "Controller: Xbox Controller"'
        Write-Info 'and the stick numbers should change when you move the sticks. If not, stop and start Play again.'
        $padOk = Read-YesNo 'Do the sticks move the character and show up in the F1 panel?'
        if ($padOk) { Write-Ok 'Xbox 360 controller works in Play mode.' } else { Write-Warn 'Controller did not work in Play mode. See SETUP_GUIDE Part 7.' }
    } else {
        Write-Warn 'No controller found. See SETUP_GUIDE Part 7 (driver, USB port, joy.cpl).'
    }
} else {
    Write-Warn 'Controller check skipped.'
}

# =====================================================================
# 12. Commit and push
# =====================================================================

Write-Step 'Save the project to GitHub'

if (-not (Read-YesNo 'Commit the whole project (with Starter Assets and .meta files) and push it to GitHub main?')) {
    Write-Warn 'Not committed. Later, in the project folder run: git add -A ; git commit -m "..." ; git push'
    Show-Summary
    exit 0
}

if (Test-UnityHasProjectOpen) {
    Write-Info 'Stop Play mode and close Unity first (File > Exit; save if asked), so everything is written to disk.'
    Wait-ForUnityToClose
}

$name = (& $script:GitExe config --global user.name)
$email = (& $script:GitExe config --global user.email)
if (-not $name -or -not $email) {
    Write-Info 'Git needs a name and email for your commits (they are stored in the history on GitHub).'
    if (-not $name) { $name = Read-Host '  Your name'; & $script:GitExe config --global user.name $name }
    if (-not $email) { $email = Read-Host '  Your email (the one on your GitHub account)'; & $script:GitExe config --global user.email $email }
}

# Tick the finished items in the CLAUDE.md status checklist.
$claudeMd = Join-Path $ProjectPath 'CLAUDE.md'
if (Test-Path $claudeMd) {
    $text = [IO.File]::ReadAllText($claudeMd)
    $ticks = @('- [ ] Git, Unity Hub and Unity 6 LTS installed on the desktop PC',
               '- [ ] Unity project created and this repo merged into it (SETUP_GUIDE Part 4), first full commit pushed')
    if ($playPassed -and $walked) { $ticks += '- [ ] Starter Assets imported, *Build Demo Scene* run, walked around in Play mode' }
    if ($padOk) { $ticks += '- [ ] Xbox 360 controller verified in Play mode (wired)' }
    foreach ($t in $ticks) { $text = $text.Replace($t, ('- [x]' + $t.Substring(5))) }
    if ($playPassed) {
        $text = $text.Replace('but **not yet run inside the Unity editor**.', 'and run in the Unity editor by tools/setup-windows.ps1 (scene build + play-mode test passed).')
    }
    [IO.File]::WriteAllText($claudeMd, $text, (New-Object Text.UTF8Encoding($false)))
}

$code = Invoke-Git add -A
if ($code -eq 0) { $code = Invoke-Git commit -m 'Full Unity project: URP settings, Starter Assets, CityBlock scene' }
if ($code -ne 0) { Write-Warn 'Nothing new to commit, or the commit failed (see above).' }

Write-Info 'Pushing. The first time, a browser window opens so you can sign in to GitHub.'
$code = Invoke-Git push -u origin $Branch
if ($code -ne 0) {
    Write-Info 'Push was rejected; merging what is on GitHub first and trying again.'
    $code = Invoke-Git pull --no-rebase --no-edit origin $Branch
    if ($code -eq 0) { $code = Invoke-Git push -u origin $Branch }
}
if ($code -eq 0) { Write-Ok "Pushed to GitHub ($Branch)." } else { Write-Bad 'Push failed (see the git messages above).' }

Show-Summary
Write-Host ''
Write-Host '  All done. To open the game from Unity Hub next time, add it to the list once:' -ForegroundColor Green
Write-Host ('  Unity Hub > Projects > Add (top right) > Add project from disk > ' + $ProjectPath) -ForegroundColor Green
