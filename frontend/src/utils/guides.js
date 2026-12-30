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
    text: 'Chef för personerna där kontot är satt som chef på personsidan. Skapar samtalsperioder, håller medarbetarsamtal, skriver info till sina medarbetare överst på Översikt, lägger in frånvaro åt dem och väljer vad som kräver chefens godkännande, leder ledningsgruppen, startar checklistan när någon av dem slutar och ser säkerhetslarm om dem.',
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
    slug: 'start',
    tab: 'Börja här',
    title: 'Börja här',
    icon: 'sparkles',
    intro:
      'PULS samlar planeringen, uppdragen, teamen, kompetenserna och medarbetarsamtalen på ett ställe. Börja med de här stegen. Flikarna efter visar mer om varje del.',
    steps: [
      {
        title: 'Översikt är din startsida',
        who: ['alla'],
        text: 'Översikt visar läget: vem som är borta i dag, veckans kalender, beläggningen per team och sådant du behöver göra. Info från chefen och säkerhetslarm står alltid överst.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Ny här? Bocka av dina uppgifter',
        who: ['sjalv'],
        text: 'Den första tiden visas Dina uppgifter på Översikt. Bocka av det du har gjort. Uppgifter med streckad ruta bockas av automatiskt.',
      },
      {
        title: 'Hitta rätt',
        who: ['alla'],
        text: 'Menyn till vänster är grupperad i Planering, Organisation, Kompetens och Övrigt. Sök högst upp, eller Ctrl+K, hittar personer, team, uppdrag, applikationer, tidkoder och kompetenser. Året väljer du med pilarna bredvid PULS.',
      },
      {
        title: 'Håll din egen sida aktuell',
        who: ['sjalv'],
        text: 'Välj Min sida i menyn under ditt namn och sedan Redigera. Skriv Om mig, välj kompetenser och upp till tre fokusområden. Det hjälper planerarna att hitta rätt person till rätt uppdrag.',
      },
      {
        title: 'Säg till när du är ledig eller borta',
        who: ['sjalv'],
        text: 'Semester och annan frånvaro planerar du under Frånvaro. Är du sjuk eller hemma med barn i dag väljer du Borta i dag på Översikt. Jobbar du från en annan ort lägger du in det i Kalender. Mer under fliken Frånvaro.',
        link: { to: '/franvaro', label: 'Öppna Frånvaro' },
      },
      {
        title: 'Läs infon från din chef',
        who: ['sjalv'],
        text: 'Från din chef står överst på Översikt. Fäll ihop det du har läst med pilen. Ber chefen om en bekräftelse klickar du Jag har läst.',
      },
      {
        title: 'Gör Översikt till din egen',
        who: ['alla'],
        text: 'Välj ditt team i listan bredvid Anpassa, så visar Översikt bara det teamet. Under Anpassa väljer du vilka rutor som syns och i vilken ordning. Valen sparas på ditt konto.',
      },
      {
        title: 'Följ med i vad som händer',
        who: ['alla'],
        text: 'Ändringsloggen visar vem som ändrade vad och när. Nyheter berättar vad som är nytt i appen. Ge förslag högst upp skickar en idé eller ett fel till admin.',
        link: { to: '/andringar', label: 'Öppna Ändringslogg' },
      },
    ],
  },
  {
    slug: 'planering',
    tab: 'Planering',
    title: 'Planering och kapacitet',
    icon: 'table',
    intro:
      'Planeringen ersätter Excel-arket. Varje resurs är en rad som fälls ut till uppdragsrader med timmar per månad. Allt sparas direkt, och ändringar från andra syns utan att du laddar om.',
    steps: [
      {
        title: 'Hitta rätt i planeringen',
        who: ['alla'],
        text: 'Filtrera på team, sök på namn eller visa inaktiva. Fäll ut en resurs för att se dess uppdrag, eller välj Expandera alla.',
        link: { to: '/planering', label: 'Öppna Planering' },
      },
      {
        title: 'Läs beläggningen',
        who: ['alla'],
        text: 'Färgen i varje månad visar beläggningen: Ledigt under 80 %, Bra 80–100 %, Överbelagd 100–110 % och Kraftigt överbelagd över 110 %. Visa växlar mellan timmar, procent och ledig tid.',
      },
      {
        title: 'Så räknas kapaciteten',
        who: ['alla'],
        text: 'En heltidsresurs kan planeras 144 h en vanlig månad: 160 h gånger planeringstaket 90 %. Juli räknas som en fjärdedel, juni, augusti och december lite lägre. Med arbetsdagar påslaget följer timmarna månadens arbetsdagar. Frånvaro, klämdagar och lägre sysselsättning drar av. Allt räknas i hela timmar.',
      },
      {
        title: 'Fördela timmar som i Excel',
        who: ['planerare'],
        text: 'Skriv timmar direkt i cellen. Tab, Enter och piltangenterna flyttar, och du kan klistra in ett block från Excel. Ctrl+Enter kopierar månaden till resten av året, Ctrl+Z ångrar och Ctrl+Y gör om.',
      },
      {
        title: 'Kvar att fördela, fördela och flytta',
        who: ['planerare'],
        text: 'Markera en uppdragsrad så visar panelen estimat, fördelat och kvar. Fördela timmar sprider timmarna efter ledig tid, jämnt eller efter kapacitet. Flytta byter resurs på raden, och Kommentar lägger en notis på den.',
      },
      {
        title: 'Justera kapaciteten för en månad',
        who: ['planerare'],
        text: 'Klicka på månadens kapacitet för en resurs för att sätta tillgänglig tid och orsak, till exempel Annat uppdrag. Där finns också Ändra sysselsättningsgrad…, till exempel 75 % under en period. Frånvaro som läggs in under Frånvaro dras av automatiskt.',
      },
      {
        title: 'Frånvaron i planeringen',
        text: 'Har en person godkänd frånvaro får hen en låst lila rad Frånvaro under sina uppdrag, med timmarna per månad. Den räknas inte in i beläggningen, eftersom kapaciteten redan är nedräknad (Kapacitet efter frånvaro). Klicka på en cell för att se uträkningen. Frånvaron ändras under Frånvaro.',
      },
      {
        title: 'Prioritera backloggen och tilldela',
        who: ['planerare'],
        text: 'I Backlogg drar du korten i prioritetsordning. Dra ett uppdrag till en resurs, eller välj Tilldela. Resurserna sorteras på Bäst matchning, med ledig tid och varför: kompetens, fokusområde och önskemål. Knapparna Inget fördelat, Delvis fördelat, Fördelat och Överfördelat filtrerar listorna.',
        link: { to: '/backlogg', label: 'Öppna Backlogg' },
      },
      {
        title: 'Räcker kapaciteten?',
        who: ['alla'],
        text: 'I Backlogg jämförs det som är kvar att fördela med den lediga tiden per team. Där ser du om nya uppdrag får plats.',
      },
      {
        title: 'Ange kompetensbehov på uppdragen',
        who: ['planerare'],
        text: 'Välj Ändra under Kompetensbehov på uppdragssidan och lägg till kompetenser som Måste eller Bra att ha. Appen föreslår kompetenser från applikationernas teknik, och Förslag på personer visar vem som har dem och har tid.',
        link: { to: '/uppdrag', label: 'Öppna Uppdrag' },
      },
      {
        title: 'Uppdrag, team och utvecklare',
        who: ['alla'],
        text: 'Uppdrag visar estimat, fördelat och kvar per förvaltningsobjekt, med objektets ansvariga team eller resurs. Team har en sida per team. Utvecklare filtreras på kompetens, fokusområde och Vill göra mer av, och sorteras på mest ledig tid.',
        link: { to: '/utvecklare', label: 'Öppna Utvecklare' },
      },
      {
        title: 'Teamledaren formar teamsidan',
        who: ['alla'],
        text: 'Teamledaren, planerare och admin klickar Redigera sidan på teamsidan. Där väljer du vilka rutor som visas och var, och skriver egna rutor som Veckans fokus eller Våra rutiner. Upplägget gäller för alla som öppnar sidan.',
        link: { to: '/team', label: 'Öppna Team' },
      },
    ],
  },
  {
    slug: 'franvaro',
    tab: 'Frånvaro',
    title: 'Frånvaro och kalender',
    icon: 'calendar',
    intro:
      'Frånvaro, Borta i dag och Kalender visar vem som är på plats. Planerad frånvaro drar ner kapaciteten. Annan ort och tjänsteresor gör det inte.',
    steps: [
      {
        title: 'Planera din frånvaro',
        who: ['sjalv', 'planerare'],
        text: 'Välj Planera frånvaro under Frånvaro, typen Semester, Föräldraledig eller Annan frånvaro, och perioden. Dialogen visar dina uppdrag under perioden, så att du kan stämma av med de ansvariga, och vem som godkänner. Kortare frånvaro godkänns direkt.',
        link: { to: '/franvaro', label: 'Öppna Frånvaro' },
      },
      {
        title: 'Borta i dag',
        who: ['sjalv', 'chef', 'planerare'],
        text: 'Är du sjuk, hemma med barn eller borta av annat skäl samma dag väljer du Borta i dag på Översikt eller i menyn under ditt namn. Välj hela dagen eller en halvdag och när du är tillbaka. Skriv aldrig varför. Sjukfrånvaro anmäler du också enligt intranätet. Chefen och teamledaren får en notis.',
        link: { to: '/?borta=1', label: 'Anmäl Borta i dag' },
      },
      {
        title: 'Annan ort, tjänsteresor och händelser',
        who: ['sjalv', 'chef', 'planerare'],
        text: 'Under Kalender lägger du in annan ort, tjänsteresor och händelser för gruppen. Klicka på en dag, eller dra över flera. I veckan avgör raden om det blir Händelse eller Annan ort. Lägg till i Outlook lägger in en händelse i din kalender. Visa frånvaro visar hur många som är borta.',
        link: { to: '/kalender', label: 'Öppna Kalender' },
      },
      {
        title: 'Godkänn frånvaro',
        who: ['chef', 'planerare'],
        text: 'Längre frånvaro godkänner teamledaren först och chefen sedan, under Att hantera på Översikt. Där syns uppdragen som inte är avstämda och hur många i teamet som är på plats. Planera om uppdragen… flyttar timmar till en kollega eller en annan månad.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Frånvaro som chef',
        who: ['chef'],
        text: 'Du kan lägga in frånvaro åt dina medarbetare under Planera frånvaro, och ditt godkännande räknas direkt. Under Mina godkännanderegler väljer du per typ vad som kräver ditt godkännande, till exempel automatiskt upp till ett antal dagar.',
        link: { to: '/franvaro/regler', label: 'Öppna Mina godkännanderegler' },
      },
      {
        title: 'Frånvaroperioder på Översikt',
        who: ['planerare'],
        text: 'Välj Ny period i rutan Frånvaro på Översikt, till exempel Sommarsemester 2027, med datum och team. Före perioden ser du hur många som har planerat, och Påminn de som inte planerat skickar en notis. Under perioden varnar den när för få är på plats.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
    ],
    who: {
      title: 'Vem ser vad?',
      rows: [
        ['Personen, godkännarna, planerare och admin', 'Typen av frånvaro'],
        ['Andra inloggade', 'Bara Ledig och godkänd frånvaro, och vem som är Borta i dag'],
        ['Inte inloggade', 'Varken frånvaro, Borta i dag eller kalendern'],
      ],
    },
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
        text: 'Välj Karta eller Lista och sök på ett område. Anpassa bredvid zoomen visar hela kartans bredd. Klicka på en ruta för att se beskrivning, förväntad nivå, kompetenserna som hör dit och kommande kurser. Linsen Behov och täckning visar var funktionen är sårbar.',
        link: { to: '/kompetensmatris', label: 'Öppna Kompetensmatris' },
      },
      {
        title: 'Fyll i din kompetensplan',
        who: ['sjalv'],
        text: 'Välj Min kompetensplan i menyn under ditt namn när en planperiod är öppen. Ange Nu och Mål 0–5 för varje nyckelkompetens, skriv hur du når dit, fyll i önskemålen och klicka Lämna in. Mina anteckningar ser bara du.',
      },
      {
        title: 'Följ upp under året',
        who: ['sjalv'],
        text: 'Lägg till uppföljningar och ändra status när du kommer vidare. Vad hindrade? hjälper samordnaren att se vad som behövs. Planen går att exportera till Excel.',
      },
      {
        title: 'Gå på kurser',
        who: ['sjalv'],
        text: 'Remsan överst i matrisen visar kommande kurser. Klicka på Jag är intresserad, så ser samordnaren att det finns ett behov. Lägg till i kalender ger en kalenderinbjudan.',
      },
      {
        title: 'Använd önskemålen i planeringen',
        who: ['planerare'],
        text: 'Planerare ser bara önskemålen, inte resten av planen. De syns när du tilldelar ett uppdrag, på teamsidan och i filtret Vill göra mer av under Utvecklare.',
      },
      {
        title: 'Håll planperioderna och stäm av',
        who: ['samordnare'],
        text: 'Under Kompetensplaner skapar du en planperiod med datum, instruktion och urval. Flikarna visar status per person, Att följa upp, Flera vill samma, Sårbarheter, Matris och Hinder. Markera en plan som avstämd efter samtalet.',
        link: { to: '/kompetensplaner', label: 'Öppna Kompetensplaner' },
      },
      {
        title: 'Ändra matrisen och kurserna',
        who: ['samordnare'],
        text: 'I kompetensmatrisen lägger + till ett område, pennan ändrar det och du kan dra områden till en ny plats. Kurser läggs till på ett område. Kod-vyn (F7) visar trädet som text för större ändringar.',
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
        title: 'Starta samtalen',
        who: ['chef'],
        text: 'Skapa en samtalsperiod under Medarbetarsamtal › Samtalsperioder, till exempel Medarbetarsamtal 2027. Mina medarbetare visar alla där du är chef. Klicka Starta, så får medarbetaren menyvalet Medarbetarsamtal.',
        link: { to: '/medarbetarsamtal', label: 'Öppna Medarbetarsamtal' },
      },
      {
        title: 'Förbered dig',
        who: ['sjalv', 'chef'],
        text: 'Underlaget hämtas automatiskt: förra årets uppdrag och beläggning, kompetensplanen och förra årets överenskommelser. Ni svarar var för sig, och medarbetaren kan dölja rader som chefen inte ska se. Ni ser varandras svar när båda har delat.',
      },
      {
        title: 'Ha samtalet och kom överens',
        who: ['sjalv', 'chef'],
        text: 'Svaren står sida vid sida. Skriv gemensamma anteckningar och överenskommelser med ansvarig och datum. Båda klickar Vi är överens. Överenskommelserna syns sedan på personsidan, bara för er två.',
      },
      {
        title: 'Följ upp och exportera',
        who: ['sjalv', 'chef'],
        text: 'Ändra status på överenskommelserna under året. Sammanfattningen går att exportera som mejl, Excel eller utskrift. Måendet följer bara med om du väljer det.',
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
      'Funktionschefen skriver info som visas överst på Översikt för sina medarbetare. Kritisk och viktig info står först, och chefen kan be om en bekräftelse.',
    steps: [
      {
        title: 'Skriv ny info',
        who: ['chef'],
        text: 'Klicka Ny info under Din info till medarbetarna på Översikt. Skriv rubrik och text, med formatering, länkar och bilder.',
        link: { to: '/', label: 'Öppna Översikt' },
      },
      {
        title: 'Välj nivå, period och mottagare',
        who: ['chef'],
        text: 'Nivån är Info, Viktigt eller Kritiskt. Visas från och till styr när infon syns. Välj team om den inte gäller alla dina medarbetare. Visa vilka listar mottagarna och vem som saknar konto.',
      },
      {
        title: 'Be om bekräftelse när det behövs',
        who: ['chef'],
        text: 'Kryssa i Be om bekräftelse, så får medarbetarna knappen Jag har läst. Du ser vilka som har bekräftat. Bara du ser bekräftelserna.',
      },
      {
        title: 'Tidigare info finns kvar',
        who: ['sjalv', 'chef'],
        text: 'När slutdatumet har passerat flyttar infon till Tidigare info, som går att söka i. Inget försvinner om inte chefen tar bort det.',
      },
    ],
  },
  {
    slug: 'ledningsgrupp',
    tab: 'Ledningsgrupp',
    title: 'Ledningsgruppens veckomöte',
    icon: 'list',
    intro:
      'Funktionschefen, teamledarna och arkitekten förbereder och håller veckomötet under Ledningsgrupp. Bara ledningsgruppen ser sidan, inte ens admin kan läsa innehållet.',
    steps: [
      {
        title: 'Skapa ledningsgruppen',
        who: ['chef'],
        text: 'Välj Ledningsgrupp i menyn och Skapa ledningsgruppen. Teamledarna läggs till direkt. Under Inställningar väljer du dag och tid, länk till mötet, sista dag för inskick, påminnelsen och fler medlemmar. Där lämnar du också över gruppen till en annan funktionschef.',
        link: { to: '/ledningsgrupp', label: 'Öppna Ledningsgrupp' },
      },
      {
        title: 'Skicka in en punkt',
        who: ['alla'],
        text: 'Skriv en rubrik under agendan och tryck Enter, när som helst. Fler val tar om det behövs beslut, diskussion eller info, och tid. Ta upp i ledningsgruppen på uppdrag, team, personer och applikationer kopplar punkten. Bara chefen gör punkten till en sak mellan dig och chefen.',
        link: { to: '/ledningsgrupp', label: 'Öppna Ledningsgrupp' },
      },
      {
        title: 'Prioritera agendan',
        who: ['chef'],
        text: 'Dra punkterna i Att prioritera så att det viktigaste står överst. Förslag från appen visar överbelagda team, uppdrag utan timmar, veckor med mycket frånvaro och teknik som slutar få stöd. Lägg till tar upp förslaget, Inte nu döljer det tills läget ändras.',
      },
      {
        title: 'Håll mötet',
        who: ['chef', 'alla'],
        text: 'Starta mötet visar en punkt i taget med uppföljning av åtgärder först. Ny punkt lägger till något sist på agendan. Skriv fria anteckningar, beslut och åtgärder med ansvarig och datum. Punkter som inte hanns med följer med till nästa möte. Avsluta mötet sparar protokollet under Tidigare möten.',
      },
      {
        title: 'Beslut och åtgärder',
        who: ['alla'],
        text: 'Under Beslut söker du bland alla beslut, och under Åtgärder ser du vad som inte är klart. Dina egna åtgärder står också i rutan Från ledningsgruppen på Översikt. Vill chefen berätta ett beslut för teamen blir det en info från chefen.',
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
        title: 'Starta när någon börjar',
        who: ['planerare'],
        text: 'Klicka Någon börjar på Utvecklare eller teamsidan, eller Starta checklista på personsidan. Admin kan också lägga upp en ny person direkt.',
        link: { to: '/utvecklare', label: 'Öppna Utvecklare' },
      },
      {
        title: 'Skapa kontot före första dagen',
        who: ['admin'],
        text: 'Lägg upp kontot under Admin › Användare och koppla det till personen, annars ser den nya inte sina uppgifter. Med SSO ska användarnamnet vara personens e-post.',
        link: { to: '/admin/anvandare', label: 'Öppna Användare' },
      },
      {
        title: 'Hjälp den som börjar',
        text: 'Är du chef, teamledare, planerare eller admin står dina uppgifter under Att hantera på Översikt, från två veckor före. Hela checklistan finns på personsidan, där du också väljer fadder.',
      },
      {
        title: 'Starta när någon slutar',
        who: ['chef', 'admin'],
        text: 'Välj Starta checklista och Slutar på personsidan, och sätt sista dagen. Datumet syns först bara för personen, chefen, planerare och admin, tills du väljer Berätta för teamet. Skriv inget skäl.',
      },
      {
        title: 'Lämna över',
        who: ['planerare'],
        text: 'Att lämna över på personsidan visar det personen ansvarar för. Välj vem som tar över och klicka Lämna över, eller lägg tillbaka timmarna i Att fördela.',
      },
      {
        title: 'Efter sista dagen',
        who: ['chef', 'admin'],
        text: 'Kontot stängs av dagen efter sista dagen. Personen märks Har slutat och finns kvar i årets siffror. Gör personen inaktiv efter årsskiftet.',
      },
    ],
  },
  {
    slug: 'admin',
    tab: 'Admin',
    title: 'Sätt upp appen',
    icon: 'settings',
    intro: 'Det här gör admin en gång, och sedan när något ändras. Mycket av det styr vem som godkänner, får info och håller samtal.',
    steps: [
      {
        title: 'Konton och roller',
        who: ['admin'],
        text: 'Under Admin › Användare lägger du upp konton, väljer grundroll och tilläggsroller som Funktionschef och Utbildningssamordnare, och kopplar kontot till personen. Med SSO får ett nytt konto rollen från gruppen hos leverantören.',
        link: { to: '/admin/anvandare', label: 'Öppna Användare' },
      },
      {
        title: 'Chef och teamledare',
        who: ['admin', 'planerare'],
        text: 'Sätt chef på varje personsida under Fakta › Chef, och teamledare under Redigera teamsidan. Det avgör vem som godkänner frånvaro, får infon från chefen och håller medarbetarsamtal.',
        link: { to: '/team', label: 'Öppna Team' },
      },
      {
        title: 'Ansvarig på objekten',
        who: ['admin'],
        text: 'Under Admin › Objekt & projekt väljer du ett ansvarigt team eller en ansvarig resurs för varje objekt. Den ansvariga syns på objektets uppdrag.',
        link: { to: '/admin/objekt', label: 'Öppna Objekt & projekt' },
      },
      {
        title: 'Standardvärden och arbetsdagar',
        who: ['admin'],
        text: 'Under Admin › Inställningar ändrar du planeringstaket, månadsfaktorerna och färgnivåerna. Visa förslag låter appen räkna in röda dagar varje år, så att månadsfaktorn bara gäller semester. Där lägger du också in årets klämdagar och förkortade dagar.',
        link: { to: '/admin/installningar', label: 'Öppna Inställningar' },
      },
      {
        title: 'Mallar för checklistor',
        who: ['admin'],
        text: 'Under Admin › Checklistor finns mallar för den som börjar och den som slutar. Lägg till det ni gör i andra system. En ändrad mall påverkar bara nya checklistor.',
        link: { to: '/admin/checklistor', label: 'Öppna Checklistor' },
      },
      {
        title: 'Nyckel för medarbetarsamtal',
        who: ['admin'],
        text: 'Medarbetarsamtalen krypteras med en nyckel som läggs på servern. Hur det görs står i README.',
      },
      {
        title: 'Ta säkerhetskopior',
        who: ['admin'],
        text: 'Den som sköter servern tar en kopia med docker-compose run --rm backup, gärna varje natt, och sparar den även utanför servern. JSON-exporten under Import & export är ingen säkerhetskopia.',
        link: { to: '/admin/import', label: 'Öppna Import & export' },
      },
    ],
  },
]

/** Äldre adresser som pekar på en guide med ett nytt namn. */
const ALIASES = { kapacitet: 'planering' }

/** Guiden med adressen, eller den första. */
export const findGuide = (slug) => GUIDES.find((g) => g.slug === (ALIASES[slug] ?? slug)) ?? GUIDES[0]

/** Hur många steg i guiden som gäller kontot. */
export const countFor = (guide, user) => guide.steps.filter((s) => stepApplies(s, user)).length
