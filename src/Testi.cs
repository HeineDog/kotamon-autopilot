using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace RaccoltaAutomatica
{
    // Traduce i testi a schermo partendo dall'italiano. Il segno # sta per un numero.
    public static class Testi
    {
        private const string Keys = "COMANDI MOD|Mostra / nascondi comandi|Raccogli intorno a te|Pilota automatico|Segna il garage|Pulisci le carte|Potenzia le carte|PILOTA AUTOMATICO|RACCOLTA|PULIZIA CARTE|POTENZIAMENTO CARTE|ferma|Pezzi|Sacchi|Birre|Carte|Rari|Cumuli|Bonus lanci|Scambi fatti|Carte finite|SOTTO I # NEI CUMULI|qui #|e altri #|attiva|mi sposto|butto il sacco|lancio il sacco|bevo una birra|sta bevendo|attendo il sacco|BIRRE FINITE: aspetto che torni energia|compro birra|raccolgo le carte|prendo un oggetto raro|porto in garage|apro un nuovo cumulo|il cumulo si sta aprendo|faccio ripartire i cumuli|FINITO: cumuli non ancora rigenerabili|RARI A TERRA: vai in garage e premi F9|in pausa (menu)|in attesa della partita|prendi in mano un sacco|SACCO PIENO|ENERGIA FINITA|niente da raccogliere qui|attendo i cumuli|garage segnato|garage non segnato (F9)|garage pieno: posa l oggetto a mano|oggetto da prendere a mano|controlla cosa hai in mano|potenzio le carte|chiudi prima l album|nessun altra carta potenziabile|fermato da te|FINITO|preparo il tavolo|apro il tavolo|pulisco una carta|ricompongo una carta|carta pronta|da pulire #, pezzi #|carta #";

        private static readonly Dictionary<string, string> Table = new Dictionary<string, string>
        {
            { "en", "MOD CONTROLS|Show / hide controls|Collect around you|Autopilot|Mark the garage|Clean cards|Upgrade cards|AUTOPILOT|COLLECTING|CLEANING CARDS|UPGRADING CARDS|to stop|Items|Bags|Beers|Cards|Rares|Piles|Throw bonus|Swaps done|Cards done|UNDER # IN THE PILES|# here|and # more|working|moving|dumping the bag|throwing the bag|drinking a beer|drinking|waiting for the bag|OUT OF BEER: waiting for energy|buying beer|picking up cards|grabbing a rare item|taking it to the garage|opening a new pile|the pile is opening|restarting the piles|DONE: piles can't restart yet|RARES ON THE GROUND: go to the garage and press F9|paused (menu)|waiting for a game|hold a bag|BAG FULL|OUT OF ENERGY|nothing to collect here|waiting for the piles|garage marked|garage not marked (F9)|garage full: drop the item yourself|item to pick up by hand|check what you're holding|upgrading cards|close the album first|no more cards to upgrade|stopped by you|DONE|preparing the table|opening the table|cleaning a card|piecing a card together|card ready|to clean #, parts #|card #" },
            { "fr", "COMMANDES DU MOD|Afficher / masquer les commandes|Ramasser autour de vous|Pilote automatique|Marquer le garage|Nettoyer les cartes|Améliorer les cartes|PILOTE AUTOMATIQUE|RAMASSAGE|NETTOYAGE DES CARTES|AMÉLIORATION DES CARTES|pour arrêter|Objets|Sacs|Bières|Cartes|Rares|Tas|Bonus de lancer|Échanges faits|Cartes finies|MOINS DE # DANS LES TAS|# ici|et # autres|en cours|déplacement|je jette le sac|je lance le sac|je bois une bière|en train de boire|j'attends le sac|PLUS DE BIÈRE : j'attends l'énergie|achat de bière|ramassage des cartes|je prends un objet rare|je l'emmène au garage|ouverture d'un nouveau tas|le tas s'ouvre|je relance les tas|FINI : les tas ne peuvent pas encore repartir|RARES AU SOL : allez au garage et appuyez sur F9|en pause (menu)|en attente d'une partie|prenez un sac en main|SAC PLEIN|PLUS D'ÉNERGIE|rien à ramasser ici|j'attends les tas|garage marqué|garage non marqué (F9)|garage plein : posez l'objet vous-même|objet à prendre à la main|vérifiez ce que vous tenez|amélioration des cartes|fermez d'abord l'album|plus de cartes à améliorer|arrêté par vous|FINI|je prépare la table|j'ouvre la table|je nettoie une carte|je recolle une carte|carte prête|à nettoyer #, morceaux #|carte #" },
            { "de", "MOD-STEUERUNG|Steuerung ein-/ausblenden|In der Nähe sammeln|Autopilot|Garage markieren|Karten reinigen|Karten aufwerten|AUTOPILOT|SAMMELN|KARTENREINIGUNG|KARTENAUFWERTUNG|zum Stoppen|Teile|Säcke|Biere|Karten|Seltene|Haufen|Wurfbonus|Tausche|Fertige Karten|UNTER # IN DEN HAUFEN|# hier|und # weitere|aktiv|bewege mich|entsorge den Sack|werfe den Sack|trinke ein Bier|trinkt gerade|warte auf den Sack|KEIN BIER: warte auf Energie|kaufe Bier|sammle Karten ein|hole einen seltenen Gegenstand|bringe es in die Garage|öffne einen neuen Haufen|Haufen wird geöffnet|starte die Haufen neu|FERTIG: Haufen noch nicht erneuerbar|SELTENES AM BODEN: geh zur Garage und drücke F9|pausiert (Menü)|warte auf ein Spiel|nimm einen Sack in die Hand|SACK VOLL|KEINE ENERGIE|hier gibt es nichts|warte auf die Haufen|Garage markiert|Garage nicht markiert (F9)|Garage voll: bitte selbst ablegen|von Hand aufheben|prüfe, was du hältst|werte Karten auf|schließe zuerst das Album|keine Karten mehr aufwertbar|von dir gestoppt|FERTIG|bereite den Tisch vor|öffne den Tisch|reinige eine Karte|setze eine Karte zusammen|Karte fertig|zu reinigen #, Teile #|Karte #" },
            { "es", "CONTROLES DEL MOD|Mostrar / ocultar controles|Recoger a tu alrededor|Piloto automático|Marcar el garaje|Limpiar cartas|Mejorar cartas|PILOTO AUTOMÁTICO|RECOGIDA|LIMPIEZA DE CARTAS|MEJORA DE CARTAS|para parar|Objetos|Bolsas|Cervezas|Cartas|Raros|Montones|Bonus de tiro|Cambios hechos|Cartas listas|MENOS DE # EN LOS MONTONES|# aquí|y # más|en marcha|me muevo|tiro la bolsa|lanzo la bolsa|bebo una cerveza|bebiendo|espero la bolsa|SIN CERVEZA: espero energía|compro cerveza|recojo las cartas|cojo un objeto raro|lo llevo al garaje|abro un montón nuevo|el montón se está abriendo|reinicio los montones|FIN: los montones aún no se reinician|RAROS EN EL SUELO: ve al garaje y pulsa F9|en pausa (menú)|esperando una partida|coge una bolsa|BOLSA LLENA|SIN ENERGÍA|nada que recoger aquí|espero los montones|garaje marcado|garaje sin marcar (F9)|garaje lleno: deja tú el objeto|objeto para coger a mano|mira qué llevas en la mano|mejorando cartas|cierra antes el álbum|no quedan cartas por mejorar|parado por ti|FIN|preparo la mesa|abro la mesa|limpio una carta|recompongo una carta|carta lista|por limpiar #, trozos #|carta #" },
            { "pt", "COMANDOS DO MOD|Mostrar / ocultar comandos|Apanhar à tua volta|Piloto automático|Marcar a garagem|Limpar cartas|Melhorar cartas|PILOTO AUTOMÁTICO|RECOLHA|LIMPEZA DE CARTAS|MELHORIA DE CARTAS|para parar|Objetos|Sacos|Cervejas|Cartas|Raros|Montes|Bónus de lançamento|Trocas feitas|Cartas prontas|MENOS DE # NOS MONTES|# aqui|e mais #|a trabalhar|a mover-me|a deitar fora o saco|a lançar o saco|a beber uma cerveja|a beber|à espera do saco|SEM CERVEJA: à espera de energia|a comprar cerveja|a apanhar as cartas|a pegar num objeto raro|a levar para a garagem|a abrir um novo monte|o monte está a abrir|a reiniciar os montes|FIM: os montes ainda não reiniciam|RAROS NO CHÃO: vai à garagem e carrega em F9|em pausa (menu)|à espera de um jogo|pega num saco|SACO CHEIO|SEM ENERGIA|nada para apanhar aqui|à espera dos montes|garagem marcada|garagem não marcada (F9)|garagem cheia: pousa tu o objeto|objeto para apanhar à mão|vê o que tens na mão|a melhorar cartas|fecha primeiro o álbum|não há mais cartas para melhorar|parado por ti|FIM|a preparar a mesa|a abrir a mesa|a limpar uma carta|a recompor uma carta|carta pronta|por limpar #, pedaços #|carta #" },
            { "pt-br", "COMANDOS DO MOD|Mostrar / ocultar comandos|Coletar ao seu redor|Piloto automático|Marcar a garagem|Limpar cartas|Melhorar cartas|PILOTO AUTOMÁTICO|COLETA|LIMPEZA DE CARTAS|MELHORIA DE CARTAS|para parar|Itens|Sacos|Cervejas|Cartas|Raros|Pilhas|Bônus de arremesso|Trocas feitas|Cartas prontas|MENOS DE # NAS PILHAS|# aqui|e mais #|trabalhando|me movendo|jogando o saco fora|arremessando o saco|bebendo uma cerveja|bebendo|esperando o saco|SEM CERVEJA: esperando energia|comprando cerveja|pegando as cartas|pegando um item raro|levando para a garagem|abrindo uma nova pilha|a pilha está abrindo|reiniciando as pilhas|FIM: as pilhas ainda não reiniciam|RAROS NO CHÃO: vá à garagem e aperte F9|em pausa (menu)|esperando um jogo|segure um saco|SACO CHEIO|SEM ENERGIA|nada para coletar aqui|esperando as pilhas|garagem marcada|garagem não marcada (F9)|garagem cheia: solte o item você mesmo|item para pegar à mão|veja o que você está segurando|melhorando cartas|feche o álbum primeiro|não há mais cartas para melhorar|parado por você|FIM|preparando a mesa|abrindo a mesa|limpando uma carta|remontando uma carta|carta pronta|para limpar #, pedaços #|carta #" },
            { "nl", "MODBESTURING|Besturing tonen / verbergen|Verzamel om je heen|Automatische piloot|Garage markeren|Kaarten schoonmaken|Kaarten verbeteren|AUTOMATISCHE PILOOT|VERZAMELEN|KAARTEN SCHOONMAKEN|KAARTEN VERBETEREN|om te stoppen|Stuks|Zakken|Bier|Kaarten|Zeldzaam|Hopen|Werpbonus|Ruilen gedaan|Kaarten klaar|ONDER # IN DE HOPEN|# hier|en nog #|bezig|verplaatsen|zak wegdoen|zak gooien|biertje drinken|aan het drinken|wachten op de zak|BIER OP: wachten op energie|bier kopen|kaarten oprapen|zeldzaam voorwerp pakken|naar de garage brengen|nieuwe hoop openen|de hoop gaat open|hopen opnieuw starten|KLAAR: hopen kunnen nog niet herstarten|ZELDZAAM OP DE GROND: ga naar de garage en druk op F9|gepauzeerd (menu)|wachten op een spel|pak een zak vast|ZAK VOL|GEEN ENERGIE|hier valt niets te rapen|wachten op de hopen|garage gemarkeerd|garage niet gemarkeerd (F9)|garage vol: leg het zelf neer|zelf op te rapen voorwerp|kijk wat je vasthoudt|kaarten verbeteren|sluit eerst het album|geen kaarten meer te verbeteren|door jou gestopt|KLAAR|tafel klaarmaken|tafel openen|kaart schoonmaken|kaart in elkaar zetten|kaart klaar|schoon te maken #, stukken #|kaart #" },
            { "no", "MODKONTROLLER|Vis / skjul kontroller|Samle rundt deg|Autopilot|Merk garasjen|Rens kort|Oppgrader kort|AUTOPILOT|SAMLING|KORTRENS|KORTOPPGRADERING|for å stoppe|Ting|Sekker|Øl|Kort|Sjeldne|Hauger|Kastebonus|Bytter gjort|Ferdige kort|UNDER # I HAUGENE|# her|og # til|jobber|flytter meg|tømmer sekken|kaster sekken|drikker en øl|drikker|venter på sekken|TOMT FOR ØL: venter på energi|kjøper øl|plukker opp kort|tar en sjelden ting|bringer den til garasjen|åpner en ny haug|haugen åpnes|starter haugene på nytt|FERDIG: haugene kan ikke startes ennå|SJELDENT PÅ BAKKEN: gå til garasjen og trykk F9|pauset (meny)|venter på et spill|ta en sekk i hånden|SEKKEN ER FULL|TOM FOR ENERGI|ingenting å samle her|venter på haugene|garasje merket|garasje ikke merket (F9)|garasjen er full: legg fra deg selv|må plukkes opp for hånd|sjekk hva du holder|oppgraderer kort|lukk albumet først|ingen flere kort å oppgradere|stoppet av deg|FERDIG|gjør klar bordet|åpner bordet|renser et kort|setter sammen et kort|kort klart|å rense #, deler #|kort #" },
            { "cs", "OVLÁDÁNÍ MODU|Zobrazit / skrýt ovládání|Sbírat kolem sebe|Autopilot|Označit garáž|Čistit karty|Vylepšit karty|AUTOPILOT|SBĚR|ČIŠTĚNÍ KARET|VYLEPŠOVÁNÍ KARET|pro zastavení|Kusy|Pytle|Piva|Karty|Vzácné|Hromady|Bonus za hod|Výměny|Hotové karty|POD # V HROMADÁCH|# zde|a dalších #|pracuji|přesouvám se|vyhazuji pytel|házím pytel|piju pivo|pije|čekám na pytel|DOŠLO PIVO: čekám na energii|kupuji pivo|sbírám karty|beru vzácný předmět|nesu do garáže|otevírám novou hromadu|hromada se otevírá|obnovuji hromady|HOTOVO: hromady zatím nelze obnovit|VZÁCNÉ NA ZEMI: jdi do garáže a stiskni F9|pozastaveno (menu)|čekám na hru|vezmi do ruky pytel|PYTEL JE PLNÝ|DOŠLA ENERGIE|tady není co sbírat|čekám na hromady|garáž označena|garáž není označena (F9)|garáž je plná: polož předmět sám|předmět k ručnímu sebrání|zkontroluj, co držíš|vylepšuji karty|nejdřív zavři album|žádné další karty k vylepšení|zastaveno tebou|HOTOVO|připravuji stůl|otevírám stůl|čistím kartu|skládám kartu|karta hotova|k čištění #, kousky #|karta #" },
            { "pl", "STEROWANIE MODA|Pokaż / ukryj sterowanie|Zbieraj wokół siebie|Autopilot|Oznacz garaż|Czyść karty|Ulepsz karty|AUTOPILOT|ZBIERANIE|CZYSZCZENIE KART|ULEPSZANIE KART|aby zatrzymać|Sztuki|Worki|Piwa|Karty|Rzadkie|Sterty|Premia za rzut|Wymiany|Gotowe karty|PONIŻEJ # W STERTACH|# tutaj|i jeszcze #|pracuję|przemieszczam się|wyrzucam worek|rzucam worek|piję piwo|pije|czekam na worek|BRAK PIWA: czekam na energię|kupuję piwo|zbieram karty|biorę rzadki przedmiot|zanoszę do garażu|otwieram nową stertę|sterta się otwiera|odnawiam sterty|KONIEC: stert nie można jeszcze odnowić|RZADKIE NA ZIEMI: idź do garażu i naciśnij F9|pauza (menu)|czekam na grę|weź worek do ręki|WOREK PEŁNY|BRAK ENERGII|nie ma tu nic do zebrania|czekam na sterty|garaż oznaczony|garaż nieoznaczony (F9)|garaż pełny: odłóż przedmiot samodzielnie|przedmiot do podniesienia ręcznie|sprawdź, co trzymasz|ulepszam karty|najpierw zamknij album|brak kart do ulepszenia|zatrzymane przez ciebie|KONIEC|przygotowuję stół|otwieram stół|czyszczę kartę|składam kartę|karta gotowa|do czyszczenia #, kawałki #|karta #" },
            { "tr", "MOD KONTROLLERİ|Kontrolleri göster / gizle|Çevrendekileri topla|Otomatik pilot|Garajı işaretle|Kartları temizle|Kartları yükselt|OTOMATİK PİLOT|TOPLAMA|KART TEMİZLEME|KART YÜKSELTME|ile durdur|Parça|Torba|Bira|Kart|Nadir|Yığın|Atış bonusu|Takas|Biten kart|YIĞINLARDA # ALTI|burada #|ve # tane daha|çalışıyor|yer değiştiriyor|torbayı boşaltıyor|torbayı fırlatıyor|bira içiyor|içiyor|torbayı bekliyor|BİRA BİTTİ: enerji bekleniyor|bira alıyor|kartları topluyor|nadir eşya alıyor|garaja götürüyor|yeni yığın açıyor|yığın açılıyor|yığınları yeniliyor|BİTTİ: yığınlar henüz yenilenemiyor|YERDE NADİR EŞYA: garaja git ve F9'a bas|duraklatıldı (menü)|oyun bekleniyor|eline bir torba al|TORBA DOLU|ENERJİ BİTTİ|burada toplanacak bir şey yok|yığınlar bekleniyor|garaj işaretlendi|garaj işaretlenmedi (F9)|garaj dolu: eşyayı kendin bırak|elle alınacak eşya|elinde ne olduğuna bak|kartları yükseltiyor|önce albümü kapat|yükseltilecek kart kalmadı|sen durdurdun|BİTTİ|masayı hazırlıyor|masayı açıyor|kart temizliyor|kartı birleştiriyor|kart hazır|temizlenecek #, parça #|kart #" },
            { "ru", "УПРАВЛЕНИЕ МОДОМ|Показать / скрыть управление|Собирать вокруг|Автопилот|Отметить гараж|Чистить карты|Улучшить карты|АВТОПИЛОТ|СБОР|ЧИСТКА КАРТ|УЛУЧШЕНИЕ КАРТ|для остановки|Предметы|Мешки|Пиво|Карты|Редкие|Кучи|Бонус за броски|Обменов|Готовых карт|МЕНЬШЕ # В КУЧАХ|здесь #|и ещё #|работаю|перемещаюсь|выбрасываю мешок|бросаю мешок|пью пиво|пьёт|жду мешок|ПИВО КОНЧИЛОСЬ: жду энергию|покупаю пиво|собираю карты|беру редкий предмет|несу в гараж|открываю новую кучу|куча открывается|обновляю кучи|ГОТОВО: кучи пока нельзя обновить|РЕДКОЕ НА ЗЕМЛЕ: идите в гараж и нажмите F9|пауза (меню)|жду игру|возьмите мешок в руки|МЕШОК ПОЛОН|НЕТ ЭНЕРГИИ|здесь нечего собирать|жду кучи|гараж отмечен|гараж не отмечен (F9)|гараж полон: положите предмет сами|предмет нужно взять вручную|проверьте, что у вас в руках|улучшаю карты|сначала закройте альбом|больше нечего улучшать|остановлено вами|ГОТОВО|готовлю стол|открываю стол|чищу карту|собираю карту из кусочков|карта готова|чистить #, кусочков #|карта #" },
            { "uk", "КЕРУВАННЯ МОДОМ|Показати / сховати керування|Збирати навколо|Автопілот|Позначити гараж|Чистити картки|Покращити картки|АВТОПІЛОТ|ЗБИРАННЯ|ЧИЩЕННЯ КАРТОК|ПОКРАЩЕННЯ КАРТОК|щоб зупинити|Предмети|Мішки|Пиво|Картки|Рідкісні|Купи|Бонус за кидки|Обмінів|Готових карток|МЕНШЕ # У КУПАХ|тут #|і ще #|працюю|переміщуюся|викидаю мішок|кидаю мішок|п'ю пиво|п'є|чекаю на мішок|ПИВО СКІНЧИЛОСЯ: чекаю на енергію|купую пиво|збираю картки|беру рідкісний предмет|несу в гараж|відкриваю нову купу|купа відкривається|оновлюю купи|ГОТОВО: купи ще не можна оновити|РІДКІСНЕ НА ЗЕМЛІ: йдіть у гараж і натисніть F9|пауза (меню)|чекаю на гру|візьміть мішок у руки|МІШОК ПОВНИЙ|НЕМАЄ ЕНЕРГІЇ|тут нічого збирати|чекаю на купи|гараж позначено|гараж не позначено (F9)|гараж повний: покладіть предмет самі|предмет треба взяти вручну|перевірте, що у вас у руках|покращую картки|спочатку закрийте альбом|більше нічого покращувати|зупинено вами|ГОТОВО|готую стіл|відкриваю стіл|чищу картку|складаю картку|картка готова|чистити #, шматків #|картка #" },
            { "ja", "MOD操作|操作の表示／非表示|周りを回収|自動操縦|ガレージを登録|カードを掃除|カードを強化|自動操縦|回収|カード掃除|カード強化|で停止|個数|ゴミ袋|ビール|カード|レア|ゴミ山|投げボーナス|交換回数|完了カード|ゴミ山にある#個未満|ここに#|他#種|作業中|移動中|袋を捨てています|袋を投げています|ビールを飲んでいます|飲んでいます|袋を待っています|ビール切れ：エネルギー待ち|ビールを購入中|カードを回収中|レアアイテムを取得中|ガレージへ運搬中|新しいゴミ山を開いています|ゴミ山を準備中|ゴミ山を再生成中|完了：まだ再生成できません|レアが落ちています：ガレージでF9を押してください|一時停止中（メニュー）|ゲーム開始待ち|袋を持ってください|袋が満杯|エネルギー切れ|ここには何もありません|ゴミ山を待っています|ガレージを登録しました|ガレージ未登録（F9）|ガレージが満杯：自分で置いてください|手で拾うアイテム|手に持っている物を確認|カードを強化中|先にアルバムを閉じてください|強化できるカードはありません|停止しました|完了|テーブルを準備中|テーブルを開いています|カードを掃除中|カードを修復中|カード完成|掃除待ち#、かけら#|カード#" },
            { "ko", "모드 조작|조작 표시 / 숨기기|주변 수집|자동 조종|차고 지정|카드 청소|카드 강화|자동 조종|수집|카드 청소|카드 강화|정지|개수|봉투|맥주|카드|희귀|더미|던지기 보너스|교환 횟수|완료 카드|더미 속 #개 미만|여기 #|외 #종|작업 중|이동 중|봉투 버리는 중|봉투 던지는 중|맥주 마시는 중|마시는 중|봉투 기다리는 중|맥주 없음: 에너지 기다리는 중|맥주 구매 중|카드 줍는 중|희귀 아이템 줍는 중|차고로 옮기는 중|새 더미 여는 중|더미가 열리는 중|더미 재생성 중|완료: 아직 더미를 재생성할 수 없음|희귀 아이템 있음: 차고에서 F9를 누르세요|일시 정지 (메뉴)|게임 대기 중|봉투를 드세요|봉투 가득 참|에너지 없음|여기에는 주울 것이 없음|더미 기다리는 중|차고 지정됨|차고 미지정 (F9)|차고 가득 참: 직접 내려놓으세요|직접 주워야 할 아이템|손에 든 것을 확인하세요|카드 강화 중|먼저 앨범을 닫으세요|강화할 카드 없음|직접 정지함|완료|테이블 준비 중|테이블 여는 중|카드 청소 중|카드 맞추는 중|카드 완성|청소할 카드 #, 조각 #|카드 #" },
            { "zh", "模组操作|显示 / 隐藏操作|收集周围垃圾|自动驾驶|标记车库|清洁卡牌|升级卡牌|自动驾驶|收集|清洁卡牌|升级卡牌|停止|件数|垃圾袋|啤酒|卡牌|稀有|垃圾堆|投掷奖励|交换次数|完成卡牌|垃圾堆中不足#的种类|此处#|还有#种|运行中|移动中|正在丢垃圾袋|正在投掷垃圾袋|正在喝啤酒|正在喝|等待垃圾袋|啤酒喝完：等待体力恢复|正在买啤酒|正在捡卡牌|正在拿稀有物品|正在送往车库|正在打开新垃圾堆|垃圾堆正在打开|正在重置垃圾堆|完成：垃圾堆暂时无法重置|地上有稀有物品：去车库按F9|已暂停（菜单）|等待进入游戏|请拿起垃圾袋|垃圾袋已满|体力耗尽|这里没有可收集的东西|等待垃圾堆|车库已标记|车库未标记（F9）|车库已满：请自行放下物品|需手动拾取的物品|看看你手里拿着什么|正在升级卡牌|请先关闭卡册|没有可升级的卡牌|已由你停止|完成|正在准备桌子|正在打开桌子|正在清洁卡牌|正在拼合卡牌|卡牌已完成|待清洁#，碎片#|卡牌#" },
        };

        // Solo per l'italiano: gli apostrofi che mancano nei testi di partenza.
        private static readonly Dictionary<string, string> Italian = new Dictionary<string, string>
        {
            { "garage pieno: posa l oggetto a mano", "garage pieno: posa l'oggetto a mano" },
            { "chiudi prima l album", "chiudi prima l'album" },
            { "nessun altra carta potenziabile", "nessun'altra carta potenziabile" },
        };

        // Messaggi rari: in inglese per tutte le lingue diverse dall'italiano.
        private static readonly Dictionary<string, string> Rare = new Dictionary<string, string>
        {
            { "personaggio non trovato", "character not found" },
            { "collezione non trovata", "collection not found" },
            { "collezione non disponibile", "collection not available" },
            { "salvataggio non pronto", "save not ready" },
            { "album aperto", "album open" },
            { "scambio non riuscito, copie ripristinate", "swap failed, copies restored" },
            { "errore dopo lo scambio", "error after the swap" },
            { "errore", "error" },
        };

        public static string Current { get; private set; } = "it";
        private static Dictionary<string, string> _map = Build("it");
        private static Regex _regex = Compile(_map);
        private static readonly Dictionary<string, string> Cache = new Dictionary<string, string>();

        public static IEnumerable<string> Languages { get { return Table.Keys; } }
        public static int KeyCount { get { return Keys.Split('|').Length; } }
        public static int Count(string language) { return Table[language].Split('|').Length; }

        // Dal codice o dal nome della lingua del gioco a quella della mod.
        public static string Pick(string code, string name)
        {
            string c = (code ?? "").Trim().ToLowerInvariant().Replace('_', '-'), n = (name ?? "").Trim().ToLowerInvariant();
            if (c.StartsWith("pt-br") || (n.Contains("portug") && n.Contains("bra"))) return "pt-br";
            if (c.StartsWith("nb") || c.StartsWith("nn") || n.StartsWith("norw") || n.StartsWith("norsk")) return "no";
            int dash = c.IndexOf('-');
            string s = dash > 0 ? c.Substring(0, dash) : c;
            if (s == "it" || Table.ContainsKey(s)) return s;
            string[] names = { "italian", "it", "engl", "en", "fren", "fr", "germ", "de", "span", "es", "portug", "pt", "dutch", "nl", "czech", "cs",
                "pol", "pl", "turk", "tr", "russ", "ru", "ukr", "uk", "japan", "ja", "kor", "ko", "chin", "zh" };
            for (int i = 0; i < names.Length; i += 2) if (n.StartsWith(names[i]) || n.Contains("simplified") && names[i] == "chin") return names[i + 1];
            return "en";
        }

        // Ritorna true se la lingua e cambiata.
        public static bool Use(string language)
        {
            if (language == Current) return false;
            _map = Build(language);
            _regex = Compile(_map);
            Cache.Clear();
            Current = language;
            return true;
        }

        public static string Tr(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string done;
            if (Cache.TryGetValue(text, out done)) return done;
            if (Cache.Count > 400) Cache.Clear();
            done = _regex.Replace(text, Swap);
            Cache[text] = done;
            return done;
        }

        private static string Swap(Match m)
        {
            string key = Regex.Replace(m.Value, "[0-9]+", "#"), value;
            if (!_map.TryGetValue(m.Value, out value) && !_map.TryGetValue(key, out value)) return m.Value;
            if (value.IndexOf('#') < 0) return value;
            MatchCollection numbers = Regex.Matches(m.Value, "[0-9]+");
            var s = new StringBuilder();
            int n = 0;
            foreach (char ch in value) s.Append(ch == '#' && n < numbers.Count ? numbers[n++].Value : ch.ToString());
            return s.ToString();
        }

        private static Dictionary<string, string> Build(string language)
        {
            if (language == "it") return new Dictionary<string, string>(Italian);
            var map = new Dictionary<string, string>(Rare);
            string[] keys = Keys.Split('|'), values = Table[language].Split('|');
            for (int i = 0; i < keys.Length && i < values.Length; i++) map[keys[i]] = values[i];
            return map;
        }

        private static Regex Compile(Dictionary<string, string> map)
        {
            var keys = new List<string>(map.Keys);
            keys.Sort((a, b) => b.Length.CompareTo(a.Length));
            var parts = new List<string>();
            foreach (string k in keys) parts.Add(Regex.Escape(k).Replace("\\#", "[0-9]+").Replace("#", "[0-9]+"));
            return new Regex("(?<!\\w)(?:" + string.Join("|", parts) + ")(?!\\w)");
        }
    }
}
