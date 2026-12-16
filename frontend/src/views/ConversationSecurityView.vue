<script setup>
// Så skyddas medarbetarsamtalen (v1.28): de sex skyddslagren och larmen, i klartext. Öppen sida utan samtalsdata.
import Icon from '../components/Icon.vue'

const LAYERS = [
  {
    title: 'Bara ni två',
    text: 'Bara medarbetaren och chefen kan öppna samtalet. Alla andra, också admin, får svaret att samtalet inte finns. Försöket ger ett larm.',
  },
  {
    title: 'Låsta deltagare',
    text: 'Kontona låses i samtalet när det startar. Byts chefen på personsidan får den nya chefen åtkomst först när medarbetaren säger ja.',
  },
  {
    title: 'Kontoändringar låser samtalet',
    text: 'Ändrar admin ditt lösenord, din SSO-koppling eller vilken person ditt konto hör till, låses samtalet tills du har bekräftat att det var du som bad om det.',
  },
  {
    title: 'Logg som inte går att ändra i smyg',
    text: 'Varje öppning, ändring och export sparas i samtalets logg. Raderna hänger ihop i en kedja med kontrollsummor, så att en ändrad eller borttagen rad syns direkt.',
  },
  {
    title: 'Krypterat innehåll',
    text: 'Svar, anteckningar, bedömningar och underlag sparas krypterade. Nyckeln finns på servern, utanför databasen. Den som kommer åt en kopia av databasen kan inte läsa samtalen.',
  },
  {
    title: 'Inget i appens ändringslogg',
    text: 'Samtalen syns inte i appens vanliga ändringslogg, sök eller rapporter. Bara i samtalets egen logg, som bara ni två ser.',
  },
]

const ALERTS = [
  'Någon som inte deltar försöker öppna, ändra eller exportera ett samtal.',
  'Admin ändrar en medarbetares konto, och medarbetaren svarar att det inte var hen.',
  'Någon sätter sig själv som chef för en person med ett pågående samtal.',
  'Fem misslyckade inloggningar på samma konto inom 15 minuter.',
  'Någon loggar in med lösenord när kontot är kopplat till SSO.',
  'Samtalets logg eller larmloggen har ändrats utanför appen.',
  'Någon försöker ta bort eller ändra ett larm.',
]
</script>

<template>
  <div class="page narrow">
    <header class="page-head">
      <div>
        <p class="crumbs small"><RouterLink to="/medarbetarsamtal">Medarbetarsamtal</RouterLink></p>
        <h1>Så skyddas medarbetarsamtalen</h1>
        <p class="sub">Ett medarbetarsamtal är mellan dig och din chef. Så här ser appen till att det förblir så.</p>
      </div>
    </header>

    <section class="card">
      <header class="card-head"><Icon name="shield" :size="18" /><h2>Sex skyddslager</h2></header>
      <ol class="layers card-body">
        <li v-for="(l, i) in LAYERS" :key="l.title">
          <span class="nr">{{ i + 1 }}</span>
          <div>
            <strong>{{ l.title }}</strong>
            <p>{{ l.text }}</p>
          </div>
        </li>
      </ol>
    </section>

    <section class="card">
      <header class="card-head"><Icon name="alert" :size="18" /><h2>Larm på Översikt</h2></header>
      <div class="card-body">
        <p>Misstänkta försök att ta sig in i en medarbetares samtal syns direkt överst på Översikt, i rött:</p>
        <ul class="alerts">
          <li v-for="a in ALERTS" :key="a">{{ a }}</li>
        </ul>
        <p>
          <strong>Funktionschefen</strong> ser larmen om sina medarbetare, med namn och vilket samtal det gäller.
          <strong>Admin</strong> ser samma händelser, men inte vilket samtal eller vad det handlar om.
        </p>
        <p>
          <strong>Larmen går inte att ta bort</strong>, inte heller av admin. Kvittera lägger till en rad, och larmet
          flyttar till Tidigare larm. Ett försök att ta bort ett larm blir ett nytt larm till funktionschefen. Din
          webbläsare sparar ett kvitto på senaste larmet, så att ett larm som tas bort direkt i databasen också upptäcks.
        </p>
      </div>
    </section>

    <section class="card">
      <header class="card-head"><Icon name="eye" :size="18" /><h2>Vem ser vad</h2></header>
      <table class="tbl">
        <thead>
          <tr><th /><th>Medarbetaren</th><th>Chefen</th><th>Admin</th></tr>
        </thead>
        <tbody>
          <tr><td>Egna svar och underlag</td><td>Ja</td><td>När båda har delat</td><td>Nej</td></tr>
          <tr><td>Rader som medarbetaren döljer</td><td>Ja</td><td>Nej</td><td>Nej</td></tr>
          <tr><td>Överenskommelser</td><td>Ja, också på personsidan</td><td>Ja, också på personsidan</td><td>Nej</td></tr>
          <tr><td>Mående för funktionen</td><td>–</td><td>Snitt, när minst tre har delat</td><td>Nej</td></tr>
          <tr><td>Antal samtal per period</td><td>–</td><td>Ja</td><td>Ja, för gallringen</td></tr>
          <tr><td>Säkerhetslarm</td><td>–</td><td>Ja, med detaljer</td><td>Ja, utan samtalsdetaljer</td></tr>
        </tbody>
      </table>
    </section>
  </div>
</template>

<style scoped>
.narrow {
  max-width: 860px;
}
.crumbs {
  margin: 0 0 4px;
  color: var(--text-muted);
}
.card {
  margin-bottom: 12px;
}
.card-head {
  gap: 8px;
}
.layers {
  list-style: none;
  margin: 0;
  padding-left: 16px;
  display: grid;
  gap: 14px;
}
.layers li {
  display: grid;
  grid-template-columns: 32px 1fr;
  gap: 10px;
}
.layers p {
  margin: 2px 0 0;
  color: var(--text-muted);
}
.nr {
  display: grid;
  place-items: center;
  width: 28px;
  height: 28px;
  border-radius: 50%;
  background: var(--accent-soft);
  color: var(--accent);
  font-weight: 700;
}
.alerts {
  display: grid;
  gap: 4px;
}
.tbl {
  width: 100%;
  border-collapse: collapse;
  font-size: var(--fs-sm);
}
.tbl th,
.tbl td {
  text-align: left;
  padding: 8px 12px;
  border-top: 1px solid var(--border);
}
.tbl th {
  color: var(--text-muted);
}
@media (max-width: 767px) {
  .tbl {
    display: block;
    overflow-x: auto;
  }
}
</style>
