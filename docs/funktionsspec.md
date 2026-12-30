# Funktionsspecifikation – Resurs & Kapacitet

Framtagen tillsammans med agenten *resursplanerare* (`.claude/agents/resursplanerare.md`).
✅ = finns i version 1.0, ⏳ = förslag till senare version.

## Datamodell

| Entitet | Fält |
|---|---|
| **Resurs** | namn, team, roll/kompetens, typ (intern/konsult), kapacitet h/mån vid 100 % (tomt = standard), ordinarie sysselsättningsgrad %, sysselsättningsperioder (v1.15), start- och slutdatum, aktiv, kommentar. Personsida (v1.7): adress, Just nu-status och när den försvinner, Om mig (sanerad HTML), kompetenser (från katalogen, v1.16), omslag (färg, mönster), dolda delar, profilbild (egen tabell). Egna länkar (v1.10, egen tabell, högst 10) |
| **Sysselsättningsperiod** (v1.15) | resurs, från-datum, till-datum (tomt = tills vidare), grad 0–100 %, anteckning (högst 100 tecken). Perioderna får inte överlappa, högst 20 per resurs. Utanför perioderna gäller den ordinarie graden |
| **Kompetens** (v1.16) | namn (högst 40 tecken), nyckel (gemener utan mellanslag, punkt, bindestreck och understreck – unik), kategori (valfri), andra stavningar (egen tabell, unika nycklar, högst 20). Kopplas till resurser i en egen tabell med ordning. Resursens kompetenser finns också kvar som text, så att förra versionen fungerar |
| **Fokusområde** (v1.17) | namn (högst 40 tecken, unikt utan skillnad på versaler), adress (för filtret, t.ex. `frontend`), beskrivning (valfri, högst 200 tecken), ordning, aktiv. Inga från start i drift, utom de som admin lägger till eller tar in med Lägg till förslagen |
| **Resursens fokusområde** (v1.17) | resurs, fokusområde, områdesansvarig (ja/nej), ordning. Personen väljer själv högst tre. Områden personen är ansvarig för sätts av planerare och räknas in bland de tre |
| **Olika kompetenser** (v1.16.1) | två kompetenser med liknande namn som inte är samma (t.ex. Java och JavaScript), så att de inte föreslås för sammanslagning. Försvinner med kompetenserna och följer med vid sammanslagning |
| **Kapacitetsavvikelse** | resurs, år, månad, tillgängliga timmar, orsak (semester, föräldraledighet, utbildning …) – ersätter beräknad kapacitet den månaden |
| **Team** | namn, teamledare, beskrivning, färg, sortering, aktiv. Teamsida (v1.7): adress, Om oss, Så beställer du, länkar (egen tabell), dolda delar (beläggning, uppdrag, kompetenser från v1.16.1) |
| **Adressalias** | gamla adresser till team- och personsidor, så att länkar fortsätter att fungera efter namnbyte |
| **Förvaltningsobjekt / projekt** | namn, typ, ägare/förvaltningsledare, budget h/år, grund-tidkod med beskrivning (valfria, v1.12), färg, aktiv |
| **Uppdrag** | namn, objekt, estimat (timmar att fördela), prioritet (rang i backloggen), status (Backlogg / Planerad / Pågående / Pausad / Klar), start/slut, beställare, ansvarig, beskrivning. Tidkoder (v1.8). Värdet som uppdraget uppgraderar från (v1.9) |
| **Tidkod** (v1.8) | uppdrag, ProjKod, VHTKod, SpecKod (text, siffror och bokstäver A–Z som sparas med versaler – ProjKod från v1.12, VHTKod och SpecKod från v1.12.1; SpecKod valfri från v1.9), beskrivning (valfri, en del av koden, hette benämning före v1.14.2), anteckning (fritext, valfri, v1.12, hette beskrivning före v1.14.2), standard, ordning. Samma tidkod kan bara finnas på ett uppdrag, men där flera gånger med olika beskrivning (v1.14.1) |
| **Applikation** (v1.8) | namn, adress, team, förvaltningsobjekt, DevOps-länk, beskrivning, egen projektkod med beskrivning (valfria, v1.12), aktiv, uppdrag (många till många), kontaktpersoner (IT eller verksamheten: namn, roll, e-post), värden i applikationsfälten |
| **Applikationsfält** (v1.8) | namn, typ (Lista / Text / Länk), visas som kolumn, ordning, listans värden. Livscykel per listvärde: Aktuell / Utgående / Ej supporterad och datum när supporten upphör (v1.9) |
| **Allokering** | resurs × uppdrag (en rad i planeringen) + timmar per år och månad, kommentar |
| **Ändringslogg** | tidpunkt, användare, typ, åtgärd, läsbar sammanfattning (t.ex. "Kalle Anka · UppdragX (2026): JAN 100→80") |
| **Användare** | användarnamn, namn, lösenordshash (PBKDF2), grundroll (Läsare / Teammedlem / Planerare / Admin), tilläggsroller (v1.18, kommaseparerade, t.ex. Utbildningssamordnare), kopplad resurs (valfri), aktiv, måste byta lösenord |
| **Inställningar** | standardkapacitet, planeringstak, månadsfaktorer, färgtrösklar, kräv inloggning för läsning, lagringstid för logg |
| **Release notes** | `ReleaseNotes.json` i koden – version, datum, rubrik, punkter (Nytt / Förbättrat / Rättat) |

## Beräkningar

- **Kapacitet(r, m)** = (resursens kapacitet ?? standard 160 h) × sysselsättningsfaktor(r, m) × månadsfaktor × planeringstak (90 %), avrundat till heltal. Med Arbetsdagar automatiskt (v1.47) multipliceras även månadens arbetsdagar / årets snitt, och månadsfaktorn är bara semester och ledighet.
  Finns en avvikelse används den i stället, men bara en månad då personen är anställd någon vardag.
