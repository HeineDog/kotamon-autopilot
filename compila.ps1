# Compila la mod. Con -Installa la copia anche nel gioco, che deve essere chiuso.
param([string]$Gioco, [switch]$Installa)
$ErrorActionPreference = 'Stop'
$qui = $PSScriptRoot

if (-not $Gioco) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if ($steam) {
        $elenco = Select-String -LiteralPath "$steam\steamapps\libraryfolders.vdf" -Pattern '"path"\s+"(.+)"'
        foreach ($riga in $elenco) {
            $libreria = $riga.Matches[0].Groups[1].Value -replace '\\\\', '\'
            $manifesto = "$libreria\steamapps\appmanifest_4294490.acf"
            if (Test-Path -LiteralPath $manifesto) {
                $nome = (Select-String -LiteralPath $manifesto -Pattern '"installdir"\s+"(.+)"').Matches[0].Groups[1].Value
                $Gioco = "$libreria\steamapps\common\$nome"
            }
        }
    }
}
if (-not $Gioco -or -not (Test-Path -LiteralPath "$Gioco\Kotamon.exe")) { throw 'Kotamon non trovato: indica la cartella con -Gioco' }
if (-not (Test-Path -LiteralPath "$Gioco\BepInEx\interop\Project.dll")) { throw 'Installa BepInEx 6 IL2CPP e avvia il gioco una volta, poi riprova' }

# Il percorso del gioco contiene virgole, che confondono il compilatore: si lavora su copie.
$lib = "$qui\lib"
if (Test-Path -LiteralPath $lib) { Remove-Item -LiteralPath $lib -Recurse -Force }
New-Item -ItemType Directory "$lib\gioco", "$lib\dotnet" | Out-Null
function Copy-Managed($da, $a, $filtro) {
    foreach ($f in Get-ChildItem -LiteralPath $da -Filter *.dll) {
        if ($filtro -and $f.Name -notmatch $filtro) { continue }
        try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName) } catch { continue }
        [IO.File]::Copy($f.FullName, "$a\$($f.Name)", $true)
    }
}
Copy-Managed "$Gioco\dotnet" "$lib\dotnet"
Copy-Managed "$Gioco\BepInEx\core" "$lib\gioco" '^(BepInEx|0Harmony|Il2CppInterop\.(Runtime|Common))'
Copy-Managed "$Gioco\BepInEx\interop" "$lib\gioco"
[IO.File]::Copy("$Gioco\BepInEx\core\Mono.Cecil.dll", "$lib\Mono.Cecil.dll", $true)

dotnet build "$qui\src\RaccoltaAutomatica.csproj" -c Release -o "$qui\dist" -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Compilazione non riuscita' }

# Unity elimina dal gioco le funzioni che non usa: qui si controlla che la mod non ne chiami nessuna.
dotnet build "$qui\strumenti\controllo" -c Release -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'Il controllo non si compila' }
$esito = dotnet "$qui\strumenti\controllo\bin\Release\net10.0\controllo.dll" "$qui\dist\RaccoltaAutomatica.dll" "$lib\gioco" "$lib\dotnet"
if ($LASTEXITCODE -ne 0 -or -not ($esito -match '^checked')) { throw 'Controllo non riuscito' }
$esito
if ($esito -match '^MISSING') { throw 'La mod usa funzioni che nel gioco non ci sono' }

if ($Installa) {
    if (Get-Process Kotamon -ErrorAction SilentlyContinue) { throw 'Chiudi Kotamon prima di installare' }
    $plugin = "$Gioco\BepInEx\plugins"
    [void][IO.Directory]::CreateDirectory($plugin)
    [IO.File]::Copy("$qui\dist\RaccoltaAutomatica.dll", "$plugin\RaccoltaAutomatica.dll", $true)
    'Installata nel gioco'
}
'Fatto: dist\RaccoltaAutomatica.dll'