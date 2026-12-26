# Builds the mod. With -Install it also copies it into the game, which must be closed.
param([string]$GameDir, [switch]$Install)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot

if (-not $GameDir) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $list = Select-String -LiteralPath "$steam\steamapps\libraryfolders.vdf" -Pattern '"path"\s+"(.+)"'
        foreach ($line in $list) {
            $library = $line.Matches[0].Groups[1].Value -replace '\\\\', '\'
            $manifest = "$library\steamapps\appmanifest_4294490.acf"
            if (Test-Path -LiteralPath $manifest) {
                $name = (Select-String -LiteralPath $manifest -Pattern '"installdir"\s+"(.+)"').Matches[0].Groups[1].Value
                $GameDir = "$library\steamapps\common\$name"
            }
        }
    }
}
if (-not $GameDir -or -not (Test-Path -LiteralPath "$GameDir\Kotamon.exe")) { throw 'KOTAMON not found: pass its folder with -GameDir' }
if (-not (Test-Path -LiteralPath "$GameDir\BepInEx\interop\Project.dll")) { throw 'Install BepInEx 6 IL2CPP and start the game once, then try again' }

# The game's path contains commas, which confuse the compiler: work on copies.
$lib = "$here\lib"
if (Test-Path -LiteralPath $lib) { Remove-Item -LiteralPath $lib -Recurse -Force }
New-Item -ItemType Directory "$lib\game", "$lib\dotnet" | Out-Null
function Copy-Managed($from, $to, $filter) {
    foreach ($f in Get-ChildItem -LiteralPath $from -Filter *.dll) {
        if ($filter -and $f.Name -notmatch $filter) { continue }
        try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName) } catch { continue }
        [IO.File]::Copy($f.FullName, "$to\$($f.Name)", $true)
    }
}
Copy-Managed "$GameDir\dotnet" "$lib\dotnet"
Copy-Managed "$GameDir\BepInEx\core" "$lib\game" '^(BepInEx|0Harmony|Il2CppInterop\.(Runtime|Common))'
Copy-Managed "$GameDir\BepInEx\interop" "$lib\game"
[IO.File]::Copy("$GameDir\BepInEx\core\Mono.Cecil.dll", "$lib\Mono.Cecil.dll", $true)

dotnet build "$here\src\KotamonAutopilot.csproj" -c Release -o "$here\dist" -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }

# Unity strips unused functions from the game: check that the mod doesn't call any of them.
dotnet build "$here\tools\check-calls" -c Release -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'The call checker does not build' }
$result = dotnet "$here\tools\check-calls\bin\Release\net10.0\check-calls.dll" "$here\dist\KotamonAutopilot.dll" "$lib\game" "$lib\dotnet"
if ($LASTEXITCODE -ne 0 -or -not ($result -match '^checked')) { throw 'The call check failed' }
$result
if ($result -match '^MISSING') { throw 'The mod uses functions that are missing from the game' }

if ($Install) {
    if (Get-Process Kotamon -ErrorAction SilentlyContinue) { throw 'Close KOTAMON before installing' }
    $plugins = "$GameDir\BepInEx\plugins"
    [void][IO.Directory]::CreateDirectory($plugins)
    [IO.File]::Copy("$here\dist\KotamonAutopilot.dll", "$plugins\KotamonAutopilot.dll", $true)
    # Name used up to version 3.8.2: two copies would clash.
    if (Test-Path -LiteralPath "$plugins\RaccoltaAutomatica.dll") { Remove-Item -LiteralPath "$plugins\RaccoltaAutomatica.dll" }
    'Installed in the game'
}
'Done: dist\KotamonAutopilot.dll'