- **Sysselsättningsfaktor(r, m)** (v1.15) = medelvärdet av graden över månadens vardagar (mån–fre). Graden en dag är
  perioden som täcker dagen, annars den ordinarie. Dagar utanför anställningen räknas som 0, så en anställning eller
  period som börjar eller slutar mitt i en månad ger en del av månaden. Utan perioder och med hela månader blir
  resultatet detsamma som före v1.15. Logik i `Services/Employment.cs` och `frontend/src/utils/employment.js`.
- **Planerat(r, m)** = summan av resursens allokeringar i månaden.
- **Beläggning** = planerat / kapacitet. **Ledigt** = kapacitet − planerat (negativt betyder överbelagd).
- **Kvar att fördela per uppdrag** = estimat − fördelat (alla år). Negativt värde betyder överfördelat.
- **Aggregat** per team, objekt och uppdrag per månad och år.
- **Färgnivåer** (kan ändras i Inställningar):

  | Nivå | Beläggning |
  |---|---|
  | Ledigt | under 80 % |
  | Bra | 80–100 % |
  | Överbelagd | 100–110 % |
  | Kraftigt överbelagd | över 110 % |

  Timmar i en månad där resursen saknar kapacitet räknas alltid som kraftigt överbelagt.

## Standardvärden

- **Kapacitet:** 160 h/mån och 100 % sysselsättning.
- **Planeringstak:** 90 %, vilket ger 144 h/mån för en heltidsresurs.
- **Månadsfaktorer:** juli 0,25, juni och augusti 0,9, december 0,85. Övriga månader 1,0.
- **Hela timmar:** en tom cell betyder 0.
- **Nya backloggposter** hamnar sist i prioritetsordningen.
- **Ett uppdrag i Backlogg** byter status till Planerad när det tilldelas en resurs.

## Funktioner

### MÅSTE

1. ✅ **Fördelningsgrid som i Excel**
   - Redigera direkt i cellen.
   - Navigera med Tab, Enter och piltangenterna.
   - Klistra in block från Excel.
   - Fyll höger med Ctrl+Enter.
   - Ångra med Ctrl+Z och gör om med Ctrl+Y (eller Ctrl+Skift+Z), eller med knapparna i verktygsfältet.
     - Varje åtgärd är ett steg: en cell, Fyll höger, Nollställ rad, Fördela, en inklistring, kapacitet eller kommentar.
     - Historiken gäller per planeringsår och rymmer 100 steg.
     - Celler som någon annan har ändrat efter dig lämnas orörda, och användaren får veta det.
   - Esc avbryter pågående inmatning i en cell.
2. ✅ **Översikt och heatmap** per resurs, team och månad, med väljare för år.
3. ✅ **Uppdragssammanställning** per objekt med estimat, fördelat, kvar och timmar per månad. Varje uppdrag kan expanderas till resurser, som länkar till personsidan. Kan också visas som en platt lista med summa och sortering (prioritet, namn, objekt, mest kvar, störst estimat); valet sparas (v1.10, se punkt 38).
4. ✅ **Backlogg med drag-n-drop**
   - Ändra prioritet genom att dra korten.
   - Dra ett kort till en resurs, eller använd "Tilldela". Det öppnar en dialog med fördelning efter ledig tid, jämnt eller efter kapacitet, och förhandsvisning.
5. ✅ **Admin** för resurser, team, objekt, uppdrag, användare och inställningar. Frånvaro sätts per månad direkt i planeringen.
6. ✅ **Inloggning och roller**
   - Enkel inloggning mot en tabell, med cookie.
   - Optimistisk låsning per cell: om någon annan ändrat samma cell visas deras värde och du kan välja "Använd mina värden".
7. ✅ **Ändringslogg** som kan filtreras och sökas. De senaste ändringarna visas också på startsidan.
8. ✅ **Import och export**
   - Importen tar emot inklistrat från Excel, med förhandsgranskning och felrapport.
   - Exporten ger CSV som Excel kan öppna (semikolon, UTF-8 med BOM).

### BÖR

9. ✅ **Snabbfördelning**
   - Fyll höger.
   - Fördela, viktat efter kapacitet, efter ledig tid eller jämnt.
   - Nollställ rad. Toasten visar hur många timmar som togs bort och har en Ångra-knapp.
   - Flytta en rad till en annan resurs.
   - Kommentar på en rad.
10. ✅ **Filter och sök**
    - Filtrera på team, sök, visa bara överbelagda och visa inaktiva.
    - Sök och team-filter sparas i URL:en.
11. ✅ **Varningar**
    - Överbeläggning.
    - Överfördelade uppdrag.
    - Timmar utanför anställningsperioden.
    - Timmar framåt på uppdrag som är markerade Klar.
12. ✅ **"Räcker kapaciteten?"** jämför det som återstår att fördela med ledig kapacitet per team.
13. ✅ **Nyheter**
    - En badge visar att det finns något nytt sedan sist.
    - Efter en uppgradering visas dialogen "Nytt i version X".
    - En banner visar när en ny version har installerats.
14. ✅ **Responsiv layout** med mörkt och ljust tema.
15. ✅ **Livebevakning** som visar ändringar från andra användare utan att sidan behöver laddas om.

### KAN

16. ✅ **Kopiera ett års plan** till ett annat år.
17. ⏳ Låsa passerade månader.
18. ⏳ Scenarier ("vad händer om") som kan jämföras med basplanen.
19. ⏳ Jämföra plan mot utfall genom import från tidrapporteringen.
20. ⏳ Rullande vy över 18 månader.
21. ⏳ Inloggning via AD/LDAP om kraven på säkerhet ökar.

### Teamsidor, personsidor och sök (v1.7)

22. ✅ **Teamsidor** (v1.7) på `/team` och `/team/:slug`
    - Medlemmar med beläggning de tre kommande månaderna, uppdrag teamet arbetar med, Om oss, länkar, Så beställer du och kontakt.
    - Planerare och admin redigerar sidan, adressen och vilka delar som visas.
