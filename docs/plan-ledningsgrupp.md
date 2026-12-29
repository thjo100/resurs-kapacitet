# Ledningsgruppens veckomöte (v1.45, byggt)

Funktionschefen håller ett veckomöte med ledningsgruppen: teamledarna och arkitekten. PULS ger mötet en agenda som alla
fyller på, punkter från appen som behöver prioriteras, ett mötesläge med anteckningar, beslut och åtgärder, och protokoll.
Skisserna finns i projektmappen `ledningsgrupp/skisser/` (1–7).

## Beslut

- **Ingen röstning.** Ledningsgruppen är liten. Chefen drar punkterna i den ordning de ska tas, det viktigaste överst.
- **Fria anteckningar** per punkt, med samma synlighet som resten av mötet.
- **Admin kan inte läsa innehållet**, varken i appen eller i det servern lämnar ut. Det gäller planerare också.
- **En ledningsgrupp.** Den skapas av en funktionschef, som blir ägare. Fler grupper kan komma senare.
- **Förslag från appen**, fyra regler: överbelagda team, uppdrag utan timmar, veckor med mycket frånvaro och teknik som
  slutar få stöd. Inget hamnar på agendan av sig självt: chefen väljer Lägg till eller Inte nu.
- Mötesbokning, video och transkribering byggs inte (Outlook och Teams gör det). Inställningarna har en länk till mötet.

- **Fria punkter när som helst** (v1.45.1): bara rubrik krävs, även efter sista dag för inskick och mitt under mötet.
  Sista dag för inskick är en påminnelse, ingen spärr. Mötesläget har ingen räknande klocka.

- **Realtid** (v1.45.1): `GET /api/leadership/events` (server-sent events) säger till när något ändrats under
  `/api/leadership`, och sidan hämtar då om det den själv får se. Signalen är bara ett nummer, aldrig innehåll, så att
  punkter till bara chefen aldrig når andra. Bara medlemmar når kanalen, och medlemskapet kontrolleras vid varje
  ändring. Anteckningar som någon håller på att skriva skrivs inte över. Fungerar inte kanalen hämtas sidan var 15:e
  sekund. Logiken i `Services/LeadershipChanges.cs` (en server, i minnet).

- **Lämna över** (v1.45.2): chefen kan lämna över gruppen till ett annat aktivt konto med rollen Funktionschef
  (`POST /api/leadership/owner`). Allt följer med, den nya chefen ser punkterna till chefen och den förra blir medlem.
  En funktionschef som inte är med får bara `ownerName` från `GET /me`, inget annat. Andra roller får inte veta att
  gruppen finns.

## Behörigheter (minsta behörighet)

- Bara ägaren och medlemmarna (aktiva konton) når `/api/leadership`. Alla andra, admin och planerare också, får 404 på
  allt utom `GET /me`, som bara säger om man kan skapa gruppen.
- En punkt med *Bara chefen* syns bara för chefen och den som skickade in den, och räknas inte i det andra ser.
- Bara ägaren ändrar inställningar, medlemmar, ordningen och skjuter upp punkter. Den som skickade in en punkt kan ändra
  och ta bort den.
- Förslagen räknas i webbläsaren ur det medlemmen redan får se: planeringen, frånvaro som bara *Ledig* (aldrig typen) och
  livscykeln. Ej berättad Slutar, samtal, kompetensnivåer och säkerhetslarm används aldrig.
- Ändringsloggen (`db.Log`) skriver bara att något skapats eller ändrats, aldrig rubriker eller text, och raderna
  (`EntityType = "Ledningsgrupp"`) syns bara för medlemmarna och admin (`ChangeLogAccess.VisibleAsync`).

## Flödet

1. Mötet räknas fram ur inställningarna (`Leadership.NextDate`, hoppar över helgdagar om det är valt).
2. Medlemmarna skickar in punkter, helst före sista dag för inskick. Rutan *Från ledningsgruppen* på Översikt påminner från
   påminnelsetiden och visar ens egna öppna åtgärder.
3. *Starta mötet* fryser läget (nyckeltalen) i mötet. En punkt i taget, uppföljningen av åtgärder först.
4. *Avsluta mötet* sätter mötet till Avslutat. Punkter med status Kvar följer med till nästa möte (räknas i `CarryCount`).
   Protokollet visar punkterna, anteckningarna, besluten och åtgärderna från mötet.

## Kod

- `Services/Leadership.cs` (behörighet, datum, nästa möte, avsluta) och `Endpoints/LeadershipEndpoints.cs`.
- Entiteter `LeadershipGroup`, `LeadershipMember`, `LeadershipMeeting`, `LeadershipItem`, `LeadershipDecision`,
  `LeadershipAction`, `LeadershipDismissal`. Migreringen `Ledningsgrupp` lägger bara till tabeller.
- Frontend: `views/LeadershipView.vue`, `components/Leadership*.vue`, förslagen i `utils/leadership.js`.
- Tester: `LeadershipTests.cs` och `utils/leadership.test.js`.

## Senare

- Notis eller e-post när påminnelsen går ut, och när man får en åtgärd.
- Dela ett beslut med teamen, som blir en info från chefen.
- Fler mötesgrupper, till exempel teamledaren med sitt team.
