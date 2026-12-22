# Plan: kompetensbehov på uppdrag och matchning

Status 2026-12-21: **fas 1 byggd i v1.37.0** (fas 2 är inte byggd). Avvikelser: filtret Saknar behov i Backloggen och fokusområden i demoläget är inte med. Koden: `Services/SkillNeeds.cs`, `Endpoints/AssignmentEndpoints.cs`, `frontend/src/utils/match.js`, `components/SkillNeedsCard.vue`, `SkillMatchCard.vue`, `NeedBoxes.vue`, `ReasonChips.vue` och `AllocationDialog.vue`. Tester: `SkillNeedTests.cs` och `match.test.js`. Beslut 21 dec: Måste och Bra att ha, utan nivåer (följdfråga 1 och 3). Förslaget ger v1.37 (fas 1) och v1.38 (fas 2). De rekommenderade svaren på följdfrågorna gäller om inget annat sägs.

## Skisser

Ligger i projektfilerna under `kompetensbehov/skisser/` (PNG) och som källa i `kompetensbehov.html`. All data är påhittad.

| Skiss | Fil | Innehåll |
|---|---|---|
| 1 | `1-uppdragssidan.png` | Kortet **Kompetensbehov** (Måste / Bra att ha), förslag från applikationen och kortet **Förslag på personer**. |
| 2 | `2-tilldela.png` | Tilldela-dialogen: resursväljaren blir en tabell som sorteras på matchning, med Varför. |
| 3 | `3-efterfragat.png` | Fas 2: **Efterfrågat i uppdrag** under Kompetensplaner – behov mot hur många som har kompetensen. |

## Det som finns i dag

- **Kompetenskatalogen** (v1.16): `Skill` med alias, kopplad till personer (`ResourceSkill`) och till områden i kompetensmatrisen (`CompetencyNodeSkill`, v1.25). Inga nivåer.
- **Önskemål i planeringen** (v1.22): `Services/Wishes.cs` och `frontend/src/utils/wishes.js` matchar önskemålen i kompetensplanerna mot uppdragets applikationer, teknikfält och namn. Dialogen Tilldela kan *Sortera på önskemål*.
- **Uppdraget** har applikationer (`ApplicationAssignment`), objekt med ansvarigt team (v1.36), period och estimat – men inget om vilken kompetens som behövs.
- **Nivåerna** (Nu och Mål) finns bara i kompetensplanerna, och de syns inte för planerare. De kan därför **inte** användas i matchningen.

## Omvärldsspaning

| Område | Hur andra gör | Hos oss |
|---|---|---|
| Behov på uppdrag | Dynamics 365 Project Operations har en *resource requirement* per roll med kompetenser och lägsta nivå. Runn och Teamwork sätter kompetenser på projektroller och uppgifter. | **Med:** kompetenser ur katalogen på uppdraget, Måste eller Bra att ha. |
| Nivåer | Runn och Dynamics har 1–5 per kompetens och filtrerar på "minst nivå 3". | **Inte nu.** Nivåerna finns bara i de privata kompetensplanerna. Kan läggas till senare (följdfråga 3). |
| Förslag | Dynamics rangordnar förslag på kompetens *och* tillgänglighet i perioden. Teamwork: "rätt person, inte bara en ledig". | **Med:** Måste först, sedan Bra att ha, sedan ledig tid i uppdragets period. |
| Förklaring | Verktygen visar vilka kompetenser som matchar och vilka som saknas. Ett ogenomskinligt procenttal ifrågasätts. | **Med:** inget procenttal. Rutor för behoven och chips för Varför. |
| Filter | Float och Runn filtrerar personer på taggar eller kompetens i schemat. | **Med:** "Bara de som har alla Måste". Resten fälls ihop men går att välja. |
| Erfarenhet | Kantata och Dynamics räknar in tidigare projekt hos kunden. | **Med:** "Jobbat med appen" – tid på uppdrag för samma applikation senaste två åren. |
| Glapp | Skills-verktyg (Runn, Skills Base) visar efterfrågan mot utbud som underlag för utbildning. | **Fas 2:** Efterfrågat i uppdrag, kopplat till kompetensplanerna. |

**Räcker det?** Ja. Det viktigaste från spaningen: (1) förklara matchningen i stället för att ge en poäng, (2) väg in ledig tid, inte bara kompetens, (3) hämta behoven från applikationen så att ingen behöver skriva in allt, (4) använd glappet som underlag för kompetensplanerna.

Källor:

- [Dynamics 365 Project Operations: Define skills and proficiencies](https://learn.microsoft.com/en-us/dynamics365/project-operations/resource-management/define-skills-proficiencies), [Get recommendations for a project team member](https://learn.microsoft.com/en-us/dynamics365/project-operations/resource-management/get-recommendations-for-project-team-members)
- [Runn: Skills and levels](https://help.runn.io/en/articles/6378438-what-are-skills-and-levels), [Runn: Filter for skills](https://help.runn.io/en/articles/6378468-how-can-i-filter-for-skills)
- [Float: Tags](https://support.float.com/en/articles/13670583-tags)
- [Teamwork: Skills-based resource planning](https://www.teamwork.com/blog/skills-based-resource-planning/), [Match the right people to the right work](https://www.teamwork.com/blog/match-the-right-people-with-skills/)

## Begrepp

| Begrepp | Betyder |
|---|---|
| **Kompetensbehov** | En kompetens ur katalogen på ett uppdrag, med **Måste** eller **Bra att ha**. |
| **Matchning** | Vilka behov personen har i katalogen. Visas som rutor: blå kant = Måste, grön = har. |
| **Varför** | Kort förklaring: Jobbat med appen, önskemål (Vill mer / Vill inte), saknar ett Måste. |
| **Ledigt** | Kapacitet minus beläggning i uppdragets period, som i dag (frånvaro och klämdagar ingår). |

## Fas 1 · v1.37 · Behov och förslag (storlek: medel)

**Uppdraget (skiss 1)**

- Kortet Kompetensbehov på uppdragssidan, och samma fält i dialogen för att redigera uppdraget. Planerare och admin ändrar, alla som ser uppdraget ser behoven.
- Förslag från kopplade applikationer: teknikfälten matchas mot katalogen med samma regel som önskemålen (`techText`, `containsWords`, alias). Ett klick lägger till; inget sparas av sig självt.
- En kompetens som inte finns i katalogen går inte att skriva in här, så att behov och personer alltid talar om samma sak. Planerare kan lägga till i katalogen som i dag.
- Kortet Förslag på personer: tre bästa i uppdragets ansvariga team, sedan Visa alla.

**Tilldela (skiss 2)**

- Resursväljaren blir en tabell med Matchning, Ledigt i perioden och Varför. Sortering: Bäst matchning (förval när behov finns), Mest ledig tid, Namn.
- Kryssrutan *Sortera på önskemål* ersätts: önskemålen ingår i Varför och avgör vid lika matchning.
- Ordningen: alla Måste → antal Bra att ha → önskemålspoäng → ledig tid. Inget procenttal.

**Övrigt**

- Backloggen: en liten rad "2 Måste · 3 Bra att ha" på kortet, och filtret "Saknar behov".
- JSON-export/import och Excel får kolumnen Kompetensbehov (sist).
- Ändringsloggen: "Kompetensbehov på Ny inloggning: lade till OpenID Connect (Måste)".
- Release notes, Kom igång och lathunden får en rad.

**Data och API (bakåtkompatibelt)**

- Ny tabell `AssignmentSkills` (`AssignmentId`, `SkillId`, `IsRequired`, `SortOrder`). Bara en ny tabell, så en rollback till v1.36 går bra.
- Slås två kompetenser ihop i katalogen flyttas behoven med, som personernas kopplingar.
- `GET /api/assignments/{id}` får `skills` sist. `PUT /api/assignments/{id}/skills` (Planner). `GET /api/assignments/{id}/matches?year=` ger personerna med matchning, ledigt och varför – samma regler i `Services/SkillMatch.cs` och `frontend/src/utils/match.js`, med samma testfall.

## Fas 2 · senare version (v1.38 blev info från chefen) · Efterfrågat i uppdrag (storlek: liten–medel)

- Fliken **Efterfrågat i uppdrag** under Kompetensplaner (skiss 3), för utbildningssamordnare, planerare och admin: per kompetens antal uppdrag, timmar, hur många som har den och hur många som vill mer / bygga upp.
- Antal, inga namn på önskemålen för andra än samordnaren (som i dag).
- Kortet Att hålla koll på (Översikt) för planerare: "2 Måste som ingen i teamet har".
- Ger underlag inför planperioden i januari 2027: kurser och förflyttningar där glappet är störst.

## Följdfrågor (rekommendation i fetstil)

1. ~~Måste och Bra att ha, eller bara en lista?~~ **Beslutat 21 dec: Måste och Bra att ha.** Det är det som gör sorteringen begriplig.
2. Behov per uppdrag eller per tilldelning (roll)? **Per uppdrag.** Ett uppdrag har oftast 1–3 personer; roller per uppdrag kan komma senare.
3. ~~Nivåer på kompetenserna?~~ **Beslutat 21 dec: inte nu.** Kräver en självskattad nivå i katalogen som planerare får se, vilket är ett eget beslut om integritet.
4. Ska behov kunna läggas på applikationen, så att alla uppdrag på den ärver dem? **Nej, förslag räcker.** Applikationens teknikfält ger redan förslagen.
5. Ska fokusområden räknas in i matchningen? **Ja, som Varför-chip** ("Fokus: Frontend") när ett behov hör till ett område med samma fokusområde, men inte i ordningen.
6. Ska konsulter visas i förslagen? **Ja, med märket Konsult**, som i dag.
7. Fas 2 i samma release? **Nej, egen release** när fas 1 har använts en tid och behoven finns.