23. ✅ **Personsidor** (v1.7) på `/person/:slug`
    - Bild, omslag, Just nu-status, Om mig med formatering, kompetenser, uppdrag, beläggning över året, fakta och senaste ändringar.
    - Personen själv (konto kopplat till resursen) eller admin redigerar sidan och väljer vilka delar som visas för andra.
    - Egna länkar (v1.10): högst 10, https, http eller mailto, i valfri ordning. Visas alltid.
    - Gamla adresser fungerar efter namnbyte.
24. ✅ **Sök i allt** (v1.7): sökrutan i toppmenyn (Ctrl K eller /) och sidan `/sok`.
    - Personer, kontaktpersoner (objektägare, teamledare, beställare och ansvariga som inte är resurser), team, uppdrag och objekt.
    - Träff i namnet först, sedan i fält som kompetenser, roller och beställare, sist i fritext.
    - Bara det användaren har behörighet till. Delar som en person har dolt på sin sida söks inte.
25. ✅ **Rollen Teammedlem och användaradmin** (v1.7)
    - Teammedlem ser samma sak som Läsare och redigerar sin egen personsida.
    - Konton kopplas till resurser. Konton för flera resurser skapas på en gång med engångslösenord.

### Applikationsregister och tidkoder (v1.8)

26. ✅ **Applikationsregistret** (v1.8) på `/applikationer`
    - En rad per applikation med team, förvaltningsobjekt, uppdrag och tidkod och de fält admin valt som kolumner.
    - Filter på team, sök (namn, teknik, tidkod, kontaktperson, uppdrag), gruppering på team, objekt, uppdrag eller ett listfält, egna kolumnval.
    - Inaktiva applikationer visas bara för planerare och admin. Excel-export i samma format som importen.
27. ✅ **Applikationssida** (v1.8) på `/applikationer/:slug`
    - Uppdrag och tidkoder med resurser och planerade timmar, grunduppgifter, teknik, kontaktpersoner IT och verksamheten, senaste ändringar.
    - Planerare och admin skapar, ändrar och tar bort applikationer och kopplar uppdrag.
    - Egen projektkod (v1.12), t.ex. `994144IT`, med samma regler som ProjKod, och en valfri beskrivning. Visas på applikationssidan och på uppdragssidan för uppdragen som gäller applikationen, bredvid förvaltande team.
28. ✅ **Tidkoder på uppdrag** (v1.8)
    - Visas `71420 · 3120 · 0418` (eller `71420 · 3120` utan SpecKod). Varje fält kopieras för sig med ett klick (v1.9).
    - Flera tidkoder per uppdrag (högst 10) med beskrivning och en standardkod. Siffror och bokstäver A–Z, sparas med versaler (ProjKod från v1.12, VHTKod och SpecKod från v1.12.1), ProjKod och VHTKod krävs och SpecKod är valfri (v1.9), samma tidkod inte på två uppdrag. På samma uppdrag kan koden finnas flera gånger med olika beskrivning, t.ex. Del1 och Del2 (v1.14.1).
    - Beskrivningen (v1.14.2, hette benämning) är en del av tidkoden, som i tidrapporten där man kan filtrera på den. Den står i tidkodens ruta efter SpecKod och kopieras med ett klick som de andra fälten. Den är tom om man inte fyller i den, och Kopiera alla har kolumnen Beskrivning. Standardkoden märks med Standard när uppdraget har flera koder.
    - Valfri anteckning per tidkod (v1.12, hette beskrivning före v1.14.2), högst 500 tecken. Klickas fram med pennan i formuläret eftersom den behövs sällan.
    - Grund-tidkod (v1.12): ett förvaltningsobjekt eller projekt kan ha en hel tidkod, ProjKod, VHTKod och valfri SpecKod med samma regler som ovan, och en anteckning (Admin › Objekt & projekt). Grund-tidkoden har ingen beskrivning. Den gäller för uppdragen i objektet som saknar egen tidkod och visas där märkt "från projektet" eller "från objektet": på uppdragssidan, i vyn Uppdrag, på team-, person- och applikationssidorna och i uppdragsformuläret. Uppdragssidan visar den också under Kopplingar. Den kopieras som andra tidkoder och kommer med i Kopiera tidkoder. Sökningen hittar objektet och uppdragen som använder koden. Den behöver inte vara unik.
    - Syns i uppdragslistan, på team- och personsidor och i sökningen.
29. ✅ **Import av uppdragsmatrisen** (v1.8) på `/applikationer/importera`
    - Klistra in från Excel eller Word, koppla kolumner (gissas från rubrikerna), granska varje rad och provkör innan något sparas.
    - Matchning på applikationens namn. Tidkoden kopplar till uppdraget som har den; har uppdraget flera tidkoder räcker en.
    - Saknas uppdraget: skapa i backloggen, koppla till befintligt uppdrag eller spara utan uppdrag. Inget tas bort.
30. ✅ **Applikationsfält** (v1.8) under Admin
    - Lista, text eller länk. Nya listvärden läggs till automatiskt; namnbyte på ett värde följer med till applikationerna. Ett värde som används kan inte tas bort.

### Livscykel och uppgraderingar (v1.9)

31. ✅ **Livscykel per tekniskt val** under Admin › Applikationsfält
    - Admin sätter Aktuell, Utgående eller Ej supporterad och ett valfritt datum när supporten upphör.
    - Livscykeln som gäller i dag: ej supporterad när datumet passerats, utgående ett år innan (12 månader). Samma regel i backend och frontend.
32. ✅ **Varningar**
    - Översikten: kortet Teknik som behöver uppgraderas (aktiva applikationer, filter per team, uppdrag som finns) och en rad per applikation under Att hålla koll på.
    - Applikationssidan: varning överst och livscykeln i Teknik. Registret färgar värdena och filtrerar på Bara teknik som behöver uppgraderas. Teamsidan: Teknik att uppgradera.
