// Kom igång-guiderna (v1.30). Ren data och små hjälpfunktioner, så att texterna kan testas utan gränssnittet.
// Varje steg har en målgrupp (who). Steget märks med målgruppen, och steg som inte gäller den inloggade tonas ned.
import { userHasRole, userIsCoordinator } from './roles.js'

/** Målgrupperna som ett steg kan gälla, med test mot det inloggade kontot. */
export const AUDIENCES = {
  alla: { label: 'Alla', test: () => true },
  sjalv: { label: 'Du själv', hint: 'Kontot är kopplat till en person', test: (u) => !!u?.resourceSlug },
  planerare: { label: 'Planerare', hint: 'Planerare och admin', test: (u) => userHasRole(u, 'Planerare') || userHasRole(u, 'Admin') },
  samordnare: { label: 'Utbildningssamordnare', hint: 'Utbildningssamordnare och admin', test: (u) => userIsCoordinator(u) },
  chef: { label: 'Funktionschef', test: (u) => userHasRole(u, 'Funktionschef') },
  admin: { label: 'Admin', test: (u) => userHasRole(u, 'Admin') },
}

/** Gäller steget det här kontot? Ett steg utan who gäller alla. */
export const stepApplies = (step, user) => (step.who ?? ['alla']).some((k) => AUDIENCES[k]?.test(user))

/** Grundrollerna, med vad de får göra. Samma regler som Services/Roles.cs och rollmatrisen under Admin › Användare. */
export const BASE_ROLES = [
  {
    key: 'Lasare',
    label: 'Läsare',
    text: 'Ser planeringen, uppdragen, teamen, utvecklarna, applikationerna och kompetensmatrisen. Kan söka och exportera till Excel.',
  },
  {
    key: 'Teammedlem',
    label: 'Teammedlem',
    text: 'Som Läsare, och redigerar också sin egen personsida. Den egna kompetensplanen och de egna medarbetarsamtalen hänger på att kontot är kopplat till en person, inte på rollen.',
  },
  {
    key: 'Planerare',
    label: 'Planerare',
    text: 'Fördelar tid i planeringen, prioriterar backloggen, lägger upp uppdrag, anger frånvaro och sysselsättning och redigerar teamsidor. Startar checklistan när någon börjar och lämnar över när någon slutar. Ser personernas önskemål.',
  },
  {
    key: 'Admin',
    label: 'Admin',
    text: 'Allt ovan, plus resurser, team, objekt, användare och roller, mallar för checklistor, inställningar, import, export och säkerhetskopia. Ser aldrig innehållet i medarbetarsamtal.',
  },
]

/** Tilläggsroller läggs ovanpå grundrollen. */
export const EXTRA_ROLE_GUIDE = [
  {
    key: 'Utbildningssamordnare',
    label: 'Utbildningssamordnare',
    text: 'Ändrar kompetensmatrisen och kurserna, skapar planperioder, ser och stämmer av allas kompetensplaner. Ser inte Mina anteckningar.',
  },
  {
    key: 'Funktionschef',
    label: 'Funktionschef',
    text: 'Chef för personerna där kontot är satt som chef på personsidan. Skapar samtalsperioder, håller medarbetarsamtal, skriver info till sina medarbetare överst på Översikt, startar checklistan när någon av dem slutar och ser säkerhetslarm om dem.',
  },
]

/** Det som gäller det inloggade kontot: grundrollen och tilläggsrollerna, i fast ordning. */
export function rolesOf(user) {
  if (!user) return []
  const base = BASE_ROLES.filter((r) => r.key === user.role)
  const extra = EXTRA_ROLE_GUIDE.filter((r) => userHasRole(user, r.key) && r.key !== user.role)
  return [...base, ...extra]
}

