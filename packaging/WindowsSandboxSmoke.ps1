$ErrorActionPreference = 'Stop'
$log = 'C:\HP\Output\smoke.log'
Start-Transcript -Path $log -Force
$success = $false
try {
    Write-Host ('Windows PowerShell: ' + $PSVersionTable.PSVersion)
    if (Test-Path (Join-Path $env:LOCALAPPDATA 'HotPotato')) { throw 'Not a clean installation' }
    if (Get-Command hotpotato -ErrorAction SilentlyContinue) { throw 'Hot Potato is already on PATH' }
    Write-Host 'Blank installation confirmed.'
    $bundle = Get-ChildItem 'C:\HP\Input' -Filter '*.zip' | Select-Object -First 1
    $hash = (Get-Content -LiteralPath ($bundle.FullName + '.sha256') -Raw).Split(' ')[0]
    if ((Get-FileHash $bundle.FullName -Algorithm SHA256).Hash -ne $hash) { throw 'Archive hash mismatch' }
    $extract = Join-Path $env:TEMP 'hotpotato-bundle'
    Expand-Archive -LiteralPath $bundle.FullName -DestinationPath $extract
    $manifest = Get-Content -LiteralPath (Join-Path $extract 'release.json') -Raw | ConvertFrom-Json
    $installer = Join-Path $extract 'Install.ps1'
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    Write-Host 'Running documented process-only installer command:'
    & $powershell -NoProfile -ExecutionPolicy Bypass -File $installer | ForEach-Object { Write-Host $_ }
    $installerExit = $LASTEXITCODE
    if ($installerExit -ne 0) { throw 'Installer failed' }
    & $powershell -NoProfile -ExecutionPolicy Bypass -File $installer | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'Reinstallation failed' }
    if (Get-ChildItem (Join-Path $env:LOCALAPPDATA 'HotPotato') -Filter '.previous-*' -Force) { throw 'Previous junction not cleaned up' }
    $env:Path = [Environment]::GetEnvironmentVariable('Path','Machine') + ';' + [Environment]::GetEnvironmentVariable('Path','User')
    $exe = (Get-Command hotpotato.exe -ErrorAction Stop).Source
    Write-Host ('Resolved PATH command: ' + $exe)
    $version = & hotpotato --version
    if ($LASTEXITCODE -ne 0 -or $version.Trim() -ne $manifest.buildVersion) { throw 'Wrong CLI version' }
    Write-Host $version
    $libexec = Join-Path (Split-Path (Split-Path $exe -Parent) -Parent) 'libexec'
    foreach ($tool in 'hotpotato-vm.exe', 'hotpotato-flasher.exe') {
        $reported = & (Join-Path $libexec $tool) --version
        $toolExit = $LASTEXITCODE
        Write-Host ($tool + ': ' + $reported + ', exit ' + $toolExit)
        if ($toolExit -ne 0 -or $reported.Trim() -ne $manifest.buildVersion) { throw ('Packaged tool failed: ' + $tool) }
    }
    & hotpotato --list-sdks | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'SDK inventory failed' }
    $work = Join-Path $env:USERPROFILE 'acceptance'
    New-Item -ItemType Directory -Path $work | Out-Null
    Set-Location $work
    & hotpotato new sandbox-app
    if ($LASTEXITCODE -ne 0) { throw 'Project scaffold failed' }
    Set-Location 'sandbox-app'
    $config = Get-Content hotpotato.toml -Raw
    if ($config -match '(?m)^\s*(name|namespace|type)\s*=') { throw 'Scaffold includes inferable fields' }
    Write-Host $config
    & hotpotato --info | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'Project info failed' }
    & hotpotato build | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'Debug build failed' }
    & hotpotato build --configuration Release | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
    $answer = & hotpotato run SandboxApp.Answer
    if ($LASTEXITCODE -ne 0 -or $answer.Trim() -ne '42') { throw ('Unexpected answer: ' + $answer + ', exit ' + $LASTEXITCODE) }
    Write-Host ('Application returned ' + $answer)
    Write-Host (Get-Content hotpotato.lock -Raw)
    [IO.File]::WriteAllText((Join-Path (Get-Location) 'hotpotato.toml'), ($config -split '\[toolchain\]',2)[0])
    $unversioned = & hotpotato --version
    if ($LASTEXITCODE -ne 0 -or $unversioned.Trim() -ne $manifest.buildVersion) { throw 'Version failed inside unpinned project' }
    & hotpotato build --help
    if ($LASTEXITCODE -ne 0) { throw 'Help failed inside unpinned project' }
    [IO.File]::WriteAllText((Join-Path (Get-Location) 'Standalone.hp'), 'public i32 Answer() { return 7; }')
    & hotpotato compile Standalone.hp
    if ($LASTEXITCODE -ne 0) { throw 'Standalone compile failed inside unpinned project' }
    $standalone = & hotpotato run Standalone.hp Answer
    if ($LASTEXITCODE -ne 0 -or $standalone.Trim() -ne '7') { throw 'Standalone run failed' }
    & hotpotato device list | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'Device listing failed' }
    Remove-Item -LiteralPath 'Standalone.hp'
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $exe
    $psi.Arguments = 'build'
    $psi.WorkingDirectory = (Get-Location).Path
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.RedirectStandardInput = $true
    $child = [Diagnostics.Process]::Start($psi)
    $child.StandardInput.Close()
    $errorText = $child.StandardError.ReadToEnd()
    $child.WaitForExit()
    $buildExit = $child.ExitCode
    $child.Dispose()
    if ($manifest.version.Contains('-')) {
        if ($buildExit -eq 0 -or !$errorText.Contains($manifest.buildVersion) -or !$errorText.Contains('Pin [toolchain].cli')) { throw ('Expected actionable unpinned prerelease project error: ' + $errorText) }
        Write-Host 'Unpinned prerelease project reports exact pin without prompting.'
    }
    else {
        if ($buildExit -ne 0) { throw ('Unpinned stable project build failed: ' + $errorText) }
        Write-Host 'Unpinned project resolves the installed stable CLI.'
    }
    $profile = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\profile.ps1'
    if (!(Test-Path -LiteralPath $profile) -or !(Get-Content $profile -Raw).Contains('hotpotato-completion.ps1')) { throw 'PowerShell completion profile missing' }
    $success = $true
    Write-Host 'CLEAN INSTALL ACCEPTANCE PASSED'
} catch {
    Write-Host ('FAIL: ' + $_.Exception.ToString())
} finally {
    Stop-Transcript
    @{ success = $success; installerExit = $installerExit; version = $version; } | ConvertTo-Json | Set-Content 'C:\HP\Output\result.json'
}