33. ✅ **Uppgraderingsuppdrag** från översikten eller applikationssidan (Planerare och Admin)
    - Ett per applikation, per team eller ett samlat, med förslag på mål (senaste aktuella värdet i samma familj), objekt och estimat per uppdrag.
    - Läggs i backloggen (Backlogg, överst eller sist) och kopplas till applikationerna. Finns ett uppgraderingsuppdrag för samma objekt föreslås att applikationen kopplas dit. Ångra direkt i toasten.
34. ✅ **Backloggen filtreras på applikation**, och korten visar applikationerna och vilken teknik som uppgraderas.

### Livscykel från endoflife.date (v1.24)

Se [plan-endoflife-date.md](plan-endoflife-date.md) för besluten.

- ✅ **Hämta från endoflife.date** (Admin) under Admin › Applikationsfält. Ingen hämtning i bakgrunden, bara knappen och när ett värde kopplas.
  - Bredvid knappen: senaste hämtningen, vem och kortversionen ("1 nytt datum, 1 gick inte att hämta"), och hur många värden som är kopplade.
  - Efteråt: värden kontrollerade, fick nytt datum, ändrade livscykel, gick inte att hämta, en rad per ändring och fel. Sparas i inställningarna och skrivs i ändringsloggen.
  - Svarar inte endoflife.date ändras inget, och datumen från förra hämtningen gäller.
- ✅ **Koppla** ett värde till produkt och version (dialog med sök, förslag och versionens datum), eller låt fältet följa en produkt (Node-version → nodejs).
  - Servern hämtar (`/api/applications/endoflife/...`); webbläsaren pratar aldrig med endoflife.date. Svaren sparas, så att senaste svaret gäller när tjänsten inte svarar.
  - Ett nytt datum gäller direkt. Kortet Ändrat på endoflife.date: Ta över och behåll det gamla datumet, eller Godkänn.
  - Ändrar admin ett hämtat datum tas värdet över (hämtas inte längre). Koppla igen lämnar tillbaka det.
  - Saknar en version datum men endoflife.date säger att supporten upphört blir den Ej supporterad. 12-månadersregeln gäller som förut.
- ✅ **Se över värden** på `/admin/applikationsfalt/se-over` (Admin): dubblett, namnet, version saknas, två tekniker, okänd och kan kopplas, med förslag. Byt namn, slå ihop (applikationer och uppgraderingsuppdrag flyttas), version per applikation, koppla eller Sätts för hand med flit. Otolkade värden märks också i listan med fält.
- ✅ Applikationssidan och översikten visar när datumet kommer från endoflife.date.

### Utvecklare, egna länkar och uppdrag i en lista (v1.10)

35. ✅ **Utvecklare** på `/utvecklare`
    - Alla personer med roll, team, teamledare, Just nu, kompetenser och beläggning de tre kommande månaderna (`GET /api/people`).
    - Sök (alla ord måste finnas i namn, roll, team, status eller kompetenser), filter på team och typ, sortering på namn, team eller mest ledig tid. Filtren ligger i adressen så att listan kan delas.
    - Ledig tid räknas månad för månad: en överbelagd månad gör inte nästa mer ledig.
    - Det personen döljer på sin sida (kompetenser, beläggning) visas inte. Inaktiva visas bara för planerare och admin.
36. ✅ **Egna länkar på personsidan**: personen själv eller admin, högst 10. Se punkt 23.
37. ✅ **Uppdrag i en lista**: Per objekt eller Lista i vyn Uppdrag. Se punkt 3.

### Sparade visningsval (v1.13)

38. ✅ **Sortering och gruppering sparas**
    - Gäller Gruppera på och Kolumner (Applikationer), Sortera (Utvecklare), Per objekt eller Lista och Sortera (Uppdrag) och Visa som (Planering).
    - Valen sparas alltid i webbläsaren. Den som är inloggad har dem också i sin profil (`User.Preferences`, `PUT /api/auth/preferences`, skickas med i `GET /api/auth/me`), så att de följer med till andra datorer.
    - Vid inloggning gäller profilens val. Val som bara finns i webbläsaren sparas i profilen. Bara ändrade val skickas, så två flikar skriver inte över varandra.
    - En länk med `?grupp=` eller `?sort=` styr bara den visningen och ändrar inte det sparade valet.
    - Valen loggas inte i ändringsloggen: de är personliga och en ny rad där får andras webbläsare att ladda om planeringen.
    - Logik i `frontend/src/utils/prefs.js` och `backend/.../Services/UserPreferences.cs`.

### Sysselsättning i perioder (v1.15)

39. ✅ **Sysselsättningsgrad som varierar under året**
    - Ordinarie grad plus perioder med eget datumintervall och egen grad, till exempel föräldraledighet på deltid eller en ny grad från ett visst datum. Se Sysselsättningsperiod och Beräkningar.
    - Ändras under Admin › Resurser (tillsammans med resursen) och i Planeringen via kapacitetsdialogen (`PUT /api/resources/{id}/employment`, Planerare). Ordinarie grad ändras bara av admin.
    - Förhandsvisning medan man ändrar: grad, kapacitet och planerat per månad, ändrade och överbelagda månader markeras. Ändringen kan ångras.
    - Planeringen visar spannet (t.ex. 75–100 %) vid namnet och stryker under månader med annan grad. Personsidan visar graden i dag, nästa ändring och kommande perioder. Teamsidan visar graden i dag.
    - Anteckningen visas bara för planerare och admin och för personen själv, och skrivs aldrig i ändringsloggen. Loggraden beskriver perioden, t.ex. "Kalle Anka: sysselsättning 75 % 2027-03-15 – tills vidare lades till".
    - JSON: `employmentPeriods` på resursen, se [egen-data.md](egen-data.md).