export const GUIDES = [
  {
    slug: 'planering',
    tab: 'Planering',
    title: 'Planering och resurser',
    icon: 'table',
    intro:
      'Planeringen ersätter Excel-arket. Varje resurs är en rad som fälls ut till uppdragsrader med timmar per månad. Allt sparas direkt, och ändringar från andra syns utan att du laddar om.',
    steps: [
      {
        title: 'Hitta rätt i planeringen',
        who: ['alla'],
        text: 'Menyn till vänster är grupperad under Planering, Organisation, Kompetens och Övrigt. Välj år med pilarna högst upp. Filtrera på team, sök på namn eller visa inaktiva. Fäll ut en resurs för att se dess uppdrag, eller Expandera alla.',
        link: { to: '/planering', label: 'Öppna Planering' },
      },
      {
        title: 'Läs beläggningen',
        who: ['alla'],
        text: 'Färgen i varje månad visar beläggningen: Ledigt under 80 %, Bra 80–100 %, Överbelagd 100–110 % och Kraftigt överbelagd över 110 %. Visa som växlar mellan timmar, procent och ledig tid. En blå prick betyder att sysselsättningsgraden är en annan den månaden: håll musen över cellen.',
      },
      {
        title: 'Fördela timmar som i Excel',
        who: ['planerare'],
        text: 'Skriv timmar direkt i cellen. Tab, Enter och piltangenterna flyttar, och du kan klistra in ett block från Excel. Ctrl+Enter kopierar månaden till resten av året. Ctrl+Z ångrar och Ctrl+Y gör om. Överst står Sparat när ändringen är sparad.',
      },
      {
        title: 'Kvar att fördela, fördela och flytta',
        who: ['planerare'],
        text: 'Markera en uppdragsrad så visar panelen estimat, fördelat och kvar. Fördela timmar sprider timmarna efter ledig tid, jämnt eller efter kapacitet. Flytta byter resurs på raden, och Kommentar lägger en notis på den.',
      },
      {
        title: 'Prioritera backloggen och tilldela',
        who: ['planerare'],
        text: 'I Backlogg drar du korten i prioritetsordning. Dra ett uppdrag till en resurs, eller välj Tilldela, för att fördela det. Dialogen visar resurserna som en tabell sorterad på Bäst matchning mot kompetensbehoven, med ledig tid i perioden och varför: Jobbat med appen, fokusområde och önskemål från kompetensplanen.',
        link: { to: '/backlogg', label: 'Öppna Backlogg' },
      },
      {
        title: 'Ange kompetensbehov på uppdragen',
        who: ['planerare'],
        text: 'På uppdragssidan väljer du Ändra under Kompetensbehov och lägger till kompetenser ur katalogen som Måste eller Bra att ha. Förslagen kommer från de kopplade applikationernas teknik och uppdragets namn, och + lägger till ett förslag. Förslag på personer visar vem som har behoven, ledig tid i uppdragets period och varför. Ingen har ett Måste? Då står det under kortet, som underlag för kompetensplanerna.',
        link: { to: '/uppdrag', label: 'Öppna Uppdrag' },
      },
      {
        title: 'Uppdrag, team och utvecklare',
        who: ['alla'],
        text: 'Uppdrag visar estimat, fördelat och kvar per förvaltningsobjekt eller som lista. Bredvid objektet står dess ansvariga team eller resurs, som du också kan söka på. På uppdragssidan ser alla kompetensbehoven och Förslag på personer. Föregående och Nästa högst upp på uppdrags- och applikationssidan bläddrar i samma ordning som listan visades, med din sökning, dina filter och din sortering. Team har en sida per team. Utvecklare filtreras på kompetens, fokusområde och Vill göra mer av, och sorteras på mest ledig tid.',
        link: { to: '/utvecklare', label: 'Öppna Utvecklare' },
      },
      {
        title: 'Sätt ansvarig på objekten',
        who: ['admin'],
        text: 'Under Admin › Objekt & projekt väljer du ett ansvarigt team eller en ansvarig resurs för varje förvaltningsobjekt eller projekt, aldrig båda. Den ansvariga syns på varje uppdrag i objektet: överst och under Om uppdraget på uppdragssidan, och i listan Uppdrag.',
        link: { to: '/admin/objekt', label: 'Öppna Objekt & projekt' },
      },
      {
        title: 'Håll din egen sida aktuell',
        who: ['sjalv'],
        text: 'Välj Min sida i menyn under ditt namn och sedan Redigera. Skriv Om mig, välj kompetenser och upp till tre fokusområden, lägg till länkar och välj vad du vill dölja.',
      },
      {
        title: 'Se vem som ändrade vad',
        who: ['alla'],
        text: 'Ändringsloggen visar alla ändringar med vem och när, och går att söka i. De senaste ändringarna står också på Översikt och på sidorna för uppdrag, applikationer och personer. Allt det syns bara för den som är inloggad, och du ser bara ändringar om sådant du har behörighet till.',
        link: { to: '/andringar', label: 'Öppna Ändringslogg' },
      },
      {
        title: 'Ta säkerhetskopior',
        who: ['admin'],
        text: 'Den som sköter servern tar en kopia med docker-compose run --rm backup, gärna varje natt, och sparar kopiorna även utanför servern. Under Admin › Import & export kan du ladda ner hela databasen. JSON-exporten är ingen säkerhetskopia. Hur kopian läses tillbaka står i README.',
        link: { to: '/admin/import', label: 'Öppna Import & export' },
      },
    ],
  },
  {
    slug: 'kapacitet',
    tab: 'Kapacitet',
    title: 'Kapacitet',
    icon: 'dashboard',
    intro:
      'Kapaciteten är den tid en person kan planeras på en månad. Den räknas fram, så du behöver bara ange det som avviker: frånvaro och sysselsättningsgrad.',
    steps: [
      {
        title: 'Så räknas kapaciteten',
        who: ['alla'],
        text: 'Kapacitet = 160 h × sysselsättningsgrad × månadsfaktor × planeringstak (90 %). En heltidsresurs får 144 h en vanlig månad. Juli har månadsfaktorn 0,25 (36 h), juni och augusti 0,9 och december 0,85. Godkänd frånvaro, klämdagar och förkortade arbetsdagar drar av mer. Allt räknas i hela timmar.',
      },
      {
        title: 'Ange frånvaro',
        who: ['planerare'],
        text: 'Fäll ut resursen i planeringen och klicka på månadens kapacitet. Där anger du tillgänglig tid för månaden och orsaken: Semester, Sjukdom, Föräldraledighet, Tjänstledighet, Utbildning eller Annat uppdrag. Orsaken ser bara personen, teamledaren, chefen, planerare och admin. Andra ser timmarna.',
        link: { to: '/planering', label: 'Öppna Planering' },
      },
      {
        title: 'Planera din frånvaro',
        who: ['sjalv', 'planerare'],
        text: 'Under Frånvaro i menyn, eller Planera frånvaro i menyn under ditt namn, väljer du typ och period. Dialogen visar dina uppdrag under perioden: stäm av med de ansvariga och bocka för Avstämt. Upp till 3 arbetsdagar godkänns direkt, längre frånvaro godkänns först av teamledaren och sedan av din chef. Godkänd frånvaro drar ner kapaciteten på Planering. Funktionschefen kan lägga in frånvaro för sina medarbetare, och planerare och admin för alla.',
        link: { to: '/franvaro', label: 'Öppna Frånvaro' },
      },
      {
        title: 'Borta i dag',
        who: ['sjalv', 'chef', 'planerare'],
        text: 'Är du sjuk, hemma med barn eller borta av annat skäl samma dag väljer du Borta i dag på Översikt eller i menyn under ditt namn. Välj hela dagen, förmiddag eller eftermiddag och när du är tillbaka. Skriv aldrig varför: appen sparar ingen orsak. Sjukfrånvaro mejlar du enligt instruktionerna på intranätet, vård av barn räcker det att anmäla här. Alla inloggade ser vem som är borta i rutan Frånvaro i dag, med orange för Borta i dag och lila för planerad frånvaro. Chefen och teamledaren får en notis och kan också anmäla någon som har ringt. Anmälningarna raderas 30 dagar efter att personen kom tillbaka.',
        link: { to: '/?borta=1', label: 'Anmäl Borta i dag' },
      },
      {
        title: 'Kalendern: annan ort, tjänsteresor och händelser',
        who: ['sjalv', 'chef', 'planerare'],
        text: 'Jobbar du från en annan ort eller är på tjänsteresa lägger du in det under Kalender i menyn, eller med Lägg till i rutan Kalender på Översikt. Skriv orten och dagarna, och en kort kommentar om du vill. Det räknas inte som frånvaro och påverkar inte kapaciteten. Chefen, teamledaren, planerare och admin kan lägga in det åt någon annan. Under Händelse för gruppen lägger du in sådant alla ska känna till, till exempel en konferens eller en releasedag, med plats, länk och beskrivning. Alla med rollen Teammedlem eller högre kan lägga till händelser, och den som lade till en händelse kan ändra den. Bara inloggade ser kalendern, och annan ort tas bort 90 dagar efter sista dagen.',
        link: { to: '/kalender', label: 'Öppna Kalender' },
      },
      {
        title: 'Godkänn frånvaro',
        who: ['chef', 'planerare'],
        text: 'Teamledaren godkänner först och chefen sedan, under Att hantera på Översikt. Teamledarens konto hittas via namnet, eller väljs under Redigera teamsidan, och en varning visas om det saknas. Där syns uppdragen som inte är avstämda och hur många i teamet som är på plats. Planera om uppdragen… flyttar timmar till en kollega eller en annan månad.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Frånvaro som chef',
        who: ['chef'],
        text: 'Som funktionschef lägger du in frånvaro åt dina medarbetare under Frånvaro › Planera frånvaro: välj personen överst. Ditt eget godkännande räknas direkt, och teamledaren får alltid veta. Längre än grundregeln godkänner teamledaren också. Under Mina godkännanderegler väljer du per typ vad som kräver ditt godkännande: som grundregeln, automatiskt upp till ett antal dagar eller timmar (0 betyder att du godkänner allt), eller alltid automatiskt med bara en notis. Under Att hantera står vilken regel som gör att du behöver godkänna.',
        link: { to: '/franvaro/regler', label: 'Öppna Mina godkännanderegler' },
      },
      {
        title: 'Frånvaroperioder på Översikt',
        who: ['planerare'],
        text: 'Välj Ny period i rutan Frånvaro på Översikt och ge den ett namn, till exempel Sommarsemester 2027, datum och team. Perioden blir en flik bredvid I dag. Innan den börjar visas den per vecka med hur många som har planerat, och Påminn de som inte planerat skickar en notis. Under perioden visas den dag för dag och varnar när för få är på plats.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Ändra sysselsättningsgrad i perioder',
        who: ['planerare'],
        text: 'Välj Ändra sysselsättningsgrad… i samma dialog, till exempel 75 % under en föräldraledighet. Förhandsvisningen visar kapacitet och planerat per månad innan du sparar. Den ordinarie graden ändras av admin under Admin › Resurser.',
      },
      {
        title: 'Följ läget på Översikt',
        who: ['alla'],
        text: 'Översikt visar nyckeltal, Kapacitet och planerat per månad, Beläggning per team som heatmap, Överbelagda resursmånader och Att hålla koll på. Chef, teamledare, planerare och admin ser också Börjar och slutar, de närmaste 60 dagarna.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Gör Översikt till din egen',
        who: ['alla'],
        text: 'När du är inloggad väljer du team i listan bredvid Anpassa, så visar nyckeltal, diagram, heatmap, Att hålla koll på och backloggen bara det teamet. Är du teamledare visas ditt team från början. Under Anpassa väljer du vilka rutor som syns och flyttar dem upp eller ner. Valen sparas på ditt konto och följer med till andra datorer. Info från chefen, säkerhetslarm och sådant du behöver göra står alltid överst.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Teamledaren formar teamsidan',
        who: ['alla'],
        text: 'Teamledaren, planerare och admin klickar Redigera sidan på teamsidan. Under Sidans upplägg väljer du vad som visas, flyttar rutor upp och ner och mellan huvudspalten och sidospalten. Under Egna rutor skriver du till exempel Veckans fokus eller Våra rutiner. Upplägget gäller för alla som öppnar sidan. Namn, teamledare och adress ändras av planerare och admin.',
        link: { to: '/team', label: 'Öppna Team' },
      },
      {
        title: 'Räcker kapaciteten?',
        who: ['alla'],
        text: 'I Backlogg jämförs det som är kvar att fördela med den lediga tiden per team. Där ser du om nya uppdrag får plats.',
        link: { to: '/backlogg', label: 'Öppna Backlogg' },
      },
      {
        title: 'Ställ in standardvärdena',
        who: ['admin'],
        text: 'Under Admin › Inställningar ändrar du planeringstaket, månadsfaktorerna och gränserna för färgnivåerna. Ändringen gäller hela planeringen direkt.',
        link: { to: '/admin', label: 'Öppna Admin' },
      },
      {
        title: 'Lägg in årets avvikande arbetsdagar',
        who: ['admin'],
        text: 'Under Admin › Inställningar › Avvikande arbetsdagar lägger du in årets klämdagar (alla är lediga) och förkortade arbetsdagar (till exempel 4 av 8 timmar). Föreslå för året fyller i vanliga dagar som du behåller eller tar bort. Dagarna syns under Frånvaro och drar ner kapaciteten på Planering. Har du redan sänkt månadsfaktorn för samma månad räknar appen bara med det lägsta, och månaden markeras gul.',
        link: { to: '/admin/installningar', label: 'Öppna Inställningar' },
      },
    ],
  },
  {
    slug: 'kompetens',
    tab: 'Kompetens',
    title: 'Kompetensmatris och kompetensplaner',
    icon: 'tree',
    intro:
      'Kompetensmatrisen visar vad funktionen behöver kunna. Kompetensplanen är din egen plan för året: var du är nu, vart du vill och hur du kommer dit.',
    steps: [
      {
        title: 'Bläddra i kompetensmatrisen',
        who: ['alla'],
        text: 'Välj Karta eller Lista och sök på ett område. Klicka på en ruta för att se beskrivning, prioritet med förväntad nivå, om det är en nyckelkompetens, vilka kompetenser som hör dit och kommande kurser. Linsen Behov och täckning visar var funktionen är sårbar.',
        link: { to: '/kompetensmatris', label: 'Öppna Kompetensmatris' },
      },
      {
        title: 'Gå på kurser',
        who: ['sjalv'],
        text: 'Remsan överst i matrisen visar kommande kurser. Klicka på Jag är intresserad, så ser samordnaren att det finns ett behov. Lägg till i kalender ger en kalenderinbjudan.',
      },
      {
        title: 'Fyll i din kompetensplan',
        who: ['sjalv'],
        text: 'Välj Min kompetensplan i menyn under ditt namn när en planperiod är öppen. Ange Nu och Mål 0–5 för varje nyckelkompetens. Skriv Hur når jag dit?, ett datum för uppföljning och status där målet är högre. Fyll i önskemålen och klicka Lämna in. Mina anteckningar ser bara du.',
      },
      {
        title: 'Följ upp under året',
        who: ['sjalv'],
        text: 'Lägg till uppföljningar på en förflyttning och ändra status när du kommer vidare. Vad hindrade? hjälper samordnaren att se vad som behövs. Exportera till Excel om du vill ha planen i en fil.',
      },
      {
        title: 'Använd önskemålen i planeringen',
        who: ['planerare'],
        text: 'Planerare ser önskemålen, men inte resten av planen. De visas som Vill mer och Vill inte under Varför när du tilldelar ett uppdrag och i Förslag på personer, i kortet Teamets önskemål på teamsidan och i filtret Vill göra mer av under Utvecklare. Nivåerna Nu och Mål används aldrig i matchningen.',
      },
      {
        title: 'Håll planperioderna och stäm av',
        who: ['samordnare'],
        text: 'Under Kompetensplaner skapar du en planperiod med datum, instruktion och urval. Flikarna visar status per person, Att följa upp, Flera vill samma, Sårbarheter, Matris och Hinder. Öppna en plan och markera den som avstämd efter samtalet.',
        link: { to: '/kompetensplaner', label: 'Öppna Kompetensplaner' },
      },
      {
        title: 'Ändra matrisen och kurserna',
        who: ['samordnare'],
        text: 'I kompetensmatrisen lägger + till ett område, pennan ändrar det och du kan dra områden till en ny plats. Kod-vyn (F7) visar trädet som text för större ändringar. Kurser läggs till på ett område. Egna rader i en plan kan flyttas in i trädet.',
      },
    ],
    who: {
      title: 'Vem ser kompetensplanen?',
      rows: [
        ['Du själv', 'Hela planen och Mina anteckningar'],
        ['Utbildningssamordnare och admin', 'Hela planen, inte Mina anteckningar'],
        ['Planerare', 'Bara önskemålen'],
        ['Andra', 'Ingenting'],
      ],
    },
  },
  {
    slug: 'medarbetarsamtal',
    tab: 'Medarbetarsamtal',
    title: 'Medarbetarsamtal',
    icon: 'message',
    intro:
      'Medarbetarsamtalet är mellan dig och din chef. Ni förbereder er var för sig, och underlaget hämtas från appen. Ingen annan ser samtalet, inte heller admin.',
    steps: [
      {
        title: 'Förbered appen',
        who: ['admin'],
        text: 'Servern behöver krypteringsnyckeln (se README). Ge cheferna tilläggsrollen Funktionschef under Admin › Användare. Planerare och admin sätter sedan chef på varje personsida under Fakta › Chef.',
        link: { to: '/admin/anvandare', label: 'Öppna Användare' },
      },
      {
        title: 'Skapa en samtalsperiod',
        who: ['chef'],
        text: 'Under Medarbetarsamtal › Samtalsperioder skapar du till exempel Medarbetarsamtal 2027, med datum och år som samtalet gäller.',
        link: { to: '/medarbetarsamtal', label: 'Öppna Medarbetarsamtal' },
      },
      {
        title: 'Starta samtalen',
        who: ['chef'],
        text: 'Mina medarbetare visar alla där du är chef, med status, beläggning och signaler. Klicka Starta för att öppna ett samtal. Då får medarbetaren menyvalet Medarbetarsamtal.',
      },
      {
        title: 'Förbered dig',
        who: ['sjalv'],
        text: 'Underlaget hämtas automatiskt: förra årets uppdrag med timmar, beläggningen per månad, kompetensplanen, önskemålen och förra årets överenskommelser. Bedöm varje uppdrag med Hur gick det? 1–5, svara på frågorna och dölj rader som chefen inte ska se. Dela när du är klar.',
      },
      {
        title: 'Chefen förbereder sig',
        who: ['chef'],
        text: 'Skriv din egen bild var för dig. Checklistan för chefen har bisysslor och säkerhetssamtal. Ni ser varandras svar när båda har delat.',
      },
      {
        title: 'Ha samtalet och kom överens',
        who: ['sjalv', 'chef'],
        text: 'Svaren står sida vid sida. Skriv gemensamma anteckningar och överenskommelser med ansvarig, datum och status. Båda klickar Vi är överens. Överenskommelserna syns sedan på personsidan, bara för er två.',
      },
      {
        title: 'Följ upp och exportera',
        who: ['sjalv', 'chef'],
        text: 'Ändra status på överenskommelserna under året. Exportera sammanfattningen som mejl, Excel eller utskrift. Måendet följer bara med om du väljer det.',
      },
      {
        title: 'Lita på skyddet',
        who: ['alla'],
        text: 'Innehållet är krypterat och syns aldrig i ändringsloggen. Försök att öppna någon annans samtal ger ett säkerhetslarm på Översikt, och larmen går inte att ta bort.',
        link: { to: '/medarbetarsamtal/sa-skyddas', label: 'Så skyddas samtalen' },
      },
    ],
  },
  {
    slug: 'info',
    tab: 'Info från chefen',
    title: 'Info från chefen',
    icon: 'info',
    intro:
      'Funktionschefen kan skriva info som visas överst på Översikt för sina medarbetare, med formatering, länkar och bilder. Info som är kritisk eller viktig står först, och chefen kan be om en bekräftelse.',
    steps: [
      {
        title: 'Förbered appen',
        who: ['admin', 'planerare'],
        text: 'Ge chefen tilläggsrollen Funktionschef under Admin › Användare, och sätt chef på varje personsida under Fakta › Chef. Har två konton samma namn visar listan användarnamnet, så att du väljer chefskontot. Det är den kopplingen som avgör vem som får infon. Medarbetaren behöver ett konto som är kopplat till sin person.',
        link: { to: '/admin/anvandare', label: 'Öppna Användare' },
      },
      {
        title: 'Skriv ny info',
        who: ['chef'],
        text: 'Under Din info till medarbetarna på Översikt klickar du Ny info. Skriv rubrik och text, med fet, kursiv, rubrik, listor, länkar och bilder. Bilder går att ladda upp med Bild eller klistra in.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Välj nivå, period och mottagare',
        who: ['chef'],
        text: 'Nivån är Info, Viktigt eller Kritiskt. Kritiskt står överst med röd kant, sedan Viktigt och sist Info. Visas från och till styr när infon syns, och info med ett framtida datum är Schemalagd och syns bara för dig tills dagen kommer. Välj team om infon inte gäller alla dina medarbetare. Visa vilka listar mottagarna, och vilka som saknar konto och därför inte ser infon.',
      },
      {
        title: 'Be om bekräftelse när det behövs',
        who: ['chef'],
        text: 'Kryssa i Be om bekräftelse, så får medarbetarna knappen Jag har läst. Du ser hur många som bekräftat och vilka som inte gjort det än, med Ledig bredvid den som är ledig. Bara du ser bekräftelserna.',
      },
      {
        title: 'Läs infon från din chef',
        who: ['sjalv'],
        text: 'Från din chef står överst på Översikt. Fäll ihop det du läst med pilen. Ber chefen om en bekräftelse klickar du Jag har läst.',
      },
      {
        title: 'Tidigare info finns kvar',
        who: ['sjalv', 'chef'],
        text: 'När slutdatumet passerat flyttar infon till Tidigare info, som är hopfälld och går att söka i. Inget försvinner om inte chefen tar bort det.',
      },
    ],
  },
  {
    slug: 'checklistor',
    tab: 'Börjar och slutar',
    title: 'När någon börjar eller slutar',
    icon: 'check',
    intro:
      'En checklista ser till att inget glöms bort när någon börjar eller slutar. Varje uppgift har en ansvarig och ett datum, och det PULS själv kan se är klart bockas av automatiskt.',
    steps: [
      {
        title: 'Se över mallarna',
        who: ['admin'],
        text: 'Under Admin › Checklistor finns färdiga mallar för intern, konsult och praktikant, och en för den som slutar. Lägg till det ni gör i andra system som egna uppgifter. Dag räknas från första eller sista dagen, så −14 är två veckor före. En ändrad mall påverkar bara nya checklistor.',
        link: { to: '/admin/checklistor', label: 'Öppna Checklistor' },
      },
      {
        title: 'Starta när någon börjar',
        who: ['planerare'],
        text: 'Klicka Någon börjar på Utvecklare eller teamsidan, eller Starta checklista på personsidan. Välj en person som finns. Fält med lås är redan angivna och skrivs inte över. Admin kan också lägga upp en ny person direkt.',
        link: { to: '/utvecklare', label: 'Öppna Utvecklare' },
      },
      {
        title: 'Skapa kontot före första dagen',
        who: ['admin'],
        text: 'Lägg upp kontot under Admin › Användare och koppla det till personen. Loggar ni in med SSO ska användarnamnet vara personens e-post, så hittar första inloggningen rätt konto. Utan kopplingen ser den nya inte sina uppgifter.',
        link: { to: '/admin/anvandare', label: 'Öppna Användare' },
      },
      {
        title: 'Bocka av dina uppgifter',
        who: ['sjalv'],
        text: 'När du börjar eller slutar visas Dina uppgifter på Översikt. Bocka av det du gjort. Uppgifter med streckad ruta bockas av automatiskt, och knappen tar dig till rätt sida. Under Visa klara går det att ångra.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Hjälp den som börjar',
        text: 'Är du chef, teamledare, planerare eller admin ligger dina uppgifter i checklistorna under Att hantera på Översikt, från två veckor före datumet. Hela checklistan finns på personsidan. Där väljer du fadder, lägger till egna uppgifter och markerar det som inte behövs.',
      },
      {
        title: 'Starta när någon slutar',
        who: ['chef', 'admin'],
        text: 'Välj Starta checklista och Slutar på personsidan, och sätt sista dagen. Datumet syns först bara för personen, chefen, planerare och admin. När du väljer Berätta för teamet ser alla det och kapaciteten räknas ner. Skriv inget skäl till att någon slutar.',
      },
      {
        title: 'Lämna över',
        who: ['planerare'],
        text: 'Att lämna över på personsidan visar det personen ansvarar för. Välj vem som tar över och klicka Lämna över. Timmar går också att lägga tillbaka i Att fördela. Raderna försvinner när de är lösta.',
      },
      {
        title: 'Efter sista dagen',
        who: ['chef', 'admin'],
        text: 'Kontot i PULS stängs av dagen efter sista dagen. Personen märks Har slutat och är kvar i årets siffror. Gör personen inaktiv efter årsskiftet.',
      },
    ],
  },
]

/** Guiden med adressen, eller den första. */
export const findGuide = (slug) => GUIDES.find((g) => g.slug === slug) ?? GUIDES[0]

/** Hur många steg i guiden som gäller kontot. */
export const countFor = (guide, user) => guide.steps.filter((s) => stepApplies(s, user)).length
