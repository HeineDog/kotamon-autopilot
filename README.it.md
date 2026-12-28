# Kotamon Autopilot

[English](README.md) | **Italiano**

Mod non ufficiale per **KOTAMON** (Steam, giocatore singolo) che automatizza la raccolta della spazzatura e la gestione delle carte. Nata per il trofeo dei 1000 pezzi di ogni tipo di rifiuto.

## Comandi

| Tasto | Funzione |
|---|---|
| F4 | Vende i doppioni delle carte di cui hai già la Foil. Va premuto due volte: la prima mostra solo quante carte e quanti soldi. Tiene sempre una Foil e non vende mai Limited, carte senza Foil e, con una carta marcata, quelle della stessa rarità. Le vendite non si annullano |
| F5 | Mostra / nascondi l'elenco dei comandi |
| F6 | Apre i pacchi di carte che hai, poi spende tutti i soldi per comprarne altri e apre anche quelli (va premuto due volte) |
| F7 | Raccoglie i rifiuti intorno a te |
| F8 | Pilota automatico |
| F9 | Segna il punto del garage dove lasciare i rari. Con una carta aperta nell'album: mostra quanti pacchetti servono per la prossima copia e per la Foil, e quanto è rara la carta in media. Finché una carta è marcata i numeri restano a schermo e seguono ogni cambiamento, F10 si ferma appena una carta pulita la avvicina, e F11 calcola prima quali potenziamenti la avvicinano di più e lascia fuori gli altri; poi suggerisce quali doppioni vendere per avvicinarla ancora, senza vendere nulla. Un altro F9 toglie il segno |
| F10 | Pulisce e ricompone le carte, gratis |
| F11 | Potenzia le carte (3 copie uguali diventano 1 migliore) |

I testi seguono la lingua scelta nel gioco (17 lingue).

## Cosa fa il pilota automatico

1. Raccoglie i rifiuti, dando la precedenza ai tipi vicini ancora sotto i 1000.
2. Quando il sacco è pieno, lo lancia nel compattatore dal punto con il bonus migliore.
3. Beve birra quando finisce l'energia e ricompra la scorta quando è a zero.
4. Finiti i rifiuti, raccoglie le carte e porta in garage gli oggetti rari, pacchi di carte compresi.
5. Apre un nuovo cumulo e, quando sono finiti tutti, li fa ripartire.

## Cosa non è "pulito"

La mod usa le funzioni del gioco e i trofei scattano raggiungendo davvero le quantità, ma alcune cose sono scorciatoie:

- **Il pilota si teletrasporta**, non cammina.
- **I sacchi lanciati sono guidati:** la rotta viene corretta in volo. Se un lancio fallisce, il sacco viene spostato sopra il compattatore e prende comunque il bonus.
- **La pulizia delle carte con F10 è gratis**, mentre i pulsanti automatici del gioco costano.
- **La birra si compra in blocco**, al prezzo normale ma senza passare dal distributore.

## Attenzione ai cumuli

Aprire un cumulo cancella ciò che resta in quello vecchio, quindi il pilota non lo fa finché vede carte o rari a terra.

## Installazione

1. Installa [BepInEx 6 IL2CPP x64](https://builds.bepinex.dev/projects/bepinex_be), build 794 o successiva, nella cartella del gioco.
2. Avvia il gioco una volta e chiudilo: BepInEx genera le librerie che servono.
3. Compila e installa, a gioco chiuso:

```powershell
.\build.ps1 -Install
```

Serve il .NET SDK 10. Se lo script non trova il gioco, indica la cartella con `-GameDir "percorso"`.

**Prima di usarla fai una copia dei salvataggi**, in `%USERPROFILE%\AppData\LocalLow\KotaMota Games\Kotamon`. Steam Cloud sincronizza anche un salvataggio rovinato.

Per toglierla, cancella `BepInEx\plugins\KotamonAutopilot.dll`.

## Configurazione

Dopo il primo avvio, in `BepInEx\config\heinedog.kotamon.autopilot.cfg`:

| Voce | Predefinito | Significato |
|---|---|---|
| `Radius` | 4 | Distanza di raccolta, in metri |
| `Target` | 1000 | Pezzi per tipo richiesti dal trofeo |
| `MoneyReserve` | 0 | Soldi da non spendere in birra e pacchi |
| `ThrowBags` | true | Lancia i sacchi invece di consegnarli |
| `ShowControls` | true | Mostra l'elenco dei comandi |
| `CommandFile` | false | Accetta comandi anche da un file |
| `Garage` | vuoto | Punto segnato con F9 |

## Comandi da file

Con `CommandFile = true` la mod si può comandare con uno script, anche con il gioco in secondo piano:

```powershell
.\tools\send-command.ps1 clean, upgrade, 'autopilot on'
```

I comandi vengono eseguiti in fila: `clean` (come F10), `upgrade` (F11), `packs` (F6), `sell` (F4, senza chiedere), `sell value` (cosa venderebbe, senza vendere), `forecast` (di nuovo per la carta marcata con F9, senza aprire pacchetti), `autopilot on`, `autopilot off` (F8) e `stop`, che svuota la coda e ferma tutto. Serve una partita caricata. La mod li legge da `BepInEx\autopilot-commands.txt` sul tuo PC e scrive i risultati in `BepInEx\LogOutput.log`; non apre nulla verso la rete.

## Struttura

- `src/Plugin.cs`: punto di partenza e impostazioni
- `src/Collector.cs`: tasti e ciclo principale; in cima elenca cosa fa ognuno degli altri file `Collector.*.cs`
- `src/Texts.cs`, `src/Translations.cs`: traduzione dei testi a schermo e le traduzioni vere e proprie
- `src/Hotkey.cs`, `src/GlobalUsings.cs`: tasti della tastiera e namespace comuni a tutti i file
- `tools/check-calls`: verifica che la mod non chiami funzioni assenti dal gioco
- `tools/check-texts`: verifica che ogni lingua abbia tutti i testi
- `tools/find-game.ps1`, `tools/send-command.ps1`: trovano il gioco e inviano i comandi alla mod
- `build.ps1`: copia le librerie dal gioco, compila, controlla e installa

Le librerie del gioco non sono incluse: lo script le copia dalla tua installazione in `lib/`, che Git ignora.

Provata con Kotamon su Unity 6000.4.1f1. Un aggiornamento del gioco può romperla: di solito basta avviarlo una volta e ricompilare.

## Licenza

[MIT](LICENSE). Progetto non ufficiale, senza alcun legame con KotaMota Games o Polnoch. KOTAMON e i suoi contenuti appartengono ai rispettivi proprietari.