### Kompetenskatalog och filter (v1.16)

40. ✅ **Kompetenser ur en gemensam katalog**
    - Personsidans kompetenser väljs i en kombinationsruta som föreslår katalogens kompetenser med antal personer och kategori. En annan stavning sparas som katalogens namn ("Sparas som Vue"). Ny kompetens läggs till när någon skriver en som inte finns – katalogen är öppen och städas av planerare. Bläddra bland alla visar katalogen per kategori.
    - Matchning på nyckeln (gemener, utan mellanslag, punkt, bindestreck och understreck) och på andra stavningar. Samma logik i `Services/SkillCatalog.cs` och `frontend/src/utils/skills.js`.
    - Utvecklare filtreras på en eller flera kompetenser (`?kompetens=Vue&kompetens=.NET`). Personen måste ha alla valda. Valda kompetenser står först på korten, och de vanligaste i urvalet föreslås.
    - Kompetenserna på personsidan länkar till filtret. Sökningen har gruppen Kompetenser och hittar även på andra stavningar och kategori.
    - Admin › Kompetenser (Planerare): byt namn, kategori, andra stavningar, slå ihop, ta bort, och förslag på liknande namn (t.ex. React 18 och React). `GET /api/skills`, `PUT /api/skills/{id}`, `POST /api/skills/{id}/merge`, `DELETE /api/skills/{id}`. Varje ändring loggas.
    - Antal personer räknar aktiva som inte döljer sina kompetenser. Planerare ser också totalen. Kompetenser som ingen har och som saknar kategori och andra stavningar tas bort automatiskt.
    - Vid start kopplas resursernas kompetenstext till katalogen (texten vinner om de skiljer sig, så att det går att gå tillbaka till förra versionen och sedan uppgradera igen).
    - JSON: `skills` i filen, se [egen-data.md](egen-data.md).

41. ✅ **Kompetenser i teamet och liknande namn som inte är samma (v1.16.1)**
    - Teamsidan visar kortet Kompetenser i teamet: de aktiva medlemmarnas kompetenser med antal, vanligast först (`TeamPageDto.Skills`). Den som döljer sina kompetenser räknas inte. Tolv visas direkt och resten fälls ut. Varje kompetens länkar till Utvecklare filtrerat på teamet och kompetensen (`/utvecklare?team=1&kompetens=.NET`), och verktygstipset visar vilka som har den. Teamet kan dölja kortet (dold del `kompetenser`).
    - Admin › Kompetenser: Inte samma under Liknande namn sparar paret, så att det inte föreslås igen för någon planerare (`POST /api/skills/{id}/distinct` med `{ otherId }`, ångras med `DELETE /api/skills/{id}/distinct/{otherId}`, Planerare). Planerare får paren i `GET /api/skills` (`distinct`). Ångra finns i meddelandet och i listan Markerade som olika. Båda loggas.
    - Slås en kompetens ihop följer dess par med till den andra. Tas en kompetens bort försvinner dess par. Paren följer inte med i JSON.

### Fokusområden och områdesansvar (v1.17)

42. ✅ **Fokusområden och områdesansvar**
    - Ett fokusområde är ett brett område där personen har sin tyngdpunkt, t.ex. Frontend eller Arkitektur. Listan är kort och hålls av admin, till skillnad från kompetenserna som är många och specifika.
    - Redigera min sida: personen väljer 0–3 fokusområden som knappar (`ProfileRequest.FocusAreas`, namn eller adress, null lämnar dem orörda). Okänt eller inaktivt område ger "Fokusområdet X finns inte." och fler än tre ger "Högst 3 fokusområden.". Ändringen loggas på personsidan ("fokusområden: Frontend, Backend").
    - Områdesansvarig sätts av planerare och admin under Admin › Fokusområden (`PUT /api/focus-areas/{id}/responsible` med `{ resourceIds }`, ersätter listan). Området räknas in bland personens tre och kan inte väljas bort av personen. Har någon fler ansvarsområden än tre gäller det antalet som gräns. Den som slutar vara ansvarig behåller området som fokusområde. Loggas som "Områdesansvariga för X: A, B (tidigare C)".
    - Visning: fokusområdena står efter rollen på korten i Utvecklare och på teamsidan, områdesansvariga först. Personsidan har raden Fokusområden under Fakta och märket "Områdesansvarig X" under namnet. Inaktiva områden visas inte.
    - Utvecklare filtreras på ett fokusområde (`?fokus=frontend`). Beskrivningen och områdesansvariga visas ovanför träffarna, och de ansvariga står först. Fritextsökningen hittar också på fokusområdena.
    - Sökningen har gruppen Fokusområden ("områdesansvarig Lisa Berg · 2 personer", leder till filtret) och hittar personer på deras fokusområden.
    - Admin › Fokusområden (Planerare ser fliken och utser ansvariga; Admin lägger till, ändrar, sorterar, gör inaktiva och tar bort): `GET /api/focus-areas` (öppen, planerare ser också inaktiva), `POST /api/focus-areas`, `PUT /api/focus-areas/{id}`, `PUT /api/focus-areas/order` (alla id i ny ordning), `DELETE /api/focus-areas/{id}` och `POST /api/focus-areas/suggested`, som lägger till de nio förslagen som saknas. Allt loggas med typen Fokusområde.
    - Antalet personer räknar aktiva som har området. Nytt namn ger ny adress.
    - JSON: `focusAreas` och `profile.focusAreas`, se [egen-data.md](egen-data.md).

### Tilläggsroller och Utbildningssamordnare (v1.18)

