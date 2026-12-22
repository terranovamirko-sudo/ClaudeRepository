# Sincronizza JW Library

Tiene uguali le note della **JW Library del telefono Android** e della **JW Library di Windows**, da solo e in tutte e due le direzioni. Non devi più creare e ripristinare backup.

Passano da un dispositivo all'altro note, evidenziazioni, etichette, preferiti, segnalibri e risposte scritte nelle pubblicazioni. Le playlist no.

## Da sapere prima

- **Non è un programma ufficiale.** La licenza di JW Library non ammette l'uso con altri programmi che vi accedono: se usarlo lo decidi tu.
- **Non è istantaneo.** Le modifiche passano poco dopo che chiudi JW Library, con PC e telefono accesi e collegati fra loro.
- **È stato provato** con le vere app di JW Library, ma su telefoni simulati (Android 14, 16 e 17). Su un vero Galaxy Z Fold8 non ancora.
- **Un aggiornamento di JW Library può bloccarlo.** Se succede si ferma e te lo dice: le note restano dove sono.

## 1. Prepara il PC

1. Installa JW Library dal Microsoft Store e aprila almeno una volta.
2. Fai clic destro sul file zip di questo programma → **Proprietà**. Se in basso c'è **Annulla blocco**, mettici la spunta e premi OK.
3. Estrai lo zip in una cartella che non sposterai.
4. Fai doppio clic su **`avvia.bat`**. Si apre una finestra che ti guida.

La prima volta scarica da solo lo strumento di Google che fa parlare PC e telefono.

## 2. Prepara il telefono (una volta sola)

Sui telefoni Samsung:

1. **Impostazioni → Sicurezza e privacy → Blocco automatico**: disattivalo. Impedisce questo tipo di collegamento.
2. **Impostazioni → Informazioni sul telefono → Informazioni software**: tocca 7 volte **Versione build**.
3. **Impostazioni → Opzioni sviluppatore**: attiva **Debug USB**.
4. Collega il telefono al PC con il cavo. Alla domanda **Consentire debug USB?** spunta **Consenti sempre da questo computer** e tocca **Consenti**.

## 3. La prima sincronizzazione

1. Chiudi JW Library sul telefono e premi **Inizia** nella finestra.
   La prima volta unisce tutto e non cancella niente. Se una nota è diversa sui due dispositivi resta la più recente, e l'altro testo finisce in un file che puoi leggere.
2. Quando ha finito, premi **Usa il Wi-Fi** se vuoi fare a meno del cavo. Sul telefono spunta **Consenti sempre su questa rete** e tocca **Consenti**.

## Ogni giorno

Usa JW Library come sempre. Il programma parte insieme a Windows e resta vicino all'orologio.

- **Dal telefono al PC**: le modifiche passano un paio di minuti dopo che esci da JW Library, o dopo mezzo minuto se la chiudi dalle app recenti. Il telefono può restare bloccato.
- **Dal PC al telefono**: passano circa un minuto dopo che hai finito di scrivere, o entro qualche minuto se JW Library resta aperta sul PC.
- **Se JW Library è aperta sul PC**, le novità del telefono compaiono solo dopo averla riaperta. Il programma ti avvisa: premi **Chiudi e riapri JW Library**.
- **Mentre sincronizza** puoi usare il telefono, ma lascia chiusa JW Library. Se la apri, il programma si ferma e riprova più tardi.
- Dopo una sincronizzazione, sul telefono JW Library riparte dalla pagina iniziale.
- Se cambi la stessa nota su tutti e due prima che si sincronizzino, le trovi entrambe, una accanto all'altra.
- Se su un dispositivo mancano molte note, il programma non le cancella dall'altro senza chiedertelo.

## Tornare a una copia vecchia

Prima di cambiare qualcosa il programma salva una copia di sicurezza in Documenti, nella cartella **JW Library - copie di sicurezza**. Tiene le ultime, fino a 60, e per sempre quelle di prima della prima sincronizzazione.

1. Sul PC apri JW Library → **Ricerche → Backup e ripristino → Ripristina un backup** e scegli la copia.
2. Aspetta qualche minuto. Se il programma ti fa una domanda, rispondi **Sì**: la copia passa anche sul telefono.

## Se qualcosa non va

- **Il telefono è collegato, ma il programma non lo trova.** Prova un altro cavo: alcuni servono solo a ricaricare. Se non basta, installa il [driver ufficiale di Samsung](https://developer.samsung.com/galaxy/others/android-usb-driver-for-windows), poi stacca e riattacca il cavo.
- **Con il Wi-Fi non lo trova più.** Collega il cavo per un momento e premi di nuovo **Usa il Wi-Fi**.
- **Dice che il telefono non mostra «Sincronizza con il PC».** Sul telefono apri JW Library → **Ricerche → Backup e ripristino → Crea backup** e scegli **Sincronizza con il PC**. Poi lascia chiusa JW Library: al resto pensa il programma.
- **Hai cambiato telefono.** Prepara quello nuovo come al punto 2. Il programma ti chiede se passare a quello, poi unisce le sue note a quelle del PC.
- **Un'app della banca non si apre.** Alcune non vogliono il **Debug USB** attivo: spegnilo quando ti serve, poi riaccendilo.
- **Sul telefono JW Library chiede di accettare le condizioni d'uso.** Aprila e accettale: finché non lo fai la sincronizzazione aspetta.
- **Altro.** Il motivo è nel **Diario**, in basso nella finestra. Non contiene le tue note.

## Sicurezza

- Le note passano direttamente fra telefono e PC, senza Internet. Le copie di sicurezza sono in Documenti: se quella cartella è su OneDrive, finiscono anche lì.
- Con il **Debug USB** attivo, un PC che hai autorizzato può controllare il telefono: autorizza solo il tuo.
- Finché **Blocco automatico** è spento, il telefono è un po' meno protetto: non installare app da siti che non conosci.

## Aggiornarlo o toglierlo

- **Aggiornarlo**: clic destro sull'icona vicino all'orologio → **Esci**. Sostituisci la cartella con quella nuova e apri `avvia.bat`.
- **Toglierlo dal PC**: togli la spunta da **Avvia con Windows**, poi clic destro sull'icona → **Esci**. Cancella la cartella del programma. Poi premi Windows+R, scrivi `%LOCALAPPDATA%`, premi Invio e cancella la cartella `jw-library-sync`. Le copie di sicurezza restano in Documenti.
- **Toglierlo dal telefono**: in **Impostazioni → App** disinstalla **Sincronizza con il PC**. Poi spegni le **Opzioni sviluppatore** e riaccendi **Blocco automatico**.

## Per chi legge il codice

Sul telefono il programma usa i comandi di backup e ripristino di JW Library, su uno schermo nascosto. Sul PC legge e scrive l'archivio dell'app. Non modifica JW Library e non ne contiene parti.

- `programma/`: il programma per Windows (C#, compilato all'avvio da PowerShell) e `telefono.apk`, la piccola app di aiuto.
- `telefono/`: il codice della piccola app. Si ricompila con `build.sh`.

Lo strumento di Google (adb) arriva dalla versione ufficiale di [scrcpy](https://github.com/Genymobile/scrcpy). L'idea per far funzionare lo schermo nascosto a telefono bloccato è degli autori di MotoDeck e NectarLink.
