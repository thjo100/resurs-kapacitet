# Plan: inloggning med SSO via OpenID Connect

Status 2026-12-15: **byggt i v1.26.0**. Beslut: grupperna ger rollen bara när kontot skapas, och admin kan koppla ihop ett befintligt konto med ett SSO-konto. Avvikelser från planen nedan: ett befintligt konto kopplas bara på verifierad e-post (inte på `preferred_username`, som leverantören inte garanterar), hemligheten monteras som en fil (`./secrets/Oidc__ClientSecret:/run/secrets/Oidc__ClientSecret`) i stället för en compose-secret (fungerar likadant i docker-compose och podman-compose), och övriga inställningar sätts i `.env` (`OIDC_AUTHORITY` m.fl.) så att `compose.yaml` bara behöver en rad ändrad. Driftinstruktionerna står i README, *Inloggning med SSO*. Fas 2 (stänga av lösenordsinloggning) är inte byggd.

## Mål

- Man loggar in med sitt konto hos identitetsleverantören (IdP:n) i stället för ett eget lösenord i appen.
- Grupperna man är med i hos IdP:n ger rollen i appen när kontot skapas (Läsare, Teammedlem, Planerare, Admin). Sedan styr admin rollen i appen.
- Befintliga konton behåller sin historik, sina visningsval och sin koppling till en resurs.
- Hemligheten (Client Secret) finns bara på servern, aldrig i Git, i chatten, i loggen eller i säkerhetskopian.
- Drift som förut: `pull`, `stop`, `run --rm backup`, `up -d`. Inga egna driftskript.

## Utgångsläge

- Inloggning med användarnamn och lösenord: `POST /api/auth/login` sätter kakan `rk_auth` (`Endpoints/AuthEndpoints.cs`).
- Rollerna finns som claims: en grundroll (`User.Role`) och tilläggsroller (`User.ExtraRoles`), se `Services/Roles.cs`.
- Kontot läses vid varje anrop (`Roles.RefreshPrincipal`), så en ändrad roll gäller direkt och ett inaktiverat konto loggas ut.
- `ForwardedHeaders` är redan på, så appen ser `https` bakom en reverse proxy.
- Nycklarna som skyddar kakor ligger i `/data/keys` (Data Protection).

## Leverantören

Från sidan "Det här behöver en app" (skärmbild i tråden):

| Uppgift | Värde |
|---|---|
| Discovery-URL | `https://gottsnack.systemutveckling-labb.lansstyrelsen.se/api/oidc/.well-known/openid-configuration` |
| Scopes | `openid profile email groups` |
| Gruppclaim | `groups`, med gruppernas **namn** (Admin → Grupper hos IdP:n) |
| Client ID och Client Secret | Finns hos Thomas. Skickas aldrig i chatten. |

Adressen gick inte att nå från byggmiljön, så detta kontrolleras från servern innan bygget (steg 1 nedan):

- att `grant_types_supported` har `authorization_code` och att `code_challenge_methods_supported` har `S256` (PKCE),
- vilken `token_endpoint_auth_methods_supported` som gäller (`client_secret_basic` eller `client_secret_post`),
- om `end_session_endpoint` finns (utloggning även hos IdP:n),
- att `groups` kommer i id-token eller från userinfo (appen hämtar userinfo för säkerhets skull).

## Så fungerar det

1. Inloggningssidan får knappen **Logga in med SSO** (texten går att ställa in). Fälten för lösenord finns kvar under "Logga in med lösenord".
2. Knappen går till `GET /api/auth/sso`, som skickar vidare till IdP:n (Authorization Code med PKCE, standardpaketet `Microsoft.AspNetCore.Authentication.OpenIdConnect`).
3. IdP:n skickar tillbaka till `https://<appens adress>/signin-oidc`. **Den adressen registreras som omdirigerings-URI** hos IdP:n.
4. Appen kontrollerar svaret, hittar eller skapar kontot (se nedan), sätter rollen från grupperna och loggar in med samma kaka `rk_auth` som i dag. Resten av appen märker ingen skillnad.
5. **Logga ut** loggar ut ur appen. Finns `end_session_endpoint` loggar den också ut hos IdP:n (kan stängas av).

Kakan för själva inloggningsflödet (korrelation och nonce) kräver HTTPS. Appen måste alltså nås via `https` (reverse proxy) för att SSO ska fungera. Utan inställningar är SSO avstängt och allt fungerar som i dag.

## Konton

