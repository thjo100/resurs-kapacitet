# Plan: livscykeln från endoflife.date i applikationsfälten

Status 2026-12-14: **byggt i v1.24.0**. Öppna frågor besvarades med rekommendationerna: 12-månadersregeln behålls (eoas visas bara i dialogen), otolkade värden och förslag syns bara för admin. Avvikelser från skisserna: Godkänn nytt datum i kortet Ändrat döljer bara ändringen (datumet gäller redan), och ett otolkat värde visas i kolumnen Källa i stället för en egen rad. Bygger på backloggposten "endoflife.date i applikationsfälten" (PR #41, `docs/plan-kompetensplaner.md`). Medarbetarsamtalen är parkerade, så posten flyttas fram och blir en egen release.

Senaste release när planen skrevs: v1.23.0. Förslaget är **en release (v1.24, storlek: medel till stor)** utan breaking changes.

## Prototyp

Skisserna ligger i en Design canvas-artefakt (privat, dela via Dela-menyn):
**https://claude.ai/artifact/Xqb1T8tuhSUQNEqXUaBtzD**

Tryck Play på skiss 1 och klicka runt. Under Tweaks går det att växla tema, **Godkännande** (Automatiskt eller Admin godkänner) och om **endoflife.date svarar**. All data i skisserna är påhittad. Datumen följer endoflife.date, utom ändringen av .NET 9, som är ett exempel.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `Main.dc.html` | Admin › Applikationsfält: status för hämtningen, ändringar från endoflife.date, koppling per fält och per värde, kolumnen Källa, dialogen Koppla, ta över ett datum för hand, version som saknas |
| 2 | `AppDetalj.dc.html` | Applikationssidan: Teknik med en diskret länkikon på hämtade värden och en ruta med källan. Senaste ändringar visar ändringar från endoflife.date |
| 3 | `Oversikt.dc.html` | Översikten: Teknik som behöver uppgraderas med "endoflife.date" under datumet, och en rad om ett nytt datum väntar på godkännande |
| 4 | `StadaVarden.dc.html` | Se över värden: byt namn, slå ihop dubbletter, ange version som saknas, välj teknik när ett värde har två, markera okända som handsatta med flit |

## Bakgrund

I dag (v1.9) sätter admin livscykeln för hand under Admin › Applikationsfält: Aktuell, Utgående eller Ej supporterad och ett valfritt datum när supporten upphör. Datumet gör livscykeln strängare (utgående ett år innan, ej supporterad efteråt). Regeln finns i `Services/Lifecycles.cs` och `frontend/src/utils/lifecycle.js`.

Datumen för .NET, Node, Vue och liknande är offentliga och ändras ibland (till exempel när Microsoft förlängde supporten för STS-versionerna). [endoflife.date](https://endoflife.date/) samlar dem för drygt 400 produkter och har ett öppet API utan nyckel. Data är fri att använda (MIT).

Från backloggposten gäller redan:

- **Manuellt går som förut.** Livscykeln kan alltid sättas för hand. Kopplingen är ett val per fältvärde, och den som ändrar ett hämtat datum för hand tar över det värdet.
- **Hämtade värden markeras diskret.** Handsatta värden har ingen markering. Det syns i Admin › Applikationsfält, på applikationssidan och i Teknik som behöver uppgraderas.

## Vad endoflife.date ger

API v1, bas `https://endoflife.date/api/v1`:

- `GET /products`: alla produkter (namn som `nodejs`, `dotnet`, `vue`, och etikett).
- `GET /products/{produkt}`: produkten med alla versioner (`releases`).
- `GET /products/{produkt}/releases/{version}` och `/releases/latest`.

Per version: `name` (t.ex. `22`, `8.0`), `label`, `releaseDate`, `isLts`/`ltsFrom`, `isEoas`/`eoasFrom` (slut på aktiv support), `isEol`/`eolFrom` (supporten upphör), `isMaintained` och `latest` (senaste patch). Svaret har ett kuvert med `schema_version`, `generated_at` och `result`.

Det vi använder är `eolFrom` (blir *support upphör*) och `isEol` (blir Ej supporterad även utan datum). `releaseDate`, `isLts` och `eoasFrom` visas bara som information i dialogen.

Produkter som täcker dagens fält: `dotnet` (versioner `10.0`, `9.0`, `8.0`), `dotnetfx` (`4.8`), `nodejs` (`24`, `22` …), `vue` (`3`, `2`), `angular`, `angularjs` (`1`), `react`, `spring-boot`, `eclipse-temurin`, `mssqlserver`, `postgresql` med flera. Vissa versioner saknar slutdatum (till exempel Vue 3, React 18 och .NET Framework 4.8). Då sparas kopplingen, och livscykeln sätts för hand tills ett datum finns.

## Arbetsflöde

### Koppla

- **Per fält:** ett fält där värdet bara är en version (Node-version) kopplas till en produkt en gång. Värdet `22` hämtas som `nodejs 22`, och nya värden kopplas av sig själva. Skiss 1, fältet Node-version.
- **Per värde:** i blandade fält (Ramverk, JS-ramverk) kopplas varje värde för sig med knappen **Koppla** i kolumnen Källa. Dialogen föreslår produkter utifrån namnet (.NET 8 → `dotnet 8.0`, Vue 2 → `vue 2`), visar versionerna och förhandsvisar släppdatum, LTS, när supporten upphör och livscykeln det ger i dag. Skiss 1, tryck Koppla på Java 21 eller React 18.
- **När ett värde läggs till** i ett listfält (i Admin, i registret eller vid import) föreslås en koppling om namnet träffar en produkt och version entydigt. Förslaget syns som en knapp i admin, den kopplar inte av sig själv.
- **Version som saknas:** när ett fält är kopplat till en produkt visar admin versioner som finns på endoflife.date men inte i listan och fortfarande har support, med knappen Lägg till. Skiss 1, Node.js 26.

### Städa och tolka värden

Värdena i listfälten kommer från teamens uppdragsmatriser och är skrivna på olika sätt: `Vue3` och `Vue 3`, `v20.x` och `20`, `.net core 3.1`, `Angular` utan version och `Java 21 (Spring Boot)`. Sådana värden går inte att koppla, och dubbletterna gör listan och översikten rörig.

- **Tolkat** betyder att värdet träffar en produkt och version på endoflife.date, eller att fältet har en produkt och värdet är en version. Stora och små bokstäver, punkter, mellanslag och ett `v` före versionen räknas inte, och `.x` på slutet tas bort. En lista med kända andra stavningar (VueJS → Vue, .Net Core → .NET Core, Node.js → fältets produkt) ligger i koden och kan byggas ut.
- **Otolkade värden markeras** i Admin › Applikationsfält med etiketten *Otolkat* och skälet (namnet, dubblett, version saknas, två tekniker, okänd), och fältlistan visar hur många som behöver ses över. En gul rad överst leder till sidan **Se över värden**. Skiss 1 och 4.
- **Se över värden** visar ett förslag per otolkat värde. Inget ändras förrän admin trycker Använd, och varje ändring går att ångra och skrivs i ändringsloggen.
  - **Byt namn:** `.net core 3.1` → `.NET Core 3.1`. Namnbytet följer med på applikationerna (det gör det redan i dag när ett värde byter namn).
  - **Slå ihop:** `Vue3` med `Vue 3`, `v20.x` med `20`. Applikationerna byter värde och dubbletten tas bort. Samma mönster som Slå ihop i kompetenskatalogen.
  - **Version saknas:** `Angular` får en version per applikation (Angular 17, Angular 19 …). De nya värdena läggs till och kopplas. Det gamla värdet tas bort när ingen använder det. "Vet inte än" lämnar applikationen orörd.
  - **Två tekniker i ett värde:** `Java 21 (Spring Boot)` får välja vilken produkt det ska följa, eller behålla namnet och sättas för hand.
  - **Okänd:** finns inte på endoflife.date (egna och mindre kända produkter). Admin kan markera värdet som *satt för hand med flit*, så att det inte längre räknas som otolkat.
- **Använd N förslag** tar bara de säkra förslagen (byt namn och slå ihop). Resten kräver ett val.
- Förslagen räknas fram vid varje visning från värdena och den cachade produktlistan. Inget av det sparas, utom markeringen satt för hand med flit.

### Ta över för hand

- Ändrar admin datumet på ett hämtat värde tar admin över det. Kopplingen pausas, värdet visas som handsatt och raden får länken **Koppla igen till nodejs 20**. Toasten har Ångra.
- Livscykeln (Aktuell/Utgående/Ej supporterad) kan alltid sättas strängare för hand utan att kopplingen pausas, eftersom den gällande livscykeln redan är den strängaste av den satta och den som datumet ger. Beslut som ".NET Framework 4.8 är utgående" fungerar alltså som i dag.

### Hämta

- **Ingen automatisk hämtning.** Beslut 2026-12-14: admin trycker **Hämta från endoflife.date** överst i Admin › Applikationsfält när det behövs, då och då. Bredvid knappen står när det senast hämtades och av vem ("Senast hämtat 2 dec 2026 av Kalle Anka"). Ett anrop per kopplad produkt, i dag runt tio. Svaren cachas, så dialogen Koppla inte går till endoflife.date för varje tangenttryckning. När ett värde kopplas i dialogen hämtas just den produkten direkt.
- Webbläsaren pratar aldrig med endoflife.date. Allt går via vårt API, så det fungerar bakom proxy och med inloggning.
- **Sammanfattning efteråt.** När hämtningen är klar visas en ruta under knappen: hur många värden och produkter som kontrollerades, hur många som fick nytt datum, hur många som ändrade livscykel och hur många som inte gick att hämta. Under siffrorna listas varje ändring (Node 22: 30 apr 2027 → 30 okt 2027) och varje fel med skälet. Sist kommer en rad om oförändrade och övertagna värden. Rutan kan stängas. Raden vid knappen behåller kortversionen ("Senast hämtat i dag 23:12 av Anna Svensson: 2 nya datum, 1 gick inte att hämta"), och hela sammanfattningen skrivs som en rad i ändringsloggen. Skiss 1, tryck Hämta från endoflife.date.
- **Svarar inte tjänsten** ändras ingenting: datumen från den senaste lyckade hämtningen gäller och admin ser en gul rad under knappen. En produkt eller version som försvunnit hos endoflife.date ändrar heller inget, den visas som en varning i admin. Skiss 1, tweaken endoflife.date: Svarar inte.
- Ingen ny inställning behövs: utan kopplade värden och utan knapptryck händer inget. Servern behöver nå `https://endoflife.date` över HTTPS när någon trycker på knappen. Når den inte dit fungerar allt manuellt som i dag.

### När ett datum ändras hos endoflife.date

**Beslut 2026-12-14: Automatiskt med logg.** Skisserna visar båda varianterna (tweaken Godkännande), men bara den automatiska byggs.

- **Automatiskt:** det nya datumet gäller direkt, livscykeln räknas om och en rad skrivs i ändringsloggen med endoflife.date som avsändare. Kortet **Ändrat på endoflife.date** överst i admin visar ändringen i 30 dagar med knappen *Ta över och behåll det gamla datumet*. Datum från endoflife.date är oftast rätt, och det är dem vi vill varna på.
- **Admin godkänner:** det gamla datumet gäller tills admin trycker Godkänn. Raden visar "Nytt datum väntar", och översikten säger att ett datum väntar. Säkrare, men varningarna blir sena om ingen tittar.

En ny koppling som admin gör i dialogen gäller direkt i båda varianterna, eftersom admin ser datumet innan.

### Där det syns

- **Admin › Applikationsfält:** status för hämtningen överst, kolumnen Källa (länkikon, "endoflife.date · dotnet 8.0", när det hämtades), Koppla, Koppla igen och antal kopplade värden per fält. Skiss 1.
- **Applikationssidan, Teknik:** en liten länkikon efter livscykeln på hämtade värden. Ikonen öppnar en ruta med produkt, datum, senaste hämtning och länk till endoflife.date. Handsatta värden har ingen ikon. Skiss 2.
- **Översikten, Teknik som behöver uppgraderas:** "endoflife.date" i liten text under datumet. Skiss 3.
- **Registret och teamsidan:** ingen ändring, färgerna räcker där.
- **Ändringsloggen:** "endoflife.date: .NET 9, support upphör 2026-05-12 → 2026-11-10".

## Datamodell

Bakåtkompatibel migrering, bara nya valfria kolumner:

- `ApplicationField.EolProduct` (text, valfri): produkten för hela fältet, t.ex. `nodejs`.
- `ApplicationFieldOption`:
  - `EolProduct` och `EolRelease` (text, valfria): kopplingen, t.ex. `dotnet` och `8.0`. Tomt när fältet har en produkt och versionen är värdet.
  - `EolPaused` (bool): admin har tagit över datumet.
  - `EolSyncedAt` (tid): senaste lyckade hämtningen.
  - `EolChangedAt` (tid, valfri): när datumet senast ändrades av hämtningen, för kortet Ändrat på endoflife.date.
  - `EolIgnore` (bool): satt för hand med flit, räknas inte som otolkat.
- `SupportEndsOn` är kvar och är alltid det datum som gäller. Hämtningen skriver dit, så `Lifecycles.Effective`, översikten, varningarna och uppgraderingsuppdragen fungerar som i dag utan ändring.
- Ny tabell `EndOfLifeCache` (produkt, json, hämtad): senaste svaret per produkt, så att dialogen och en omstart inte behöver nätet.
- Inställningar: `EndOfLifeLastRun` (tid och vem) och `EndOfLifeLastResult` (sammanfattningen som JSON: antal kontrollerade, nya datum, ändrad livscykel, fel och listan med ändringar), som visas vid knappen.

Rollback till v1.23 går bra: kolumnerna och tabellen lämnas orörda, och `SupportEndsOn` har senaste datumet, så livscykeln är densamma.

## Backend

- `Services/OptionReview.cs`: normalisering av värden, listan med andra stavningar och förslagen (byt namn, slå ihop, version saknas, två tekniker, okänd). Samma normalisering används när ett nytt värde läggs till, så att `Vue3` föreslås bli `Vue 3` direkt.
- `Services/EndOfLife.cs`: klient med `HttpClient` (`AddHttpClient`, timeout 10 s, generisk User-Agent), tolkning av svaret till version → (`eolFrom`, `isEol`), och matchning av värde mot version (`22` → `22`, `.NET 8` → `8.0`, `Vue 2` → `2`).
- `Services/EndOfLifeSync.cs`: kör hämtningen. Uppdaterar `SupportEndsOn` för kopplade värden som inte är pausade och loggar varje ändring med `db.Log(...)`.
- Ingen bakgrundstjänst. Hämtningen körs bara när admin trycker på knappen eller kopplar ett värde.
- API (Admin):
  - `GET /api/applications/endoflife/status`
  - `POST /api/applications/endoflife/sync` (knappen Hämta från endoflife.date). Svarar med sammanfattningen.
  - `GET /api/applications/endoflife/products?q=` och `GET /api/applications/endoflife/products/{produkt}` (via cachen, till dialogen)
  - `PUT /api/applications/fields/{id}` tar emot `eolProduct` på fältet och `eolProduct`, `eolRelease` och `eolPaused` på värdena
  - `POST /api/applications/endoflife/changes/{optionId}/keep` (ta över och behåll det gamla datumet)
  - `GET /api/applications/fields/review`: otolkade värden med skäl och förslag
  - `POST /api/applications/fields/{id}/options/{optionId}/merge` (`intoId`), `/rename` (`value`, valfri koppling) och `/split-version` (applikation → nytt värde), alla med `db.Log(...)` och ångra
- `GET /api/applications/fields` och `/lifecycle` får `source` (`endoflife` eller `manual`), `eolRef` och `eolSyncedAt` per värde, så att frontend kan visa ikonen.
- Tester: tolkning och matchning mot sparade svar från endoflife.date (inget nät i testerna), sync med en falsk `HttpMessageHandler`: nytt datum, samma datum, pausat värde, tjänsten svarar inte, version som försvunnit.

## Frontend

- `ApplicationFieldsAdmin.vue`: kolumnen Källa, fältets koppling, kortet Ändrat på endoflife.date, version som saknas, toast med Ångra.
- `EndOfLifeDialog.vue`: dialogen Koppla.
- `OptionReview.vue`: sidan Se över värden (`/admin/applikationsfalt/se-over`), etiketten Otolkat och raden överst i admin.
- `LifecycleChip.vue` eller en liten `SourceIcon.vue`: länkikonen med rutan, används på applikationssidan och översikten.
- `utils/lifecycle.js`: oförändrad regel. Ny hjälpare för källtexten ("endoflife.date · dotnet 8.0 · hämtat 2 dec").
- Demoläget (`demo/mockApi.js`) får några kopplade värden och svarar på status och dialogen utan nät.

## JSON (import/export)

Valfritt `eol` på livscykeln för ett listvärde och på fältet, se `docs/egen-data.md`:

```jsonc
{
  "name": "Node-version",
  "eol": { "product": "nodejs" },
  "lifecycle": [
    { "value": "20", "status": "Aktuell", "supportEndsOn": "2026-04-30" }
  ]
}
{
  "name": "Ramverk",
  "lifecycle": [
    { "value": ".NET 8", "status": "Aktuell", "supportEndsOn": "2026-11-10", "eol": { "product": "dotnet", "release": "8.0" } },
    { "value": ".NET Framework 4.8", "status": "Utgaende", "eol": { "product": "dotnetfx", "release": "4.8", "paused": true } }
  ]
}
```

En del som saknas lämnar kopplingen orörd. Äldre filer fungerar som förut.

## Avgränsningar

- Bara listfält. Text- och länkfält har ingen livscykel.
- Patchversioner (`latest`) och CVE:er ingår inte. Fälten håller huvudversioner.
- Ingen automatisk uppdatering av applikationernas värden. Appen säger bara när något behöver uppgraderas, som i dag.
- Ingen egen endoflife.date-instans eller annan källa i första versionen.

## Att besluta

1. ~~Godkännande av nya datum~~ Beslutat: automatiskt med logg och möjlighet att ta över.
2. **Utgående från slutet på aktiv support?** endoflife.date har `eoasFrom`, till exempel när Node 22 gick från aktiv support till underhåll. Förslag: behåll regeln 12 månader före supportslutet, och visa aktiv support bara i dialogen.
3. ~~Inställningen på eller av~~ Utgår: ingen automatisk hämtning, bara knappen (beslut 2026-12-14).
4. **Ska otolkade värden synas utanför admin?** Förslag: bara i admin. Teamen ser ingen skillnad, men admin får en rad på översikten när det finns värden att se över.
5. **Förslag när värden läggs till i registret** av teamen (inte bara av admin): visa förslaget bara för admin (förslag), eller koppla direkt när matchningen är entydig.

## Ordning

1. Datamodell, klient, tolkning och sync med tester.
2. Admin: knappen med senaste hämtning, koppla per fält och värde, ta över, Koppla igen.
3. Se över värden: normalisering, etiketten Otolkat, byt namn, slå ihop, version per applikation, satt för hand med flit.
4. Kortet Ändrat på endoflife.date och ändringsloggen.
5. Ikonen på applikationssidan och översikten, version som saknas.
6. JSON, demodata, ReleaseNotes, `docs/funktionsspec.md` och `docs/egen-data.md`. README: servern behöver nå endoflife.date.
