# Kotamon Autopilot

[English](README.md) | **Italiano**

Mod non ufficiale per **KOTAMON** (Steam, giocatore singolo) che automatizza la raccolta della spazzatura e la gestione delle carte. Nata per il trofeo dei 1000 pezzi di ogni tipo di rifiuto.

## Comandi

| Tasto | Funzione |
|---|---|
| F6 | Mostra / nascondi l'elenco dei comandi |
| F7 | Raccoglie i rifiuti intorno a te |
| F8 | Pilota automatico |
| F9 | Segna il punto del garage dove lasciare i rari |
| F10 | Pulisce e ricompone le carte, gratis |
| F11 | Potenzia le carte (3 copie uguali diventano 1 migliore) |

I testi seguono la lingua scelta nel gioco (17 lingue).

## Cosa fa il pilota automatico

1. Raccoglie i rifiuti, dando la precedenza ai tipi vicini ancora sotto i 1000.
2. Quando il sacco è pieno, lo lancia nel compattatore dal punto con il bonus migliore.
3. Beve birra quando finisce l'energia e ricompra la scorta quando è a zero.
4. Finiti i rifiuti, raccoglie le carte e porta gli oggetti rari in garage.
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
.\compila.ps1 -Installa
```

Serve il .NET SDK 10. Se lo script non trova il gioco, indica la cartella con `-Gioco "percorso"`.

**Prima di usarla fai una copia dei salvataggi**, in `%USERPROFILE%\AppData\LocalLow\KotaMota Games\Kotamon`. Steam Cloud sincronizza anche un salvataggio rovinato.

Per toglierla, cancella `BepInEx\plugins\RaccoltaAutomatica.dll`.

## Configurazione

Dopo il primo avvio, in `BepInEx\config\locale.kotamon.raccolta.cfg`:

| Voce | Predefinito | Significato |
|---|---|---|
| `Raggio` | 4 | Distanza di raccolta, in metri |
| `Obiettivo` | 1000 | Pezzi per tipo richiesti dal trofeo |
| `RiservaSoldi` | 0 | Soldi da non spendere in birra |
| `LanciaSacchi` | true | Lancia i sacchi invece di consegnarli |
| `MostraComandi` | true | Mostra l'elenco dei comandi |
| `Garage` | vuoto | Punto segnato con F9 |

## Struttura

- `src/RaccoltaAutomatica.cs`: la mod
- `src/Testi.cs`: le traduzioni
- `strumenti/controllo`: verifica che la mod non chiami funzioni assenti dal gioco
- `strumenti/prova_testi`: verifica che ogni lingua abbia tutti i testi
- `compila.ps1`: copia le librerie dal gioco, compila, controlla e installa

Le librerie del gioco non sono incluse: lo script le copia dalla tua installazione in `lib/`, che Git ignora.

Provata con Kotamon su Unity 6000.4.1f1. Un aggiornamento del gioco può romperla: di solito basta avviarlo una volta e ricompilare.

## Licenza

[MIT](LICENSE). Progetto non ufficiale, senza alcun legame con KotaMota Games o Polnoch. KOTAMON e i suoi contenuti appartengono ai rispettivi proprietari.
