# Plan: funktionschefen lägger in frånvaro och har egna godkännanderegler

Status: förslag, inget är byggt. Uppdaterat 28 dec: Kompledig, Tjänstledig och Utbildning / kurs är borttagna som typer (blir Annan frånvaro), teamledaren får notis eller godkänner även när chefen lägger in. Skisserna finns i samma mapp (`1-…png` till `5-…png`, källan i `chefens-regler.html`). Alla namn är påhittade.

## Läget i dag (kontrollerat i koden, v1.42)

- **Vem kan lägga in frånvaro åt andra:** bara planerare och admin. Regeln är `Absences.CanEdit`: planerare, admin eller personen själv. En funktionschef har oftast rollen Läsare eller Teammedlem och tilläggsrollen Funktionschef, och räknas därför inte som planerare. Thomas bild stämmer alltså, med undantaget att planerare också kan.
- **Godkännande:** en gräns för alla, *Kräver godkännande när frånvaron är längre än X arbetsdagar* (standard 3). Är frånvaron längre godkänner teamledaren först och chefen sedan. Är den kortare godkänns den direkt, och båda får en notis.
- Frånvaro läggs in i hela och halva dagar. Det finns ingen frånvaro i timmar.

## 1. Funktionschefen lägger in frånvaro (skiss 1)

- Chefen kan lägga in, ändra och ta bort frånvaro för **sina medarbetare**, alltså de personer där hen står som chef på personsidan. Inga andra (minsta behörighet).
- I dialogen listar *Person* chefen själv och medarbetarna. Planerare och admin ser alla, som i dag.
- När chefen lägger in frånvaron räknas chefens godkännande direkt. Dialogen visar båda stegen var för sig (skiss 1): teamledarens steg enligt grundregeln och chefens steg enligt chefens regel för typen. Kräver regeln chefens godkännande står det *Du som chef: godkänd när du lägger in*. Säger regeln *Bara notis* står det *Chef: godkänns automatiskt*.
- Teamledaren får alltid koll på den:
  - Är frånvaron längre än grundregeln ska teamledaren godkänna den under *Att hantera*, precis som när medarbetaren själv lägger in den.
  - Är den kortare godkänns den direkt, men teamledaren får ändå en notis: *Petra Lind lade in semester 15–16 februari 2027 för Mira Holm.*
  - Teamledaren kan alltid se typen och perioden, eftersom hen redan hör till dem som ser detaljerna.
- Medarbetaren får en notis: *Petra Lind lade in semester 15–19 februari 2027 åt dig.* Raden skrivs i ändringsloggen.
- Samma gäller när chefen ändrar eller tar bort frånvaron: blir den längre går den tillbaka till teamledaren.
- Beslutat 28 dec: vid kort frånvaro som chefen lägger in räcker en notis till teamledaren.
- Samma regel används i API:t (`CanEdit` får kontrollen `v.UserId == r.ManagerUserId`), så den går inte att kringgå.

## 2. Två nivåer av godkännande

**Nivå 1, grundregeln (admin, skiss 2).** Det är dagens inställning. Den styr **teamledarens** godkännande och är standardvärdet för cheferna.

**Nivå 2, chefens regler (funktionschefen, skiss 3).** En ny sida, *Frånvaro › Mina godkännanderegler*, som bara funktionschefer ser. Den gäller bara chefens egna medarbetare. För varje frånvarotyp väljer chefen ett av följande:
- *Som grundregeln* (standard, för typer chefen inte har ställt in),
- *Godkänns automatiskt upp till N timmar eller dagar*. Längre än så kräver chefens uttryckliga godkännande,
- *Alltid automatiskt*, alltså bara en notis till chefen,
- 0 dagar betyder att chefen alltid godkänner, till exempel all semester.

**Så samspelar nivåerna (skiss 4):**
- Teamledaren behövs när frånvaron är längre än grundregeln.
- Chefen behövs när frånvaron är längre än chefens gräns för typen.
- Behövs ingen av dem godkänns frånvaron direkt, och båda får en notis.
- Behövs båda godkänner teamledaren först och chefen sedan, som i dag.
- Chefens gräns kan vara lägre än grundregeln, så att chefen ser all semester, eller högre, så att bara teamledaren godkänner kortare ledigheter.
- Ersättarregeln finns kvar: är den ena godkännaren ledig räcker den andra.

**Timmar eller dagar.** Gränsen kan anges i timmar eller dagar. Timmar räknas om med personens arbetsdag, alltså 8 h på heltid och 6,4 h på 80 %. Själva frånvaron läggs fortfarande in i hela och halva dagar, så en gräns på 4 h betyder i praktiken halvdag.

**Att hantera (skiss 5)** visar varför chefen behöver godkänna, med en länk till *Mina godkännanderegler*.

## Datamodell (bakåtkompatibel)

- En ny tabell `AbsenceApprovalRule` med kolumnerna ManagerUserId, Kind (null = övriga typer), Mode (Grundregel/Gräns/AlltidAutomatiskt), Amount och Unit (Timmar/Dagar). Unikt index på chef och typ.
- `Absence.CreatedByUserId int?`, så att det syns att chefen lade in frånvaron och att hens godkännande räknas.
- Allt läggs till och inget tas bort, så det går att gå tillbaka till förra versionen.
- Logik i `Absences.ApproversAsync`, där `ManagerRequired` jämförs mot chefens regel i stället för mot grundregeln. Samma regel används i förhandsvisningen.

## Frågor till Thomas (rekommendation först)

1. **Får chefens gräns vara högre än grundregeln?** Rekommendation: ja. Beslutat 28 dec: inget tak från admin, chefen bestämmer själv för sina medarbetare.
2. **Ska teamledaren också kunna lägga in frånvaro åt teamet?** Rekommendation: nej, bara chefen, planerare och admin. Det följer minsta behörighet.
3. **Timfrånvaro, till exempel 2 h läkarbesök?** Rekommendation: inte nu. Gränsen kan anges i timmar, men frånvaron läggs in i halvdagar. Timfrånvaro kan bli ett eget steg senare.
4. **Ska frånvaro som redan väntar följa nya regler?** Rekommendation: ja, eftersom godkännarna räknas fram när någon tittar, som i dag. Redan godkänd frånvaro påverkas inte.
5. **Ska ändringar av chefens regler loggas?** Rekommendation: ja, en rad i ändringsloggen, till exempel *Petra Lind: semester kräver alltid mitt godkännande (förut som grundregeln)*.

## Faser

| Version | Innehåll |
|---|---|
| v1.43 | Funktionschefen lägger in, ändrar och tar bort frånvaro för sina medarbetare, med notis och logg (skiss 1). |
| v1.44 | Mina godkännanderegler per typ i timmar eller dagar, och förklaringen i Att hantera (skiss 2–5). |
