# Works both games' Play screens through their own controls (--play-check), with stand-in installs (empty files, no
# game) and the real Clear Skies from its latest release. Prints the checks; exits 1 if any failed.
param([Parameter(Mandatory)][string]$Exe, [string]$Shots)
$ErrorActionPreference = 'Stop'
$root = "$PWD\play"
New-Item -ItemType Directory -Force "$root\cs", "$root\sw", "$root\totk\romfs\Pack" | Out-Null
gh release download -R devall96/ClearSkies -p 'ClearSkies-*.zip' -D "$root\cs" --clobber
Expand-Archive (Get-ChildItem "$root\cs\*.zip" | Select-Object -First 1).FullName -DestinationPath "$root\cs\app" -Force
$cs = (Get-ChildItem "$root\cs\app" -Recurse -Filter ClearSkies.exe | Select-Object -First 1).FullName
"Clear Skies: $cs"
New-Item -ItemType File -Force "$root\sw\savagewind.exe", "$root\totk\totk.exe", "$root\totk\totk-install.json", "$root\totk\romfs\Pack\ZsDic.pack.zs" | Out-Null
# a made-up save for each (Save files is checked too); TOTK's needs the right form, so the app's own stand-in makes it
New-Item -ItemType Directory -Force "$root\sw\save\save_0\0" | Out-Null
Set-Content "$root\sw\save\save_0\0\game_data.sav" 'made-up'
$env:SLATECOMPANION_DATA = "$root\data-fake"
Start-Process $Exe -ArgumentList '--totk-fake', "`"$root\fake`"" -NoNewWindow -Wait
Copy-Item "$root\fake\TOTK\profile" "$root\totk\profile" -Recurse -Force
$failed = $false
foreach ($g in 'botw', 'totk') {
  $d = "$root\data-$g"
  New-Item -ItemType Directory -Force "$d\totk" | Out-Null
  @{ game = $g; games = @('botw', 'totk'); setupSeen = $true; useLauncher = $true; checkUpdatesOnStart = $false
     savageWindFolders = @("$root\sw"); gameProgram = "$root\sw\savagewind.exe"; clearSkiesProgram = $cs } | ConvertTo-Json | Set-Content "$d\settings.json"
  @{ installFolder = "$root\totk"; clearSkiesProgram = $cs } | ConvertTo-Json | Set-Content "$d\totk\settings.json"
  $env:SLATECOMPANION_DATA = $d
  $args2 = @('--play-check'); if ($Shots) { $args2 += "`"$Shots`"" }
  Start-Process $Exe -ArgumentList $args2 -Wait -RedirectStandardOutput "$root\$g.txt"
  $out = Get-Content "$root\$g.txt" -Raw
  "== $g"; $out
  if (-not $out -or -not $out.Contains('play-check: all passed')) { $failed = $true; Get-Content "$d\logs\*.log" -ErrorAction SilentlyContinue | Select-Object -Last 30 }
}
if ($failed) { exit 1 }
