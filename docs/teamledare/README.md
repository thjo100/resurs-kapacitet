# Underlag för teamledare (PDF)

[`Resurs-och-Kapacitet-underlag-teamledare.pdf`](Resurs-och-Kapacitet-underlag-teamledare.pdf) skickas till teamledarna.

- **Del 1** visar appen med skärmbilder från demoläget (påhittad data), numrerade markeringar och inforutor om begrepp, beräkningar och roller.
- **Del 2** är ett ifyllbart underlag: teamet och teamsidan, medlemmar, frånvaro, uppdrag med tidkoder, applikationer, frågor och prioritering.

Före utskick: fyll i *Svara senast* och *Skicka till* på första sidan. *Skicka till* visas också på sista sidan.

## Bygga om

Gör det när appen har ändrats, så att bilderna stämmer. Kräver Node 22, Playwright med Chromium och demobygget:

```bash
cd frontend && npm run build:demo
```

```bash
cd docs/teamledare && npm install && node bygg.mjs
```

`node bygg.mjs --utan-bilder` återanvänder skärmbilderna i `.bygg/`, och `node bygg.mjs planering backlogg` tar om bara de bilderna. Skriptet varnar om innehållet på en sida inte får plats.

| Fil | Innehåll |
|---|---|
| `underlag.html` | Sidorna. Mallen använder `frontend/src/styles/tokens.css` och ikonerna från `Icon.vue`. |
| `bilder.mjs` | Vilka vyer som fotograferas och var markeringarna sitter. Demoläget körs med datumet 2026-09-14 och inloggad planerare. |
| `bygg.mjs` | Skärmbilder, utskrift med Chromium och ifyllbara fält med pdf-lib. |
| `typsnitt/` | Inter som TrueType (OFL). Chromium bäddar in OTF som Type 3, som blir suddigt i vissa läsare. |

## Fälten

Rutorna i mallen blir fält: `class="f"` text, `f ml` flerradig text, `cb` kryssruta och `rb` alternativ (samma `data-rb` = en grupp). Fältnamnen följer en fast form, så att svaren kan läsas ut och göras om till JSON för import (se [`../egen-data.md`](../egen-data.md)):

| Del | Fält |
|---|---|
| A. Teamet | `team.namn`, `team.teamledare`, `team.beskrivning`, `team.adress`, `team.omOss`, `team.bestalla`, `team.ovrigt`, `lank1.text`/`lank1.adress` … `lank5` |
| B. Medlemmar | `medlem1.namn`, `.roll`, `.typ`, `.syss`, `.slutar`, `.kompetenser`, `.konto` … `medlem15`. Frånvaro: `franvaro1.namn`, `.period`, `.orsak`, `.omfattning` … `franvaro6` |
| C. Uppdrag | `uppdrag1.namn`, `.objekt`, `.bestallare`, `.status`, `.estimat`, `.projKod`, `.vhtKod`, `.specKod`, `.vilka` … `uppdrag16`, `prio1` … `prio5`, `uppdrag.ovrigt` |
| D. Applikationer | `app1.namn`, `.uppdrag`, `.ramverk`, `.jsRamverk`, `.node`, `.container`, `.devops`, `.kontaktIt`, `.kontaktVerksamhet` … `app8`, `app.fler.falt` |
| E. Frågor | `fraga1.svar` … `fraga7.svar`, `fraga10.svar` (val), `fraga1.kommentar` m.fl., `fraga8.vem`, `fraga9.excel`/`.devops`/`.inget`/`.annat`/`.annatText` |
| F. Vad tycker du | `viktigt.1` … `viktigt.10` (Mycket viktig / Bra att ha / Behövs inte), `tycker.saknas`, `tycker.ovrigt` |
| Övrigt | `utskick.senast`, `utskick.till`, `bifogar.*`, `ifyllt.av`, `ifyllt.datum`, `kommentar.<vy>` för kommentarerna i del 1 |
