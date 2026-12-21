# JW Library del telefono sul PC, in tempo reale

Apre sul PC, in una finestra ridimensionabile, la **JW Library del tuo telefono Android**.
L'archivio è uno solo, quello del telefono: note, evidenziazioni, segnalibri e preferiti sono subito gli stessi
sui due schermi, senza backup.

> **Non aggiorna la JW Library di Windows.** L'app
> [non permette di sincronizzare i dispositivi](https://www.jw.org/en/online-help/jw-library/windows/faqs/)
> e Android impedisce agli altri programmi di leggere il suo archivio.
> Sul PC userai questa finestra al posto dell'app di Windows.

## Prima di tutto: forse ti basta Windows

Su alcuni telefoni Samsung, HONOR, OPPO, ASUS, vivo e Xiaomi lo fa già **Collegamento al telefono**, l'app inclusa in Windows
([telefoni supportati](https://support.microsoft.com/it-it/topic/dispositivi-supportati-per-le-esperienze-collegamento-al-telefono-cb044172-87aa-9e41-d446-c4ac83ce8807)).
Collega il telefono, apri la sezione **App** e scegli JW Library: se si apre, non ti serve altro.

## 1. Prepara il telefono (una volta sola)

1. Apri Impostazioni → **Informazioni sullo smartphone** e tocca 7 volte **Numero build**
   (sui Samsung: Informazioni sul telefono → Informazioni software). Compare il menu **Opzioni sviluppatore**.
2. Nelle **Opzioni sviluppatore** attiva una di queste voci:
   - **Debug USB**, per collegare il telefono con il cavo: è il modo più semplice;
   - **Debug wireless**, per collegarlo senza cavo: serve Android 11 o successivo, con telefono e PC sulla stessa rete.

## 2. Avvia sul PC

1. Scarica il progetto (**Code → Download ZIP**), estrai lo zip e apri la cartella `jw-library-sync`.
2. Fai doppio clic su **`avvia.bat`**. Se Windows mostra un avviso, scegli **Esegui**
   (oppure **Ulteriori informazioni → Esegui comunque**).
   La prima volta scarica da solo [scrcpy](https://github.com/Genymobile/scrcpy), il programma gratuito che mostra il telefono sul PC.
3. La prima volta autorizza il PC:
   - con il cavo: sul telefono spunta **Consenti sempre da questo computer** e tocca **Consenti**;
   - senza cavo: premi **A** e segui le istruzioni.

Per averlo sul desktop: tasto destro su `avvia.bat` → Mostra altre opzioni → Invia a → Desktop (crea collegamento).

## Uso di tutti i giorni

- **Dal telefono al PC**: doppio clic su `avvia.bat`. L'app passa nella finestra.
- **Dal PC al telefono**: chiudi la finestra. L'app torna sul telefono.
- Se riapri JW Library dal telefono senza chiudere la finestra, sul PC resta ferma l'ultima immagine.
  Per riportare l'app sul PC, fai di nuovo doppio clic su `avvia.bat`.
- Il tasto destro del mouse torna indietro. Copia e incolla funzionano tra PC e telefono.
- Finché la finestra è aperta, l'audio del telefono esce dal PC (Android 11 o successivo).

## Se hai già note nella JW Library di Windows

Uniscile a quelle del telefono, una volta sola:

1. Crea un backup dalla JW Library del telefono e uno da quella di Windows. Conserva i due file originali.
2. Apri uno dei due con [JWLManager](https://github.com/erykjj/jwlmanager), trascinaci sopra l'altro, scegli **Unire** e salva.
3. Ripristina sul telefono il file unito.

## Se qualcosa non va

| Problema | Cosa fare |
|---|---|
| Con il cavo non trova il telefono | Prova un altro cavo: alcuni servono solo a ricaricare. Se non basta, collegalo senza cavo. |
| Senza cavo non trova il telefono | Controlla che telefono e PC siano sulla stessa rete. Se Windows chiede il permesso per `adb`, consentilo. Poi premi **I** e scrivi l'indirizzo a mano. |
| Ieri funzionava, oggi non lo trova | Android può spegnere il **Debug wireless** quando il telefono si riavvia o cambia rete: riattivalo. Per averlo tra i pulsanti rapidi: Opzioni sviluppatore → **Riquadri sviluppatore per impostazioni rapide**. |
| La finestra resta vuota o ferma | Sblocca il telefono e fai di nuovo doppio clic su `avvia.bat`. |
| Su Xiaomi, Redmi e POCO mouse e tastiera non rispondono | Attiva anche **Debug USB (impostazioni di sicurezza)**. |

## Da sapere

- Il telefono deve essere acceso e collegato: senza telefono non c'è JW Library sul PC.
- Con Android 9 o precedente vedi lo schermo del telefono invece di una finestra separata.
  Con Android 10, 11 e 12 tieni il telefono sbloccato; dal 13 in poi di solito lo schermo può restare spento.
- Con il debug attivo, un PC autorizzato può controllare il telefono: autorizza solo il tuo e disattiva il debug quando non ti serve.
  Alcune app bancarie potrebbero non aprirsi finché è attivo.
- PC e telefono comunicano direttamente: le tue note non passano da Internet.
- Non è un prodotto ufficiale di JW Library.

**Per disinstallarlo** cancella questa cartella e `%LOCALAPPDATA%\jw-library-sync` (se risulta in uso, riavvia prima il PC),
poi disattiva le Opzioni sviluppatore.