43. ✅ **Tilläggsroller**
    - Varje konto har en grundroll (Läsare, Teammedlem, Planerare eller Admin) och kan ha tilläggsroller ovanpå den. Den enda tilläggsrollen än så länge är Utbildningssamordnare. Funktionschef visas avstängd som "kommer senare".
    - Sparas i `User.ExtraRoles` (text, kommaseparerad). Kolumnen är ett tillägg, så en äldre version kan köras mot samma databas. Roller som versionen inte känner till ger ingen behörighet men behålls när rollerna sparas.
    - Inloggningen ger en Role-claim per roll. Kontot läses vid varje anrop (`Services/Roles.cs`, `OnValidatePrincipal`): en ändrad roll eller ett nytt namn gäller från nästa anrop, och ett konto som görs inaktivt eller tas bort loggas ut direkt.
    - Policyer: `Utbildning` (andras kompetensplaner och planperioder) och `Kompetensmodell` (kompetensmatrisen och kurserna). Båda släpper in Utbildningssamordnare och Admin. Tilläggsrollen ger inte `Planner` eller `Admin`. Inga endpoints använder policyerna än; de kommer med kompetensmatrisen (v1.19) och kompetensplanerna (v1.20).
    - API: `UserDto.ExtraRoles` och `MeDto.ExtraRoles` (listor). `UserRequest.ExtraRoles`: null lämnar rollerna orörda, `[]` tar bort alla. Stavningen rättas. En okänd roll ger 400 "Okänd tilläggsroll: X. Det går att ge Utbildningssamordnare.".
    - Loggas: "Anna Svensson fick tilläggsrollen Utbildningssamordnare", "… har inte längre tilläggsrollen …". Tillsammans med andra ändringar blir det en rad ("Användare X ändrades: Roll: Läsare → Planerare, fick tilläggsrollen …"). Ett nytt konto loggas som "(Planerare + Utbildningssamordnare) skapades".
    - Admin › Användare: formuläret har Grundroll och Tilläggsroller (kryssrutor med vad rollen får). Listan har kolumnen Tilläggsroller med märken och kan filtreras på grundroll eller tilläggsroll. Rollmatrisen har kolumnen + Samordnare och raderna Kompetensmatris och kurser och Andras kompetensplaner och planperioder (märkta Kommer).
    - Användarmenyn visar alla roller, t.ex. "planerare · Planerare + Utbildningssamordnare". Frontend har `hasRole(roll)` och `isCoordinator` i `store.js` (`utils/roles.js`).
    - Demokontot `planerare` är också utbildningssamordnare. Import och export av JSON är oförändrade, eftersom användare inte finns i JSON.

### Kompetensmatrisen (v1.19)

44. ✅ **Kompetensmatris**
    - Sidan `/kompetensmatris` (menyval Kompetensmatris) ersätter den gamla fristående appen. Ett träd är en rotnod. Finns flera träd väljs de i en meny (`?trad=`). Lägena är Karta, Lista, Kod och Inställningar (`?vy=`). Under 768 px visas alltid Lista. Läsning är öppen som andra läs-API:er.
    - Karta: organisationskarta med sök, zoom, Expandera alla och Fäll ihop. Vad som är utfällt och zoomen sparas i webbläsaren. Rutan visar prioritet, nyckel för nyckelkompetens och etikett för kommande kurs. Lista: samma träd som indragen lista som kan fällas ut.
    - Panelen (klick på en ruta): sökväg, beskrivning, länkar, prioritet med förväntad nivå, nyckelkompetens och kompetenstyp, kopplade kompetenser med antal personer (bara personer som visar sina kompetenser), fokusområde med områdesansvariga och kommande kurser.
    - Prioritet: Hög, Medel, Låg, Ingen eller ingen alls. Förväntad nivå följer prioriteten. En nyckelkompetens kan inte ligga under eller över en annan nyckelkompetens ("… ligger redan under nyckelkompetensen X").
    - Redigering (policy `Kompetensmodell`: Utbildningssamordnare och Admin): `+` lägger till ett underområde i trädet, och flera inklistrade rader läggs till som en lista med indrag. Pilarna flyttar bland syskonen. Dra och släpp lägger området sist under målet. Pennan öppnar dialogen med namn, prioritet, beskrivning (rich text, sanerad som Om mig), länkar, Nyckelkompetens med kompetenstyp, Kopplade kompetenser (bara befintliga i katalogen) och Fokusområde. Ta bort tar bort området, allt under det och kurserna, efter en fråga. Kompetensplanerna (v1.20) kommer att behålla sina rader med namnet.
    - Kod-vyn (F7): trädet som text, en rad per område och indrag med Tab och Skift+Tab. `[Hög] Async/await` sätter prioritet, `[1]`, `[2]` och `[3]` översätts. Varje rad har sitt id, så namnbyte och flytt behåller beskrivning, kopplingar och kurser. Innan sparning visas en sammanfattning ("1 nytt · 1 ny prioritet"), och borttag kräver en extra bekräftelse. Ctrl+S sparar.
    - Kurser: titel, start, slut, länk (Teams), kursledare som fritext eller resurs (länkas till personsidan) och beskrivning. Remsan överst visar kommande kurser i trädet. Popupen har Anslut i Teams, Lägg till i kalender (.ics) och Tidigare kurser.
    - Inställningar: nivåtexterna 0–5 och kompetenstyperna (från start Kärnkompetens och Breddkompetens), i `AppSettings.CompetencyLevels` och `CompetencyTypes`. En typ som byter namn ändras på alla områden. En typ som används kan inte tas bort.
    - Datamodell (bara tillägg, migreringen `Kompetensmatris`): `CompetencyNode`, `CompetencyNodeLink`, `CompetencyNodeSkill` och `Course`. Sammanslagning i kompetenskatalogen flyttar kopplingarna, och kompetenser som är kopplade till matrisen rensas inte bort.
    - API: `GET /api/competency/model`, `POST /api/competency/nodes`, `PUT` och `DELETE /api/competency/nodes/{id}`, `POST /api/competency/nodes/{id}/move`, `POST /api/competency/nodes/outline`, `PUT /api/competency/trees/{id}` (Kod-vyn), `PUT /api/competency/settings`, `POST`, `PUT` och `DELETE /api/competency/courses…` och `GET /api/competency/courses/{id}.ics` (öppen). Allt som skriver loggas med typen Kompetensmatris, t.ex. "Trädet Utvecklare ändrades i Kod-vyn: 1 nytt område".
    - Import från den gamla appen under Admin › Import och export (Admin): `POST /api/competency/import/preview` och `POST /api/competency/import`. Prioritet 1, 2 och 3 blir Hög, Medel och Låg. Ett löv som heter Områdesansvarig blir fokusområde på området ovanför när ett fokusområde väljs (förslag efter namnet), annars importeras det som ett vanligt område. Noderna känns igen på sitt gamla id, så importen kan köras igen.
    - JSON: delen `competencyModel` med `nodes` och `courses`, se [egen-data.md](egen-data.md).
    - Demodata: trädet Utvecklare med nyckelkompetenser, kopplingar, fokusområden och två kurser.

