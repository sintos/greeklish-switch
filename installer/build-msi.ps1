# Φτιάχνει το GreeklishSwitch-<έκδοση>.msi με τον Windows Installer, χωρίς άλλα εργαλεία.
#   .\installer\build-msi.ps1                 φτιάχνει την εφαρμογή και το dist\GreeklishSwitch-<έκδοση>.msi
#   -TestBuild                                με άλλο όνομα, φάκελο και κωδικούς, για δοκιμή δίπλα σε κανονικό αντίγραφο
# Εγκαθίσταται μόνο για τον τρέχοντα χρήστη, οπότε δεν ζητά δικαιώματα διαχειριστή.
param([string]$Out, [switch]$TestBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if (-not $Out) { $Out = Join-Path $root 'dist' }
$name = if ($TestBuild) { 'GreeklishSwitchTest' } else { 'GreeklishSwitch' }

& (Join-Path $root 'build.ps1') -Out $Out -TestBuild:$TestBuild
$exe = Join-Path $Out 'GreeklishSwitch.exe'
$info = Get-Item $exe
$version = ([version]$info.VersionInfo.FileVersion).ToString(3)
$msi = Join-Path $Out "$name-$version.msi"
if (Test-Path $msi) { Remove-Item $msi }

# Οι κωδικοί που πρέπει να μένουν ίδιοι σε όλες τις εκδόσεις προκύπτουν από σταθερά ονόματα.
function Get-FixedGuid([string]$key) {
    $md5 = [Security.Cryptography.MD5]::Create()
    '{' + (New-Object Guid (,$md5.ComputeHash([Text.Encoding]::UTF8.GetBytes("$name/$key")))).ToString().ToUpper() + '}'
}
$productCode = '{' + [guid]::NewGuid().ToString().ToUpper() + '}'
$upgradeCode = Get-FixedGuid 'upgrade'

# --- συμπιεσμένο αρχείο (cabinet) με το πρόγραμμα
$work = Join-Path ([IO.Path]::GetTempPath()) ('gsmsi_' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
try {
    & makecab.exe /D CompressionType=LZX $exe (Join-Path $work 'app.cab') | Out-Null
    if ($LASTEXITCODE) { throw 'makecab failed' }
    # Το makecab αποθηκεύει το όνομα του αρχείου και το πακέτο το αναζητά με το κλειδί File, άρα τα δύο είναι ίδια.
    $fileKey = 'GreeklishSwitch.exe'

    # --- βάση δεδομένων
    $installer = New-Object -ComObject WindowsInstaller.Installer
    # Το COM δεν δέχεται τιμές που έχει «τυλίξει» η PowerShell, οπότε πρώτα ξετυλίγονται.
    function Get-Raw($values) {
        $raw = New-Object 'object[]' @($values).Count
        for ($i = 0; $i -lt $raw.Length; $i++) { if ($null -ne $values[$i]) { $raw[$i] = $values[$i].PSObject.BaseObject } }
        , $raw
    }
    function Invoke-Com($object, [string]$method, $arguments) {
        $raw = if ($null -eq $arguments) { $null } else { Get-Raw $arguments }
        $object.GetType().InvokeMember($method, 'InvokeMethod', $null, $object, $raw)
    }
    function Set-Com($object, [string]$property, $arguments) {
        [void]$object.GetType().InvokeMember($property, 'SetProperty', $null, $object, (Get-Raw $arguments))
    }
    $db = Invoke-Com $installer 'OpenDatabase' @($msi, 3)   # δημιουργία

    function Invoke-Sql([string]$sql, $record) {
        $view = Invoke-Com $db 'OpenView' @($sql)
        if ($record) { [void](Invoke-Com $view 'Execute' @($record)) } else { [void](Invoke-Com $view 'Execute' $null) }
        [void](Invoke-Com $view 'Close' $null)
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($view)
    }
    function New-Table([string]$table, [string]$columns, [string]$key) { Invoke-Sql "CREATE TABLE ``$table`` ($columns PRIMARY KEY $key)" }
    # Τιμές: κείμενα, ακέραιοι, $null ή FileInfo για δεδομένα αρχείου.
    function Add-Row([string]$table, [string[]]$columns, $values) {
        $record = Invoke-Com $installer 'CreateRecord' @($values.Count)
        for ($i = 0; $i -lt $values.Count; $i++) {
            $v = $values[$i]
            if ($null -eq $v) { continue }
            if ($v -is [IO.FileInfo]) { [void](Invoke-Com $record 'SetStream' @(($i + 1), $v.FullName)) }
            elseif ($v -is [int]) { Set-Com $record 'IntegerData' @(($i + 1), $v) }
            else { Set-Com $record 'StringData' @(($i + 1), [string]$v) }
        }
        $cols = ($columns | ForEach-Object { "``$_``" }) -join ', '
        $marks = (@('?') * $values.Count) -join ', '
        Invoke-Sql "INSERT INTO ``$table`` ($cols) VALUES ($marks)" $record
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($record)
    }

    New-Table 'Property' '`Property` CHAR(72) NOT NULL, `Value` CHAR(0) NOT NULL LOCALIZABLE' '`Property`'
    New-Table 'Directory' '`Directory` CHAR(72) NOT NULL, `Directory_Parent` CHAR(72), `DefaultDir` CHAR(255) NOT NULL LOCALIZABLE' '`Directory`'
    New-Table 'Component' '`Component` CHAR(72) NOT NULL, `ComponentId` CHAR(38), `Directory_` CHAR(72) NOT NULL, `Attributes` SHORT NOT NULL, `Condition` CHAR(255), `KeyPath` CHAR(72)' '`Component`'
    New-Table 'Feature' '`Feature` CHAR(38) NOT NULL, `Feature_Parent` CHAR(38), `Title` CHAR(64) LOCALIZABLE, `Description` CHAR(255) LOCALIZABLE, `Display` SHORT, `Level` SHORT NOT NULL, `Directory_` CHAR(72), `Attributes` SHORT NOT NULL' '`Feature`'
    New-Table 'FeatureComponents' '`Feature_` CHAR(38) NOT NULL, `Component_` CHAR(72) NOT NULL' '`Feature_`, `Component_`'
    New-Table 'File' '`File` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL LOCALIZABLE, `FileSize` LONG NOT NULL, `Version` CHAR(72), `Language` CHAR(20), `Attributes` SHORT, `Sequence` SHORT NOT NULL' '`File`'
    New-Table 'Media' '`DiskId` SHORT NOT NULL, `LastSequence` SHORT NOT NULL, `DiskPrompt` CHAR(64) LOCALIZABLE, `Cabinet` CHAR(255), `VolumeLabel` CHAR(32), `Source` CHAR(72)' '`DiskId`'
    New-Table 'Registry' '`Registry` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL LOCALIZABLE, `Name` CHAR(255) LOCALIZABLE, `Value` CHAR(0) LOCALIZABLE, `Component_` CHAR(72) NOT NULL' '`Registry`'
    New-Table 'Shortcut' '`Shortcut` CHAR(72) NOT NULL, `Directory_` CHAR(72) NOT NULL, `Name` CHAR(128) NOT NULL LOCALIZABLE, `Component_` CHAR(72) NOT NULL, `Target` CHAR(72) NOT NULL, `Arguments` CHAR(255), `Description` CHAR(255) LOCALIZABLE, `Hotkey` SHORT, `Icon_` CHAR(72), `IconIndex` SHORT, `ShowCmd` SHORT, `WkDir` CHAR(72)' '`Shortcut`'
    New-Table 'RemoveFile' '`FileKey` CHAR(72) NOT NULL, `Component_` CHAR(72) NOT NULL, `FileName` CHAR(255) LOCALIZABLE, `DirProperty` CHAR(72) NOT NULL, `InstallMode` SHORT NOT NULL' '`FileKey`'
    New-Table 'Upgrade' '`UpgradeCode` CHAR(38) NOT NULL, `VersionMin` CHAR(20), `VersionMax` CHAR(20), `Language` CHAR(255), `Attributes` LONG NOT NULL, `Remove` CHAR(255), `ActionProperty` CHAR(72) NOT NULL' '`UpgradeCode`, `VersionMin`, `VersionMax`, `Language`, `Attributes`'
    New-Table 'LaunchCondition' '`Condition` CHAR(255) NOT NULL, `Description` CHAR(255) NOT NULL LOCALIZABLE' '`Condition`'
    New-Table 'RegLocator' '`Signature_` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL, `Name` CHAR(255), `Type` SHORT' '`Signature_`'
    New-Table 'Signature' '`Signature` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL, `MinVersion` CHAR(20), `MaxVersion` CHAR(20), `MinSize` LONG, `MaxSize` LONG, `MinDate` LONG, `MaxDate` LONG, `Languages` CHAR(255)' '`Signature`'
    New-Table 'AppSearch' '`Property` CHAR(72) NOT NULL, `Signature_` CHAR(72) NOT NULL' '`Property`, `Signature_`'
    New-Table 'Binary' '`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL' '`Name`'
    New-Table 'Icon' '`Name` CHAR(72) NOT NULL, `Data` OBJECT NOT NULL' '`Name`'
    New-Table 'CustomAction' '`Action` CHAR(72) NOT NULL, `Type` SHORT NOT NULL, `Source` CHAR(72), `Target` CHAR(255)' '`Action`'
    foreach ($t in 'InstallExecuteSequence', 'InstallUISequence', 'AdminExecuteSequence') {
        New-Table $t '`Action` CHAR(72) NOT NULL, `Condition` CHAR(255), `Sequence` SHORT' '`Action`'
    }

    $properties = [ordered]@{
        ProductCode = $productCode; UpgradeCode = $upgradeCode; ProductName = $name; ProductVersion = $version
        Manufacturer = 'GreeklishSwitch'; ProductLanguage = '1032'
        LIMITUI = '1'               # απλό παράθυρο προόδου, χωρίς οδηγό
        ARPNOMODIFY = '1'; ARPPRODUCTICON = 'app.ico'
        MSIRMSHUTDOWN = '0'
        SecureCustomProperties = 'NEWERFOUND;OLDPRODUCT'
    }
    foreach ($p in $properties.Keys) { Add-Row 'Property' @('Property', 'Value') @($p, $properties[$p]) }

    $dir = @('Directory', 'Directory_Parent', 'DefaultDir')
    Add-Row 'Directory' $dir @('TARGETDIR', $null, 'SourceDir')
    Add-Row 'Directory' $dir @('LocalAppDataFolder', 'TARGETDIR', '.')
    Add-Row 'Directory' $dir @('ProgramsDir', 'LocalAppDataFolder', 'Programs')
    Add-Row 'Directory' $dir @('INSTALLDIR', 'ProgramsDir', "GREEKL~1|$name")
    Add-Row 'Directory' $dir @('ProgramMenuFolder', 'TARGETDIR', '.')

    # Ιδιότητα 4: το key path είναι τιμή του μητρώου, όπως απαιτούν τα Windows για αρχεία ανά χρήστη.
    $comp = @('Component', 'ComponentId', 'Directory_', 'Attributes', 'Condition', 'KeyPath')
    Add-Row 'Component' $comp @('App', (Get-FixedGuid 'app'), 'INSTALLDIR', 4, $null, 'InstallPath')
    # Σε αναβάθμιση, η εκκίνηση με τα Windows μένει μόνο αν ο χρήστης την είχε ακόμη ενεργή.
    Add-Row 'Component' $comp @('Startup', (Get-FixedGuid 'startup'), 'INSTALLDIR', 4, 'OLDSTARTUP OR NOT OLDPRODUCT', 'Startup')

    Add-Row 'Feature' @('Feature', 'Feature_Parent', 'Title', 'Description', 'Display', 'Level', 'Directory_', 'Attributes') @('Main', $null, $name, $null, 1, 1, 'INSTALLDIR', 0)
    foreach ($c in 'App', 'Startup') { Add-Row 'FeatureComponents' @('Feature_', 'Component_') @('Main', $c) }

    Add-Row 'File' @('File', 'Component_', 'FileName', 'FileSize', 'Version', 'Language', 'Attributes', 'Sequence') @($fileKey, 'App', 'GREEKL~1.EXE|GreeklishSwitch.exe', [int]$info.Length, $info.VersionInfo.FileVersion, '0', 512, 1)
    Add-Row 'Media' @('DiskId', 'LastSequence', 'DiskPrompt', 'Cabinet', 'VolumeLabel', 'Source') @(1, 1, $null, '#app.cab', $null, $null)
    Add-Row '_Streams' @('Name', 'Data') @('app.cab', (Get-Item (Join-Path $work 'app.cab')))

    $run = 'Software\Microsoft\Windows\CurrentVersion\Run'
    $reg = @('Registry', 'Root', 'Key', 'Name', 'Value', 'Component_')
    Add-Row 'Registry' $reg @('InstallPath', 1, "Software\$name", 'InstallPath', '[INSTALLDIR]', 'App')
    Add-Row 'Registry' $reg @('Startup', 1, $run, $name, '"[INSTALLDIR]GreeklishSwitch.exe"', 'Startup')
    Add-Row 'RegLocator' @('Signature_', 'Root', 'Key', 'Name', 'Type') @('StartupValue', 1, $run, $name, 2)
    Add-Row 'AppSearch' @('Property', 'Signature_') @('OLDSTARTUP', 'StartupValue')

    Add-Row 'Shortcut' @('Shortcut', 'Directory_', 'Name', 'Component_', 'Target', 'Arguments', 'Description', 'Hotkey', 'Icon_', 'IconIndex', 'ShowCmd', 'WkDir') @('StartMenu', 'ProgramMenuFolder', "GREEKL~1|$name", 'App', '[INSTALLDIR]GreeklishSwitch.exe', $null, $null, $null, 'app.ico', 0, 1, 'INSTALLDIR')
    Add-Row 'Icon' @('Name', 'Data') @('app.ico', (Get-Item (Join-Path $root 'src\app.ico')))
    # Αφαιρεί τον φάκελο στην απεγκατάσταση, αν είναι άδειος (το settings.json διατηρείται).
    Add-Row 'RemoveFile' @('FileKey', 'Component_', 'FileName', 'DirProperty', 'InstallMode') @('RemoveDir', 'App', $null, 'INSTALLDIR', 2)

    $up = @('UpgradeCode', 'VersionMin', 'VersionMax', 'Language', 'Attributes', 'Remove', 'ActionProperty')
    Add-Row 'Upgrade' $up @($upgradeCode, $null, $version, $null, 512, $null, 'OLDPRODUCT')   # έως και αυτή την έκδοση
    Add-Row 'Upgrade' $up @($upgradeCode, $version, $null, $null, 2, $null, 'NEWERFOUND')     # νεότερη: μόνο εντοπισμός
    Add-Row 'LaunchCondition' @('Condition', 'Description') @('Installed OR NOT NEWERFOUND', 'A newer version of [ProductName] is already installed.')

    # Το ίδιο το πρόγραμμα κλείνει το αντίγραφο που τρέχει (--exit) πριν αλλάξουν ή αφαιρεθούν αρχεία.
    Add-Row 'Binary' @('Name', 'Data') @('AppExe', $info)
    $ca = @('Action', 'Type', 'Source', 'Target')
    Add-Row 'CustomAction' $ca @('CloseRunning', 66, 'AppExe', '--exit')      # το exe είναι στον πίνακα Binary, το αποτέλεσμα αγνοείται
    Add-Row 'CustomAction' $ca @('StartApp', 210, $fileKey, '')              # το εγκατεστημένο exe, χωρίς αναμονή

    $seq = @('Action', 'Condition', 'Sequence')
    $execute = @(
        @('FindRelatedProducts', $null, 25), @('AppSearch', $null, 50), @('LaunchConditions', $null, 100),
        @('CostInitialize', $null, 800), @('FileCost', $null, 900), @('CostFinalize', $null, 1000),
        @('CloseRunning', $null, 1399), @('InstallValidate', $null, 1400), @('RemoveExistingProducts', $null, 1450),
        @('InstallInitialize', $null, 1500), @('ProcessComponents', $null, 1600), @('UnpublishFeatures', $null, 1800),
        @('RemoveRegistryValues', $null, 2600), @('RemoveShortcuts', $null, 3200), @('RemoveFiles', $null, 3500),
        @('InstallFiles', $null, 4000), @('CreateShortcuts', $null, 4500), @('WriteRegistryValues', $null, 5000),
        @('RegisterUser', $null, 6000), @('RegisterProduct', $null, 6100), @('PublishFeatures', $null, 6300),
        @('PublishProduct', $null, 6400), @('InstallFinalize', $null, 6600),
        @('StartApp', 'NOT REMOVE AND NOT NOLAUNCH', 6601))
    foreach ($r in $execute) { Add-Row 'InstallExecuteSequence' $seq $r }
    foreach ($r in @(@('FindRelatedProducts', $null, 25), @('AppSearch', $null, 50), @('LaunchConditions', $null, 100),
        @('CostInitialize', $null, 800), @('FileCost', $null, 900), @('CostFinalize', $null, 1000), @('ExecuteAction', $null, 1300))) { Add-Row 'InstallUISequence' $seq $r }
    foreach ($r in @(@('CostInitialize', $null, 800), @('FileCost', $null, 900), @('CostFinalize', $null, 1000),
        @('InstallValidate', $null, 1400), @('InstallInitialize', $null, 1500), @('InstallAdminPackage', $null, 3900),
        @('InstallFiles', $null, 4000), @('InstallFinalize', $null, 6600))) { Add-Row 'AdminExecuteSequence' $seq $r }

    # --- στοιχεία σύνοψης
    $summary = $db.GetType().InvokeMember('SummaryInformation', 'GetProperty', $null, $db, @(20))
    Set-Com $summary 'Property' @(2, 'Installation Database')
    Set-Com $summary 'Property' @(3, "$name $version")
    Set-Com $summary 'Property' @(4, 'GreeklishSwitch')
    Set-Com $summary 'Property' @(7, 'x64;1032')
    Set-Com $summary 'Property' @(9, ('{' + [guid]::NewGuid().ToString().ToUpper() + '}'))
    Set-Com $summary 'Property' @(14, 500)   # χρειάζεται Windows Installer 5
    Set-Com $summary 'Property' @(15, 10)    # συμπιεσμένο (2) + χωρίς δικαιώματα διαχειριστή (8)
    [void](Invoke-Com $summary 'Persist' $null)
    [void](Invoke-Com $db 'Commit' $null)
    foreach ($o in $summary, $db, $installer) { [void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($o) }
    "Built $msi"
}
finally {
    [GC]::Collect(); [GC]::WaitForPendingFinalizers()
    Remove-Item -Recurse -Force $work
}
