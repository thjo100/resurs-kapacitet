# Funktionsspecifikation – Resurs & Kapacitet

Framtagen tillsammans med agenten *resursplanerare* (`.claude/agents/resursplanerare.md`).
✅ = finns i version 1.0, ⏳ = förslag till senare version.

## Datamodell

| Entitet | Fält |
|---|---|
| **Resurs** | namn, team, roll/kompetens, typ (intern/konsult), kapacitet h/mån vid 100 % (tomt = standard), sysselsättningsgrad %, start- och slutdatum, aktiv, kommentar. Personsida (v1.7): adress, Just nu-status och när den försvinner, Om mig (sanerad HTML), kompetenser, omslag (färg, mönster), dolda delar, profilbild (egen tabell) |
| **Kapacitetsavvikelse** | resurs, år, månad, tillgängliga timmar, orsak (semester, föräldraledighet, utbildning …) – ersätter beräknad kapacitet den månaden |
| **Team** | namn, teamledare, beskrivning, färg, sortering, aktiv. Teamsida (v1.7): adress, Om oss, Så beställer du, länkar (egen tabell), dolda delar |
| **Adressalias** | gamla adresser till team- och personsidor, så att länkar fortsätter att fungera efter namnbyte |
| **Förvaltningsobjekt / projekt** | namn, typ, ägare/förvaltningsledare, budget h/år, färg, aktiv |
| **Uppdrag** | namn, objekt, estimat (timmar att fördela), prioritet (rang i backloggen), status (Backlogg / Planerad / Pågående / Pausad / Klar), start/slut, beställare, ansvarig, beskrivning. Tidkoder (v1.8) |
| **Tidkod** (v1.8) | uppdrag, ProjKod, VHTKod, SpecKod (text, bara siffror), benämning, standard, ordning. Samma tidkod kan bara finnas på ett uppdrag |
| **Applikation** (v1.8) | namn, adress, team, förvaltningsobjekt, DevOps-länk, beskrivning, aktiv, uppdrag (många till många), kontaktpersoner (IT eller verksamheten: namn, roll, e-post), värden i applikationsfälten |
| **Applikationsfält** (v1.8) | namn, typ (Lista / Text / Länk), visas som kolumn, ordning, listans värden |
| **Allokering** | resurs × uppdrag (en rad i planeringen) + timmar per år och månad, kommentar |
| **Ändringslogg** | tidpunkt, användare, typ, åtgärd, läsbar sammanfattning (t.ex. "Kalle Anka · UppdragX (2026): JAN 100→80") |
| **Användare** | användarnamn, namn, lösenordshash (PBKDF2), roll (Läsare / Teammedlem / Planerare / Admin), kopplad resurs (valfri), aktiv, måste byta lösenord |
| **Inställningar** | standardkapacitet, planeringstak, månadsfaktorer, färgtrösklar, kräv inloggning för läsning, lagringstid för logg |
| **Release notes** | `ReleaseNotes.json` i koden – version, datum, rubrik, punkter (Nytt / Förbättrat / Rättat) |

## Beräkningar

- **Kapacitet(r, m)** = (resursens kapacitet ?? standard 160 h) × sysselsättningsgrad × månadsfaktor × planeringstak (90 %).
  Finns en avvikelse används den i stället. Utanför anställningsperioden är kapaciteten 0.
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
3. ✅ **Uppdragssammanställning** per objekt med estimat, fördelat, kvar och timmar per månad. Varje uppdrag kan expanderas till resurser.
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
28. ✅ **Tidkoder på uppdrag** (v1.8)
    - Visas `71420 · 3120 · 0418` med kopieringsknapp som kopierar `71420 3120 0418`.
    - Flera tidkoder per uppdrag (högst 10) med benämning och en standardkod. Bara siffror, alla tre koderna, samma tidkod inte på två uppdrag.
    - Syns i uppdragslistan, på team- och personsidor och i sökningen.
29. ✅ **Import av uppdragsmatrisen** (v1.8) på `/applikationer/importera`
    - Klistra in från Excel eller Word, koppla kolumner (gissas från rubrikerna), granska varje rad och provkör innan något sparas.
    - Matchning på applikationens namn. Tidkoden kopplar till uppdraget som har den; har uppdraget flera tidkoder räcker en.
    - Saknas uppdraget: skapa i backloggen, koppla till befintligt uppdrag eller spara utan uppdrag. Inget tas bort.
30. ✅ **Applikationsfält** (v1.8) under Admin
    - Lista, text eller länk. Nya listvärden läggs till automatiskt; namnbyte på ett värde följer med till applikationerna. Ett värde som används kan inte tas bort.
