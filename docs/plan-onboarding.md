# Checklistor när någon börjar eller slutar

Status 2026-12-22: **byggt i v1.39** (Börjar och Slutar i samma release). Logiken finns i `Services/Onboarding.cs` (uppgifter, kontroller, behörigheter, kontoavstängning) och `Services/Handovers.cs` (det som ska lämnas över), API:et i `Endpoints/ChecklistEndpoints.cs`. Gränssnittet finns i `components/Checklist*.vue`, `MyTasks.vue`, `HandoverList.vue`, `PhaseBadge.vue` och `utils/checklists.js`. Testerna finns i `ChecklistTests.cs` och `checklists.test.js`.

## Så blev det, jämfört med planen nedan

- Ansvarig är alltid en roll. Vilken person det är räknas ut när listan läses, så ett byte av chef eller teamledare slår igenom direkt. `AssigneeUserId` finns därför inte.
- Faddern sparas på checklistan (`Checklist.BuddyResourceId`) och väljs direkt i listan.
- Egna uppgifter är märkta med `IsCustom` och går att ta bort. Uppgifter från mallen markeras *Behövs inte*.
- Slutar har kontrollen *Allt är överlämnat*, som bockas av när inget som måste lämnas över är kvar.
- *Starta din kompetensplan* bockas av när en rad är ifylld eller planen är inlämnad. Planen skapas redan när sidan öppnas, så det räcker inte att den finns.
- Mallarnas uppgifter flyttas med pilar i stället för att dras, så att det fungerar med tangentbord och på mobil.
- Kvar till senare: mejl om uppgifter, egen välkomstsida och export av checklistan.

## Önskemål

Thomas, 20 dec: lägg on- och offboarding i planen. Utgångspunkt från förslaget i projektchatten: **checklistor när någon börjar, slutar eller byter team**.

Thomas, 22 dec: teambyte ingår inte. Man väljer bara nytt team på personen, och personen behåller sina uppdrag, som idag.

Thomas, 22 dec: personen ska själv få en backlogg med uppgifter att bocka av, förslagsvis på Översikt.

## Granskning 22 dec

| Fynd | Ändring i planen |
|---|---|
| En SSO-inloggning skapar kontot men kopplar det inte till personen. Det gör bara admin. Utan koppling ser personen ingen lista. | Uppgiften Konto skapat och kopplat ligger på admin, tre dagar före start. |
| Bara admin får skapa personer och ändra team, roll och datum (`MasterDataEndpoints`). | Ny person är bara för admin. Chefen får sätta sista dagen för sina medarbetare (beslut 2). |
| Kontrollen Medarbetarsamtal inbokat skulle avslöja att ett samtal finns. Det får bara medarbetaren och chefen veta (404 för andra). | Kontrollen är borttagen. Chefen får en vanlig uppgift om uppföljning. |
| Kompetensplanen får bara personen, chefen, samordnaren och admin se. | Raden döljs för teamledare och planerare. |
| Slutdatumet syns för alla på personsidan, i API:et och i ändringsloggen, även utan inloggning om det inte krävs. | Nytt läge **Inte berättat för teamet än**. |
| Översikt räknar bara aktiva personer. Blir personen inaktiv på sista dagen försvinner årets timmar ur siffrorna. | Bara kontot stängs av. Personen är kvar som aktiv till årsskiftet, kapaciteten är ändå 0 efter slutdatumet. |
| Slutdatum används också för konsultavtal som ofta förlängs. | Kontot stängs bara av när checklistan Slutar är startad. |
| Ansvarig resurs på objekt (v1.36) saknades. | Tillagt som överlämning. |
| Praxis saknades: arbetsmiljö, informationssäkerhet, utrustning, behörigheter i andra system, semester. | Tillagt i standardmallarna. |
| UX: Slutar var rött som ett fel, Klar-knappen dubblerade kryssrutan, en teamledare såg ett annat team. | Rättat i skisserna. |
| Info från chefen (v1.38) följer kontot som är satt som chef. Byts chefen försvinner den gamla chefens info för medarbetarna, även kritisk, och den nya chefen kan inte ändra den. | När en chef slutar visas aktuell info som en egen punkt, så att den nya chefen kan skriva den på nytt före bytet. |
| Den som har slutat är kvar som aktiv till årsskiftet och skulle räknas som mottagare av chefens info och aldrig bekräfta. | Den som har slutat räknas bort i `ManagerNotes.EmployeesAsync` och Mina medarbetare från dagen efter sista dagen. |
| Info från chefen kan riktas till team men inte till en person. | Ingen personlig välkomstinfo. Välkomnandet ligger i Dina uppgifter. |