### Kompetensplaner (v1.20)

45. ✅ **Min kompetensplan**
    - Planperioder (policy `Utbildning`): namn, öppnar, sista dag, instruktion (rich text), rekommenderat antal förflyttningar (visas "1–N"), standarddatum för uppföljning, resurstyper (Intern om inget väljs) och team (alla om inget väljs). En period kan stängas och öppnas igen. Innevarande och förra perioden kan inte tas bort när de har planer. Sidan `/kompetensplaner` (menyval Kompetensplaner för samordnare och admin) har flikarna Planer och Planperioder (`?flik=perioder`).
    - Planen finns på `/person/{slug}/kompetensplan` och skapas första gången personen själv (inom periodens urval) eller en samordnare öppnar den. Den får nyckelkompetenserna i trädet som rader, grupperade på kompetenstyp. Byts trädet tas tomma rader bort. Nya nyckelkompetenser läggs till och raderna följer namnbyten. Rader som tas bort ur matrisen behåller namnet.
    - Raderna: Nu och Mål 0–5 med nivåtexten, prioritet med förväntad nivå, förra målet med resultat (Uppnått, Delvis, Inte uppnått) och förändring (Ingen förändring, Liten, Medel eller Stor ökad kunskap, eller nedtrappning). Samma beräkningar finns i `Services/CompetencyPlans.cs` och `frontend/src/utils/competency.js`, med samma testfall.
    - Förflyttning (Mål skiljer sig från Nu): Hur når jag dit?, uppföljningsdatum (periodens standard), status (Planerad, Pågår, Klar, Pausad, Struken), hinder (Tiden, Uppdragen, Ingen kurs, Prioriteringar, Annat) och förslag på delområden och kurser ur matrisen. Uppföljningar läggs till som en logg på raden och kan ändra status. Upp till 5 egna rader och rader mot en annan roll (ett annat träd).
    - Önskemål: mål Nu (6 månader), Imorgon (1–2 år) och Framtid (5–10 år), roll att utvecklas mot, Vill inte jobba med, Vill göra mindre, Vill göra mer, Vill hjälpa till att bygga upp och Kan hålla kurser i (Gärna, Kan tänka mig, Helst inte), med en kommentar per grupp.
    - Status: Utkast, Inlämnad och Avstämd. Lämna in frågar om förflyttningar saknar Hur eller är fler än rekommenderat. Samordnaren markerar som avstämd (kan ångras) och skriver anteckningar från avstämningen. Ändras planen efter avstämningen märks den.
    - Nästa planperiod tar med målen, önskemålen (markerade som fortfarande aktuella), egna rader och rader mot annan roll, samt förra Nu och Mål per nyckelkompetens.
    - Behörighet: personen själv, Utbildningssamordnare och Admin ser och ändrar hela planen. Planerare ser bara önskemålen. Andra får 404. Ändringsloggen visar rader med typen Kompetensplan bara för samma personer, och bara att planen ändrades. Sparningar av samma person inom 30 minuter blir en rad.
    - Mina anteckningar (`/api/me/notes`): privata anteckningar kopplade till den egna resursen, ev. till en förflyttning. Bara personen själv, inte samordnare eller admin. Loggas inte.
    - Excel (`GET /api/people/{key}/competency-plan.xlsx?period=&notes=`): flikarna Kompetensplan, Önskemål, Uppföljning, Avstämning och Nivåskala, med utskriftsformat (liggande, rubriker på varje sida, sidnummer). Mina anteckningar följer bara med när personen själv exporterar. Skapas med DocumentFormat.OpenXml. Skriv ut i webbläsaren har egen utskrifts-CSS.
    - Personsidan visar ett kort med status, ifyllda rader och förflyttningar (hela planen) eller önskemålen (planerare).
    - Flytta in i trädet (v1.23, policy `Kompetensmodell`, `POST /api/people/{key}/competency-plan/rows/{rowId}/to-tree?period=`): en egen rad blir ett nytt område under `parentId` (namnet från raden, prioritet, nyckelkompetens och kompetenstyp) eller kopplas till ett befintligt område (`nodeId`). Är området en nyckelkompetens i planens träd (eller den andra rollens) blir raden en rad från trädet och behåller det ifyllda; en tom rad för samma område tas bort, en ifylld ger fel. Annars står raden kvar under Egna rader med områdets namn och prioritet, och flyttar upp om området blir nyckelkompetens. Egna rader med samma namn (samma nyckel som kompetenser) i andra planer i perioder som inte är stängda kopplas också. Planens Senast ändrad rörs inte. Loggas som ett nytt område i kompetensmatrisen (utan person) och en neutral rad per plan. Svaret: `{ plan, node, otherPlans }`. Ingen ny tabell.
    - Datamodell (bara tillägg, migreringen `Kompetensplaner`): `CompetencyPeriod`, `CompetencyPlan`, `CompetencyPlanRow`, `CompetencyPlanWish`, `CompetencyFollowUp` och `PrivateNote`.
    - API: `GET /api/competency/periods`, `GET /api/competency/periods/current`, `POST`, `PUT` och `DELETE /api/competency/periods/{id}`, `GET /api/competency/plans?period=`, `GET` och `PUT /api/people/{key}/competency-plan`, `POST …/competency-plan/other-role`, `…/submit` och `…/review`, `POST /api/competency/rows/{id}/follow-ups` och `/api/me/notes`.
    - Demodata och demoläget: planperioden Kompetensplan {år} och Kalle Ankas plan med två förflyttningar och önskemål.

