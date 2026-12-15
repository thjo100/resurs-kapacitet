# Plan: koppla kompetenskatalogen till kompetensmatrisen

Status: **B valt och byggt i v1.25**, plus första delen av C (personens kompetenser per rad i kompetensplanen). Skisser: https://claude.ai/artifact/JeWHLFCxuGkWKN3bu5vBgp

## Beslut (december 2026)

- Alternativ B byggs. Matrisen blir strukturen man bläddrar i, men katalogen är fortfarande öppen.
- Personens valda kompetenser ska också finnas i kompetensplanen som grund: varje rad visar de kompetenser som är kopplade till nyckelkompetensen eller områden under den (`PlanRowDto.Skills`). Ingen nivå räknas fram. Visas för den som ser planen; döljer personen sina kompetenser ser bara personen själv dem.
- Ändringen av områden sker i `PUT /api/skills/{id}` med `nodeIds` (null = orört), inte en egen endpoint. Loggas som "Område i kompetensmatrisen: … → …".
- v1.25.1: matrisen i skarp miljö hade inga nyckelkompetenser, så planen visade inga kompetenser alls. Nu följer alla personens kompetenser med i planen (`CompetencyPlanDto.Skills`) i kortet *Dina kompetenser*, grupperade som på personsidan, och en kompetens blir en egen rad med ett klick (inom gränsen fem egna rader). Att göra varje kompetens till en rad automatiskt valdes bort, eftersom planen ska byggas kring nyckelkompetenserna.
- *Hör inte till matrisen* (flaggan i A) byggs inte nu.
- Områden utan kopplade kompetenser visas inte i Bläddra, bara grenar som har kompetenser.
- Resten av C (påminnelser om taggar att lägga till, siffror från planerna i linsen) är kvar som idé.

## Nuläge

- **Kompetenskatalogen (v1.16)**: `Skill`, `SkillAlias`, `ResourceSkill`. Personerna väljer taggar i `SkillPicker.vue` på Redigera min sida. Kategori är fritext (`Skill.Category`). Admin › Kompetenser (`SkillsAdmin.vue`) byter namn, slår ihop och sätter kategori.
- **Kompetensmatrisen (v1.19)**: `CompetencyNode` i ett träd, med prioritet, kurser och nyckelkompetenser som blir rader i kompetensplanen (v1.20).
- **Kopplingen finns redan, men åt ett håll**: `CompetencyNodeSkill (NodeId, SkillId)`. Den sätts under ✎ på ett område (*Kopplade kompetenser*, `CompetencyNodeDialog.vue`) och används bara av linsen *Behov och täckning* (`Competency.ModelAsync`, `coverage`). Sammanslagning i katalogen flyttar kopplingarna (`SkillEndpoints`), och importen tar med dem som namn.
- Det som saknas:
  1. Den som väljer en tagg ser aldrig var den hör hemma i matrisen.
  2. Admin kan inte se eller sätta område från katalogens håll, och hittar inte okopplade kompetenser.
  3. Taggarna och nivåerna i kompetensplanen vet inget om varandra.

Alla tre alternativen använder den tabell som finns. Ingen ny tabell behövs för A och B.

## Alternativ A: Koppla från katalogen (liten)

- `GET /api/skills` får `nodes: [{ id, path }]` per kompetens, t.ex. "Frontend/klient › Ramverk".
- Admin › Kompetenser: kolumnen *Område i matrisen* och filtret *Inte kopplade (n)*. Redigeringsdialogen får en områdesväljare (flera områden går). Ny endpoint `PUT /api/skills/{id}/nodes` (Planner), loggas med `db.Log(...)`.
- v1.25.1: matrisen i skarp miljö hade inga nyckelkompetenser, så planen visade inga kompetenser alls. Nu följer alla personens kompetenser med i planen (`CompetencyPlanDto.Skills`) i kortet *Dina kompetenser*, grupperade som på personsidan, och en kompetens blir en egen rad med ett klick (inom gränsen fem egna rader). Att göra varje kompetens till en rad automatiskt valdes bort, eftersom planen ska byggas kring nyckelkompetenserna.
- *Hör inte till matrisen*: en flagga så att t.ex. Scrum inte ligger kvar i filtret. Kräver en kolumn (`Skill.OutsideMatrix`, bool, default false) – bakåtkompatibel migrering. Kan hoppas över i en första version.
- Kompetensväljaren visar området under träffen ("Vue · 7 personer / Frontend/klient › Ramverk"). Personsidans taggar får området i `title`.
- Panelen för ett område listar kopplade kompetenser med antal och länk till `/utvecklare?kompetens=…`.

## Alternativ B: Välj i matrisens struktur (rekommenderas)

Allt i A, plus:

- *Bläddra bland alla* i `SkillPicker.vue` får växeln **Kompetensmatrisen | Kategori**. Matrisläget grupperar efter trädet: rot › område › kopplade kompetenser, med nyckelkompetenserna märkta. Område utan kopplade kompetenser visas nedtonat. Det som inte är kopplat ligger sist under *Utanför matrisen*, grupperat på kategori.
- Bara grenar med valda kompetenser är utfällda från start.
- Personsidan grupperar taggarna under närmaste nyckelkompetens (annars roten), med *Övrigt* sist. Under fem taggar visas de som i dag.
- Filtret i Utvecklare kan få grupperingen på samma sätt (valfritt).
- Grupperingen räknas i `frontend/src/utils/skills.js` från modellen (`/api/competency`) och katalogen. Ingen ny tabell.

Storlek: en release, medel. Förslag v1.25.

## Alternativ C: Taggarna möter kompetensplanen (större, efter A)

- Min kompetensplan: kolumnen *Dina kompetenser här* med personens taggar som är kopplade till nyckelkompetensen eller dess underområden.
- Påminnelse när det finns taggar men Nu inte är satt, och förslag att lägga till en kopplad tagg när Nu ≥ 3 och taggen saknas. Ingen nivå räknas fram ur taggarna.
- Linsen *Behov och täckning* visar både antal med taggar och antal med Nu ≥ 3 i planerna, med dagens regel: bara sammanställt och bara när minst 3 har svarat.
- Rör planerna, som är skyddade. Lämpligt efter att planperioden januari 2027 har startat.

## Gemensamt för alla

- Release notes: ny post överst i `ReleaseNotes.json`.
- Tester: backend för endpoint och loggrad, Vitest för grupperingen i `utils/skills.js`, mockApi i demoläget.
- Rollback: A och B ändrar inget i databasen (utom den valfria flaggan i A, som bara läggs till).