Två nya kolumner i `Users` (lägg till, ta inte bort, så att v1.25 kan köras mot samma databas):

- `ExternalSubject`: IdP:ns `sub`, som aldrig ändras. Används för att känna igen kontot.
- `Email`: e-postadressen från IdP:n (visas i Admin › Användare).

`PasswordHash` får vara tom för konton som bara loggar in med SSO. Ett tomt värde kan aldrig matcha vid lösenordsinloggning.

### Första SSO-inloggningen

1. Finns ett konto med samma `ExternalSubject` används det.
2. Annars: finns ett aktivt konto vars användarnamn är samma som e-postadressen eller `preferred_username` (utan skillnad på stora och små bokstäver), och IdP:n säger att e-posten är verifierad, kopplas kontot. `ExternalSubject` sparas, och det loggas i ändringsloggen: "Anna Andersson kopplades till SSO".
3. Annars skapas ett nytt konto med namn och e-post från IdP:n, om personen är med i någon grupp som ger en roll (se nästa avsnitt). Är personen inte med i någon sådan grupp visas "Du har inte behörighet till Resurs & Kapacitet. Kontakta en admin." och inget konto skapas.

Ett inaktiverat konto (`IsActive = false`) kommer inte in, inte heller via SSO.

### Befintliga konton

- **Inget försvinner.** Konton, historik, visningsval och kopplingen till en resurs ligger kvar.
- Före införandet kan admin byta användarnamnet på befintliga konton till personens e-post hos IdP:n, så kopplas de automatiskt vid första SSO-inloggningen.

### Admin kopplar ihop konton

Har någon redan loggat in med SSO och fått ett nytt konto, fast det fanns ett gammalt, kopplar admin ihop dem i Admin › Användare:

1. Admin öppnar det **befintliga** kontot och väljer **Koppla till SSO-konto**.
2. En lista visar SSO-konton som inte är kopplade till något befintligt konto (namn, e-post, senaste inloggning). Admin väljer ett och bekräftar.
3. Det befintliga kontot får SSO-kopplingen (`ExternalSubject` och `Email`). Det behåller sitt id, sin roll, historik, sina visningsval och kopplingen till personsidan. Nästa SSO-inloggning hamnar i det kontot.
4. Det nya SSO-kontot görs inaktivt (tas inte bort, så att ändringsloggen och en återgång till förra versionen fungerar) och märks "Sammanslaget med Anna Andersson". Visningsval som bara finns i det nya kontot flyttas över.
5. Är personen inloggad med det nya kontot loggas hen ut direkt (kontot är inaktivt) och kommer in i det gamla vid nästa inloggning.
6. Det loggas: "Anna Andersson (SSO) kopplades ihop med kontot anna".

Admin kan också ta bort en SSO-koppling (**Koppla bort SSO**) om fel konton kopplades. Kontot kan då bara logga in med lösenord tills det kopplas igen.

Det går inte att koppla ihop två konton som båda redan har SSO, eller ett konto med sig självt. Admin kan inte koppla bort SSO från sitt eget konto om det inte har ett lösenord, så att man inte låser ute sig.
- Kopplingen till en resurs (personsidan) görs för hand som i dag. Resurser har ingen e-post, så appen gissar inte.
- Lösenordet ligger kvar och fungerar tills admin stänger av lösenordsinloggning (fas 2).
- Admin › Användare visar för varje konto: **SSO**, **Lösenord** eller **Båda**, och senaste inloggning.

## Grupper och roller

Grupperna kopplas till roller med inställningar (se Konfiguration). Exempel:

| Grupp hos IdP:n | Roll i appen |
|---|---|
| `resurs-admin` | Admin |
| `resurs-planerare` | Planerare |
| `resurs-team` | Teammedlem |
| `resurs-lasare` | Läsare |
| `resurs-utbildning` | tilläggsrollen Utbildningssamordnare |

Regler:

- **Grupperna ger rollen när kontot skapas** (beslut 2026-12-15). Är man med i flera grupper gäller den högsta (Admin > Planerare > Teammedlem > Läsare). Sedan ändrar admin rollen i appen som i dag, och grupperna läses inte om vid senare inloggningar.
- Befintliga konton som kopplas till SSO behåller sin roll. Grupperna används bara för nya konton.
- Tilläggsrollen Utbildningssamordnare: är `Oidc__Groups__Utbildningssamordnare` satt ges den när kontot skapas. Sedan för hand i appen som i dag.
- Den som slutar eller byter uppdrag tas bort ur gruppen hos IdP:n **och** inaktiveras eller får ny roll i appen av admin. Inaktivering gäller direkt som i dag.
- Admin › Användare visar gruppen som gav rollen ("Rollen från gruppen resurs-planerare när kontot skapades"), så att man kan se varifrån den kom.
- När ett konto skapas via SSO loggas det: "Anna Andersson skapades via SSO som Planerare (grupp resurs-planerare)".
- Grupperna jämförs på exakt namn, utan skillnad på stora och små bokstäver.