### Uppföljning och översikt (v1.21)

46. ✅ **Uppföljning och översikt för utbildningssamordnaren**
    - `/kompetensplaner` har flikarna Planperioden (status per person och team, dagar kvar), Att följa upp, Flera vill samma, Sårbarheter, Matris, Hinder och Planperioder (`?flik=`). Allt räknas på aktiva personer i planperioden (`?period=`), med team (`?team=`) bara teamets.
    - Att följa upp: förflyttningar som inte är klara eller strukna, där uppföljningen har passerat eller infaller inom fönstret (inställning, 14 dagar). *Lägg till uppföljning* skriver i radens logg och kan ändra status.
    - Flera vill samma: områden där minst N vill höja sig (inställning, 3), med vilka, Nu och Mål, de som kan hålla kurs i området (önskemålen), antal kommande kurser och *Skapa kurs*. Också hur många som vill mot en annan roll.
    - Sårbarheter: nyckelkompetenser med prioritet Hög eller Medel där högst en person har nivå 4 eller mer, nu eller efter förflyttningarna (Mål, och Nu för strukna), med de som vill trappa ned under 4.
    - Matris: personer × nyckelkompetenser med Nu → Mål, färgad efter Nu, filter på team och kompetenstyp och summeringen nivå 4 eller mer, förväntad nivå och svar. Excel (`GET /api/competency/matrix.xlsx`): `Kompetensmatris {period}.xlsx` med flikarna Sammanfattning, Matris, Planer (en rad per person och nyckelkompetens, med filter) och Uppföljningar.
    - Hinder: Vad hindrade? per typ, med vilka och texten.
    - Kompetensmatrisen, linser (`?lins=`): Behov och täckning (antal personer med områdets kopplade kompetenser; röd vid prioritet Hög eller Medel och högst en person) och Nivåer (fördelningen av Nu och hur många som vill höja sig, filter på team). Samordnare och admin ser vilka. Planerare ser bara siffrorna och bara vid minst 3 svar, annars "Färre än 3 svar". Andra ser inte linsen Nivåer.
    - Kurser: *Jag är intresserad* för den som är inloggad och kopplad till en person, för kurser som inte har varit. Antalet syns för alla och namnen för samordnare och admin. Loggas. I planen visas *Kursen passar din förflyttning* på rader som ska höjas när en kommande kurs finns i området.
    - Översikten: *Att hålla koll på* har för samordnaren en del Kompetensplaner (uppföljningar som har passerat, planer som inte är inlämnade och sista dag, flera vill höja sig). Kortet *Kommande kurser* för alla.
    - Sökningen: grupperna Kompetensmatris (områden) och Kurser, med `/kompetensmatris?omrade=` och `?kurs=`.
    - Inställningar: Flera vill samma (1–50 personer) och Att följa upp (0–365 dagar) under Kompetensmatris › Inställningar.
    - Datamodell (bara tillägg, migreringen `Kompetensuppfoljning`): `CourseInterest` och `AppSettings.CourseCandidateThreshold` och `FollowUpWindowDays`.
    - API: `GET /api/competency/overview`, `GET /api/competency/matrix` och `matrix.xlsx` (Utbildning), `GET /api/competency/levels` (Planner eller Utbildning), `POST` och `DELETE /api/competency/courses/{id}/interest`.

### Önskemål i planeringen (v1.22)

47. ✅ **Önskemål i planeringen**
    - Önskemålen kommer från varje aktiv persons senaste plan i en planperiod som har öppnat. Önskemål som markerats som inte längre aktuella räknas inte.
    - **Matchning mot ett uppdrag** (`Services/Wishes.cs`, samma regler i `frontend/src/utils/wishes.js`): ett märke matchar när alla dess ord finns i följd i uppdragets applikationer (namn eller vald applikation), applikationernas teknikfält eller uppdragets namn. Orden jämförs som kompetenser (utan skiftläge, punkter och bindestreck), så Vue matchar Vue 3 och .NET matchar .NET 10, men Java matchar inte JavaScript. Kompetenser i katalogen räknas med sina andra stavningar och områden i matrisen med sina kopplade kompetenser. Teknikfält: länkar räknas inte, Ja blir fältets namn (Container), Nej räknas inte och ett värde utan bokstäver får fältets namn före (Node-version 22). Värdet uppdraget uppgraderar från räknas också. Kan hålla kurser i matchas inte.
    - **Tilldela uppdrag** (`AllocationDialog.vue`): önskemålen som matchar visas i listan med resurser och i en ruta när en person är vald, med vad de matchade. Listan sorteras med Vill göra mer och Vill hjälpa till att bygga upp först och Vill inte jobba med och Vill göra mindre sist (kan stängas av).
    - **Teamsidan:** kortet *Teamets önskemål*, märkena per lista med antal och vilka, och Vill utvecklas mot.
    - **Utvecklare:** filtret *Vill göra mer av* (`?villmer=`).
    - Bara planerare och admin. Personsidans kort Önskemål för planerare finns sedan v1.20.
    - Datamodell: inget nytt.
    - API: `GET /api/people/wishes?team=&assignment=` (Planner). Läsare, Teammedlem och samordnare utan grundrollen Planerare får 403.
