# Plan: info från funktionschefen på Översikt

Status 2026-12-22: **byggt i v1.38.0.** Skisserna godkändes av Thomas samma dag (`info-fran-chefen/skisser/` i projektets filer), och skärmdumpar från appen finns i `info-fran-chefen/v1.38/`. Koden: `Services/ManagerNotes.cs`, `Endpoints/ManagerNoteEndpoints.cs`, `Services/RichText.cs` (bilder), `frontend/src/components/ManagerNotes.vue`, `ManagerNotesAuthor.vue`, `ManagerNoteCard.vue`, `ManagerNoteDialog.vue`, `RichEditor.vue` och `frontend/src/utils/managerNotes.js`. Tester: `ManagerNoteTests.cs`, `managerNotes.test.js` och `richtext.test.js`.

I samma version blev rutan *Teknik som behöver uppgraderas* på Översikt hopfällbar, hopfälld från början (`usePref('oversikt.teknik')`).

## Önskemålet

Thomas 2026-12-22: Funktionschefen ska kunna lägga till info högst upp på Översikt som alla medarbetare kan ta del av. Richtext med länkar och bilder, nivåbaserat, och en kvittering från medarbetarna när de sett infon, men bara när chefen uttryckligen bett om det. Infon har ett datumintervall, och gammal info ska alltid finnas kvar att se, hopfälld.

## Beslut

1. **Nivåbaserat = viktighet och mottagare.** Nivån är Info, Viktigt eller Kritiskt och styr färg och ordning (Kritiskt överst). Chefen väljer också mottagare: alla sina medarbetare, eller vissa av deras team.
2. **Vem som skriver.** Konton med tilläggsrollen Funktionschef (policy `Funktionschef`). Ingen ny roll.
3. **Vem som får infon.** De aktiva personerna där chefens konto är satt som chef på personsidan (`Resource.ManagerUserId`), och som har ett konto kopplat till sin person. Admin och planerare utan den kopplingen ser inte infon.
4. **Bekräftelse bara på begäran.** Kryssrutan *Be om bekräftelse* ger knappen *Jag har läst*. Bara chefen som skrev infon ser vilka som bekräftat. Den som är ledig i dag visas med *Ledig till …*, aldrig typen.
5. **Tidigare info.** Info vars slutdatum passerat flyttar till *Tidigare info*, hopfälld och sökbar. Inget försvinner om inte chefen tar bort det. Info med ett framtida startdatum är *Schemalagd* och syns bara för chefen.
6. **Bilder sparas i appen** (`ManagerNoteImage`, högst 3 MB, JPG, PNG, WebP eller GIF). Texten får bara innehålla chefens egna uppladdade bilder (`/api/info/images/{id}`), andra bilder tas bort när texten saneras. En bild visas bara för chefen och för dem som får en info med bilden.
7. **Loggning.** Att skriva, ändra och ta bort info loggas i ändringsloggen. Bekräftelserna loggas inte där.
8. **Öppet och hopfällt.** Infon är utfälld tills den bekräftats. Var och en kan fälla ihop eller ut, och valet sparas i profilen (`oversikt.info`).

## API

| Anrop | Vem | Vad |
|---|---|---|
| `GET /api/info/mine` | inloggad | Chefens namn, aktuell info (Kritiskt först) och tidigare info, med när du bekräftade |
| `GET /api/info/authored` | Funktionschef | Egen info med status (Aktuell, Schemalagd, Tidigare), mottagare och bekräftelser, och medarbetarna per team |
| `POST /api/info`, `PUT /api/info/{id}`, `DELETE /api/info/{id}` | Funktionschef | Skapa, ändra och ta bort egen info |
| `POST /api/info/{id}/ack` | mottagare | Jag har läst (bara när infon ber om det) |
| `POST /api/info/images`, `GET /api/info/images/{id}` | Funktionschef / chef och mottagare | Ladda upp och visa en bild |

## Datamodell

Nya tabeller, bara tillägg (bakåtkompatibelt): `ManagerNotes` (författare, rubrik, sanerad HTML, nivå, från, till, team, be om bekräftelse), `ManagerNoteAcks` (info, konto, när) och `ManagerNoteImages` (författare, typ, bild). Migrering `InfoFranChefen`.

## Inte med nu

- Påminnelse till dem som inte bekräftat, och notis när ny info kommer.
- Info till *alla i appen* (läsningen *Mottagarnivå* med alla). Kan läggas till för admin om det behövs.
- Underrubrik i redigeraren (läsningen *Rubriknivåer i texten*).

## v1.39.1: lättare att välja rätt chef

Thomas såg "Går till 1 medarbetare" fast han valt chef på över 20 personer. Orsaken var att fel konto var valt: adminkontot och chefskontot hade samma namn i Chef-listan. Rättat:

- Chef-listan visar användarnamnet när två konton heter likadant, och ändringsloggen skriver alltid "Namn (användarnamn)" när chefen byts.
- Ny info har *Visa vilka* med mottagarnas namn, och säger hur många som saknar konto.
- Kopplar admin ihop ett konto med ett SSO-konto flyttar chefsvalet, teamledarkontot och infon med till det kopplade kontot.
- Pekar chefen på ett inaktivt konto, eller ett konto utan Funktionschef, står det på personsidan.