## Omvärldsspaning

| Område | Hur andra gör | Hos oss |
|---|---|---|
| Mallar och arbetsflöden | HR-system (Personio, Employment Hero, Dynamics 365 HR) har mallar för on- och offboarding med uppgifter, ansvarig och förfallodag räknad från start- eller slutdatum. Mallen väljs per avdelning eller anställningstyp. | **Med:** mallar per typ (Börjar, Slutar) och anställningstyp, dag relativt datumet, ansvarig som roll. |
| Ansvarig som roll | Uppgiften pekar på en roll (chef, IT, HR, den anställde), inte en namngiven person, så att mallen återanvänds. | **Med:** Chef, Teamledare, Planerare, Admin, Utbildningssamordnare, Personen själv. Rollen blir en person när checklistan startas. |
| Överlämning i resursplanering | Runn och Float låter dig sätta slutdatum, och planerat arbete efter slutdatum visas som en konflikt som ska planeras om innan personen arkiveras. | **Med, och mer:** appen vet också om fokusområden, applikationskontakter, teamledarskap och frånvarogodkännanden, och listar det som ska lämnas över. |
| Automatiska kontroller | HR-system bockar bara av det användaren klickar. | **Vår fördel:** punkter som appen själv kan se (konto kopplat, chef satt, kompetenser ifyllda, inga timmar efter slutdagen) bockas av av sig själva. |
| Praxis i Sverige | Arbetsmiljöverkets exempel på introduktion har med risker, utrymning, första hjälpen, tillbud och skyddsombud. KTH:s och Tibros checklistor vid avslut har med överlämning, utrustning, passerkort, behörigheter, semester och avslutningssamtal. | **Med** som vanliga uppgifter i standardmallarna. Intyg, arkiv och lön hör till HR. |
| HR-systemet bestämmer | Anställningen, utrustning och behörigheter hanteras i HR- och IT-system. | **Inte med:** vi beställer ingen utrustning och sparar inga skäl till att någon slutar. Fria punkter i mallen kan påminna om det som görs någon annanstans. |