## Konfiguration

Vanliga inställningar läggs under `environment:` i `compose.yaml` (de är inte hemliga):

| Variabel | Exempel | Beskrivning |
|---|---|---|
| `Oidc__Authority` | `https://gottsnack.systemutveckling-labb.lansstyrelsen.se/api/oidc` | Adressen före `/.well-known/openid-configuration`. Utan den är SSO avstängt. |
| `Oidc__ClientId` | `resurs-kapacitet` | Client ID. Inte hemligt. |
| `Oidc__ButtonText` | `Logga in med Länsstyrelsen-konto` | Text på knappen. Standard: "Logga in med SSO". |
| `Oidc__Groups__Admin` | `resurs-admin` | Gruppen som ger Admin. |
| `Oidc__Groups__Planerare` | `resurs-planerare` | |
| `Oidc__Groups__Teammedlem` | `resurs-team` | |
| `Oidc__Groups__Lasare` | `resurs-lasare` | Lämna tom för att ge alla som loggar in Läsare. |
| `Oidc__Groups__Utbildningssamordnare` | `resurs-utbildning` | Valfri. |
| `Oidc__SignOutAtProvider` | `true` | Logga ut även hos IdP:n. |

Admin › Inställningar visar SSO-inställningarna läsbart (aldrig hemligheten), så att man kan se vilka grupper som gäller utan att logga in på servern.

## Hemligheten på servern

Client Secret läggs i en **fil på servern** som monteras in i containern som en compose-secret. Den syns då inte i `compose.yaml`, inte i `docker inspect`, inte i miljövariablerna och inte i säkerhetskopian (som bara packar `/data`).

1. På servern, i katalogen med `compose.yaml`. Skriv hemligheten utan radbrytning, så att den inte syns i skalets historik:

   ```bash
   mkdir -p secrets
   chmod 700 secrets
   read -rs -p "Client Secret: " S && printf '%s' "$S" > secrets/Oidc__ClientSecret && unset S
   chmod 600 secrets/Oidc__ClientSecret
   ```

2. I `compose.yaml` (finns färdigt i den nya versionen av filen, utkommenterat):

   ```yaml
   services:
     app:
       secrets:
         - source: oidc_client_secret
           target: Oidc__ClientSecret
   secrets:
     oidc_client_secret:
       file: ./secrets/Oidc__ClientSecret
   ```

3. Appen läser alla filer i `/run/secrets` som inställningar (`AddKeyPerFile`). Filnamnet `Oidc__ClientSecret` blir inställningen `Oidc:ClientSecret`.

Fungerar inte secrets i er version av podman-compose går det att i stället lägga `OIDC_CLIENT_SECRET=...` i filen `.env` (med `chmod 600`) och `Oidc__ClientSecret: ${OIDC_CLIENT_SECRET}` under `environment:`. Det är enklare men syns i `docker inspect`.

Regler:

- Hemligheten skrivs aldrig i Git, i `compose.yaml`, i ett ärende eller i en chatt. `secrets/` och `.env` läggs i `.gitignore` för `deploy/`.
- Appen skriver aldrig ut hemligheten i loggen eller i Admin › Inställningar (där står bara "satt" eller "saknas").
- Läcker den: skapa en ny hos IdP:n, byt filen och kör `docker-compose up -d`.
- Säkerhetskopian av `/data` innehåller inte hemligheten. Spara den i lösenordshanteraren så att servern kan återskapas.

## Lösenordsinloggning

- **Fas 1 (v1.26):** båda sätten fungerar. Admin-kontot med lösenord finns kvar som reservväg om IdP:n ligger nere eller grupperna är fel inställda.
- **Fas 2 (senare, egen release):** inställningen **Tillåt lösenordsinloggning** i Admin › Inställningar: Alla, Bara admin (standard när SSO är på) eller Ingen. Ett lokalt admin-konto ska alltid gå att logga in med, annars kan man låsa ute sig.
- När "Kräv inloggning för att se planeringen" är på och SSO är inställt kan appen skicka besökaren direkt till IdP:n i stället för till inloggningssidan (val i fas 2).

