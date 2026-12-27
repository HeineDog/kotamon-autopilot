# Returns the game's folder, looking for it in the Steam libraries when it is not given.
param([string]$GameDir)
$ErrorActionPreference = 'Stop'

# Steam lists its library folders in a file, and each library has a manifest for every installed game.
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
$GameDir