Källor: [Personio: on- och offboardingmallar](https://support.personio.de/hc/en-us/articles/115002586245-Assign-and-manage-on-and-offboarding-templates), [Personio: arbetsflöden](https://support.personio.de/hc/en-us/articles/115002529589-Create-onboarding-and-offboarding-workflows), [Employment Hero: checklistor](https://help.employmenthero.com/hc/en-au/articles/17426670860943-Create-your-Onboarding-Offboarding-Checklists), [Dynamics 365 HR: uppgifter](https://learn.microsoft.com/en-us/dynamics365/human-resources/hr-task-mgmt), [Runn: när någon slutar](https://help.runn.io/en/articles/10753125-what-do-i-do-if-an-employee-leaves-the-company), [Arbetsmiljöverket: checklista introduktion](https://www.av.se/globalassets/filer/arbetsmiljoarbete-och-inspektioner/systematiskt-arbetsmiljoarbete-exempel-startpaket-handbok-06-1-kunskaper-checklista-introduktion.pdf), [KTH: checklista vid avslut](https://intra.kth.se/polopoly_fs/1.777195.1709803837!/Checklista%20f%C3%B6r%20chef%20och%20personaladministrat%C3%B6r%20vid%20avslut.pdf), [Tibro: checklista vid avslut](https://tibro.se/globalassets/c.-inredan/03.-human-resources-hr/chefshandbok/riktlinjer-och-dokument/anstallningens-grund/avslut-av-anstallning/checklista-vid-avslut-av-anstallning-2021-06-08.pdf), [Runn: arkivera personer](https://help.runn.io/en/articles/11573444-archive-unarchive-people).

## Begrepp

| Begrepp | Betyder |
|---|---|
| **Ändring** | Att någon **Börjar** eller **Slutar**, med ett datum. Startar en checklista. |
| **Mall** | Uppgifterna för en typ av ändring. Admin kan ha flera, t.ex. Börjar (intern) och Börjar (konsult). |
| **Uppgift** | Titel, valfri beskrivning, ansvarig roll, dag i förhållande till datumet (t.ex. −14 eller +30) och valfri länk till en plats i appen. |
| **Kontroll** | En uppgift som appen själv kan se är klar, t.ex. "Chef är satt". Den bockas av av sig själv och går inte att bocka för hand. Den som ansvarar kan markera den **Behövs inte**. |
| **Överlämning** | Något personen ansvarar för som måste gå till någon annan när hen slutar. |

## Så fungerar det

**Börjar.** Planerare eller admin väljer Starta checklista: Börjar på Utvecklare, teamsidan eller personsidan. Först väljs **Person som finns** eller **Ny person** (önskemål från Thomas, 22 dec):

- **Person som finns** (standard): listan visar först personer utan checklista som börjar framåt eller saknar konto, men alla aktiva personer går att söka fram. Startar man från personsidan är personen redan vald.
- Fält som redan är angivna på personen (team, roll, anställning, startdatum och chef) är **låsta** med ett lås, så att checklistan aldrig skriver över personsidan. Admin ändrar dem på personsidan, via en länk i dialogen.
- Tomma fält går att fylla i, och sparas då på personen. Planerare kan fylla i chefen, admin alla fält.
- **Ny person** visas bara för admin, som är den som får skapa personer idag. Alla fält är öppna.
- En person kan bara ha en öppen checklista av samma typ. Finns en redan visas den i stället.

Checklistan startar när dialogen sparas. Före startdagen syns personen som **Börjar 1 feb** och räknas inte i kapaciteten (det gör den redan via startdatumet). Admin skapar kontot och kopplar det till personen före första dagen, med samma e-post som i SSO. Då hittar första SSO-inloggningen rätt konto. Har personen redan en chef får chefen det vanliga säkerhetslarmet om en ny kontokoppling. Det ska vara så.

Kontroller: chef satt, första tilldelningen planerad, konto skapat och kopplat, har loggat in, bild och text på personsidan, kompetenser ifyllda, kompetensplan startad (om en planperiod är öppen).

Standardmallen Börjar – intern har 17 uppgifter, bland dem arbetsmiljö, informationssäkerhet, fadder, välkomstmöte och uppföljning efter första månaden. Konsult och praktikant får kortare mallar.

**Slutar.** Admin, eller chefen för sina medarbetare, startar checklistan med en sista dag. Chefen får bara sätta det datumet, inget annat på personen. Planerare ser checklistan och lämnar över timmarna, men kan inte starta den. Den är först **inte berättad för teamet**: datumet ligger bara i checklistan och syns för personen, chefen, planerare och admin. Knappen **Berätta för teamet** skriver slutdatumet på personen. Då ser alla det, kapaciteten räknas ner och teamledaren får sina uppgifter. Är det inte berättat när sista dagen närmar sig får chefen en påminnelse 14 dagar före.

Överlämningar som appen hittar:

- Tilldelade timmar efter sista dagen, per uppdrag. De flyttas till en kollega eller läggs tillbaka i Att fördela.
- Ansvarig för objekt, fokusområden och uppdrag.
- Kontaktperson på applikationer.
- Teamledare för ett team, både namnet och kontot.
- Chef för medarbetare. En ny chef måste vara satt före sista dagen. Medarbetarna godkänner den nya chefen för pågående samtal, som idag.
- Aktuell och schemalagd info som personen skrivit som chef. Den nya chefen behöver skriva den på nytt.
- Frånvaro som väntar på personens godkännande, och personens egen frånvaro efter sista dagen.
- Kurser där personen är lärare.

Knapparna följer dagens rättigheter: den som inte får göra ändringen ser raden men ingen knapp. Kontaktpersoner och ansvariga på uppdrag sparas som namn, så namnlika personer visas för kontroll innan något byts.

Vanliga uppgifter i mallen: kunskapsöverföring, semester och flextid, avslutningssamtal, lämna tillbaka dator, telefon och passerkort, avsluta behörigheter i andra system. Personen påminns om att exportera sina medarbetarsamtal, eftersom kontot stängs.

Dagen efter sista dagen stängs kontot av, om checklistan Slutar är startad. Det gäller inte den sista aktiva adminen. Då får admin en varning i stället. Personen är kvar som aktiv till årsskiftet, så att årets siffror stämmer, och märks **Har slutat**. Sedan gör admin personen inaktiv.

**Ändra eller avbryta.** Flyttas datumet följer uppgifternas datum med. En checklista kan avbrytas, t.ex. om någon tackar nej. Då tas öppna uppgifter bort och datumet på personen lämnas till admin.

**Byter team ingår inte.** Teamet byts på personsidan som idag och personen behåller sina uppdrag.

**Uppgifterna.** Varje uppgift har en ansvarig person och ett datum. Uppgifterna syns under **Att hantera** på Översikt för den som är ansvarig, från 14 dagar före datumet. Försenade blir röda. Rutan får egen data, för idag visar den bara frånvaro. Saknas någon i rollen, eller saknar teamledaren konto, går uppgiften till planerarna. Byts chefen eller teamledaren flyttas de öppna uppgifterna till den nya. En ny ruta på Översikt, **Börjar och slutar**, visar ändringarna de närmaste 60 dagarna. Planerare och admin ser alla, chefen sina medarbetare och teamledaren sitt team.

**Dina uppgifter.** Den som börjar får en egen lista på Översikt med uppgifterna där hen själv är ansvarig.

- Ordningen på Översikt: Från din chef (och Din info för chefer), säkerhetslarm, Dina uppgifter, Att hantera, sedan nyckeltal, frånvarovyer och teknikrutan. Larm går före uppgifter. Finns ingen info från chefen hamnar Dina uppgifter högre upp.
- Rutan går att fälla ihop och appen minns valet, som teknikrutan (`usePref`).
- Egna uppgifter visas bara här, inte också under Att hantera.
- På mobil läggs datum och knapp under texten.
- Hela listan syns från första inloggningen, grupperad i Första veckan och Första månaden, med datum och hur många som är klara. Försenade blir röda.
- Vanliga uppgifter bockar personen av själv. Kontrollerna är märkta **Bockas av automatiskt** och har en knapp till rätt sida, t.ex. Fyll i kompetenser.
- Klara uppgifter flyttas till **Visa klara**. De som bockats för hand går att ångra.
- En rad längst ner visar vad andra ordnar, t.ex. välkomstmötet och faddern.
- När allt är klart visas en tack-rad, och rutan försvinner dagen efter.
- Det är samma uppgifter som i checklistan på personsidan, så chefen och teamledaren ser framstegen där.
- Den som slutar får samma lista med sina egna uppgifter, om mallen har några.

**Egna kryssrutor.** Knappen **Lägg till uppgift** i en checklista lägger till en kryssruta bara för den personen: text, ansvarig, datum och valfri länk, t.ex. till IT-portalen. Admin lägger till det som alltid ska vara med i mallen. Kryssrutan är en påminnelse om något som görs i ett annat system. PULS skickar inget dit och kontrollerar inget där.

**Mallar.** Admin › Checklistor. En mall per typ och anställningstyp (Intern, Konsult, Praktikant). Uppgifterna dras i ordning, har ansvarig roll, dag relativt datumet och valfri länk. Kontrollerna väljs i en lista. Ändras en mall påverkas bara nya checklistor.

## Behörighet och integritet

| | Personen | Chefen (sina) | Teamledaren (sitt team) | Planerare | Admin | Övriga |
|---|---|---|---|---|---|---|
| Se checklistan | Ja | Ja | Ja, Slutar när det är berättat | Ja | Ja | Nej (404) |
| Starta Börjar | – | – | – | För person som finns | Ja | – |
| Starta Slutar och sätta sista dagen | – | Ja | – | Nej | Ja | – |
| Berätta för teamet | – | Ja | – | – | Ja | – |
| Bocka av | Sina | Alla | Sina | Alla | Alla | – |
| Lägga till egen uppgift | – | Ja | Ja, i sitt team | Ja | Ja | – |
| Lämna över | – | – | – | Ja | Ja | – |
| Ändra mallar | – | – | – | – | Ja | – |

- Kontrollerna görs i API:et, inte bara i vyn. Tester för varje ruta i tabellen.
- Alla som får se personsidan ser **Börjar 1 feb**, och **Slutar 31 mar** först när det är berättat.
- Kompetensplanens rad visas bara för den som får se planen. Inget om medarbetarsamtal visas.
- Rader i ändringsloggen om checklistor visas bara för den som får se checklistan, som för kompetensplaner.
- Inga skäl till att någon slutar och inget kommentarsfält. Dialogen påminner om att inte skriva känsliga uppgifter i egna uppgifter.
- Checklistorna kommer inte med i sökningen eller JSON-exporten.

## Datamodell (bara tillägg)

- `ChecklistTemplate` (Id, Kind: Borjar/Slutar, ResourceType?, Name, IsActive, SortOrder)
- `ChecklistTemplateTask` (Id, TemplateId, Title, Description?, Role, OffsetDays, Link?, CheckKey?, SortOrder)
- `Checklist` (Id, ResourceId, Kind, Date, TemplateId, AnnouncedAt?, StartedAt, StartedBy, ClosedAt?, CancelledAt?)
- `ChecklistTask` (Id, ChecklistId, Title, Description?, Role, AssigneeUserId?, OffsetDays, DueOn, Link?, CheckKey?, DoneAt?, DoneBy?, NotNeeded, SortOrder) – kopierad från mallen, så att en ändrad mall inte ändrar pågående checklistor.
- Att hantera blir en gemensam ruta för frånvaro och uppgifter.
- Avstängningen av konton körs i appen en gång i timmen, på samma sätt som kontrollen av säkerhetslarmen. Inget extra i driften.

Kontrollerna är kod (`Services/Onboarding.cs`), en nyckel per kontroll, så att admin bara väljer bland dem som finns. Varje skrivning loggas via `db.Log(...)`.

## Beslut (Thomas, 22 dec)

1. **HR- och IT-system.** Andra system används också. I PULS ska det gå att lägga till egna kryssrutor för det som görs där, både i mallen och i en enskild checklista.
2. **Vem sätter sista dagen.** Admin och chefen. Chefen bara för sina medarbetare, och bara det datumet.
3. **Sista dagen.** Kontot stängs av automatiskt dagen efter, när checklistan Slutar är startad. Personen blir inaktiv först efter årsskiftet.
4. **Konsulter och praktikanter.** Egna, kortare mallar. En mall per anställningstyp.
5. **Synlighet.** Kollegor ser "Ny i teamet" på teamsidan, bara namn och startdatum.
6. **Gallring.** Avslutade checklistor sparas ett år efter datumet. Sedan tar admin bort dem med en knapp, som för planperioderna.