## PR-miljöerna

PR-miljöerna har egna adresser (`PREVIEW_URL_TEMPLATE`) som inte är registrerade hos IdP:n. Där är SSO avstängt och man loggar in med lösenord som i dag. Vill man prova SSO i en PR-miljö registreras dess omdirigerings-URI hos IdP:n och hemligheten läggs som environment-secret i GitHub, men det ingår inte i planen.

## Bygget (v1.26)

1. **Kontroll från servern:** `curl -s <discovery-URL>` och kontrollera punkterna under Leverantören. Registrera appen hos IdP:n med omdirigerings-URI:n `https://<appens adress>/signin-oidc` och utloggnings-URI:n `https://<appens adress>/signout-callback-oidc`.
2. **Backend**
   - Paketet `Microsoft.AspNetCore.Authentication.OpenIdConnect`. OIDC-schemat läggs till bara när `Oidc:Authority` är satt. Kakan `rk_auth` är fortfarande det som loggar in.
   - `builder.Configuration.AddKeyPerFile("/run/secrets", optional: true)` (paketet `Microsoft.Extensions.Configuration.KeyPerFile`).
   - `Services/Sso.cs`: hitta eller koppla kontot, rollen från grupperna (`RoleFromGroups`), loggraderna. Anropas från `OnTokenValidated`.
   - `GET /api/auth/sso` (starta inloggningen, med en säker `returnUrl` inom appen) och `GET /api/auth/config` (om SSO är på och knappens text, för inloggningssidan).
   - Logga ut: även hos IdP:n om `end_session_endpoint` finns och inställningen är på.
   - Migrering `SsoKonton`: `Users.ExternalSubject` (unik, null tillåtet) och `Users.Email`.
   - Admin › Användare: SSO/Lösenord/Båda, koppla ihop med SSO-konto och koppla bort SSO (`POST /api/users/{id}/sso-link`, `DELETE /api/users/{id}/sso-link`), gruppen som gav rollen.
3. **Frontend**
   - `LoginView.vue`: knappen överst när SSO är på, lösenordet under "Logga in med lösenord" (`Expander.vue`). Felet "ingen behörighet" visas på sidan.
   - Admin › Användare och Admin › Inställningar enligt ovan. Designtokens, inga hårdkodade färger.
4. **Drift:** `deploy/compose.yaml` får secrets-blocket och `Oidc__`-variablerna utkommenterade. README: nytt avsnitt "Inloggning med SSO" och variablerna i tabellen.
5. **Tester**
   - Enhetstester för `RoleFromGroups` (högsta vinner, ingen grupp, stora och små bokstäver, tilläggsroll) och för kopplingen (sub, e-post verifierad och inte verifierad, inaktivt konto, nytt konto) och för att koppla ihop konton (roll och historik behålls, det nya kontot blir inaktivt, två SSO-konton går inte).
   - Test att appen startar och lösenordsinloggning fungerar utan `Oidc__`-inställningar.
   - Test att hemligheten inte finns i `/api/admin/settings`.
6. **Release notes** v1.26.0: "Logga in med SSO".

## Införandet

1. Ta säkerhetskopia (`docker-compose run --rm backup`).
2. Skapa grupperna hos IdP:n och lägg in personerna.
3. Byt användarnamn på befintliga konton till e-postadressen hos IdP:n (eller låt personerna logga in och koppla ihop konton efteråt).
4. Lägg hemligheten i `secrets/` och inställningarna i `compose.yaml`, uppdatera som vanligt (`pull`, `stop`, `run --rm backup`, `up -d`).
5. Logga in med SSO som admin och kontrollera rollen. Logga in med lösenord som admin och kontrollera att reservvägen fungerar.
6. Gå tillbaka till v1.25 går bra: de nya kolumnerna läses inte, och lösenordsinloggningen fungerar som förut.

## Öppna frågor

1. ~~Vem styr rollen?~~ **Beslutat:** grupperna när kontot skapas, sedan admin i appen.
2. **Gruppernas namn** hos IdP:n. Exemplen ovan är påhittade.
3. **Vad får den som inte är med i någon grupp?** Förslag: ingen åtkomst. Alternativ: Läsare för alla som kan logga in hos IdP:n (lämna `Oidc__Groups__Lasare` tom).
4. **Når servern IdP:n** och nås appen via `https`? Båda krävs.
5. **Logga ut även hos IdP:n?** Förslag: ja, om IdP:n stöder det.
