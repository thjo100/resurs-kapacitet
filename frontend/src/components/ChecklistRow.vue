<script setup>
// En uppgift i en checklista (v1.39): kryssruta, text, knapp till rätt sida, ansvarig och datum. Används på personsidan, i
// Dina uppgifter och under Att hantera. En kontroll har en streckad ruta och bockas av av appen, aldrig för hand.
import Icon from './Icon.vue'
import { day } from '../utils/checklists.js'
import { todayIso } from '../utils/lifecycle.js'

defineProps({
  task: { type: Object, required: true },
  showWho: { type: Boolean, default: false },
  busy: { type: Boolean, default: false },
})
const emit = defineEmits(['toggle'])
const today = todayIso()
const external = (link) => !link.startsWith('/')
</script>

<template>
  <div class="cl-row" :class="{ done: task.done || task.notNeeded }">
    <span v-if="task.auto || !task.canTick" class="box" :class="{ auto: task.auto && !task.done, on: task.done }" role="img" :aria-label="task.done ? 'Klar' : task.auto ? 'Bockas av automatiskt' : 'Inte klar'">
      <Icon v-if="task.done" name="check" :size="13" />
    </span>
    <input v-else type="checkbox" class="tick" :checked="task.done" :disabled="busy" :aria-label="`${task.title}, klar`" @change="emit('toggle', $event.target.checked)" />
    <div class="txt">
      <span class="ttl">
        {{ task.title }}<slot name="title" />
        <span v-if="task.auto && !task.done && !task.notNeeded" class="badge auto-badge" title="PULS bockar av uppgiften när den är klar">Bockas av automatiskt</span>
        <span v-if="task.notNeeded" class="badge off">Behövs inte</span>
      </span>
      <span v-if="task.description" class="muted small">{{ task.description }}</span>
      <span v-if="task.waiting" class="muted small">Väntar tills en planperiod är öppen.</span>
      <slot name="below" />
    </div>
    <div class="side">
      <template v-if="task.link && task.canTick && !task.done && !task.notNeeded && !task.waiting">
        <a v-if="external(task.link)" class="btn sm" :href="task.link" target="_blank" rel="noopener noreferrer">{{ task.linkText }} <Icon name="external" :size="13" /></a>
        <RouterLink v-else class="btn sm" :to="task.link">{{ task.linkText }}</RouterLink>
      </template>
      <span v-if="showWho" class="who muted small">
        {{ task.assigneeName }}<template v-if="task.assigneeRole"> · {{ task.assigneeRole }}</template>
      </span>
      <span class="due small" :class="task.overdue ? 'danger-text late' : 'muted'">{{ task.overdue ? 'Försenad ' : '' }}{{ day(task.dueOn, today) }}</span>
      <slot name="end" />
    </div>
  </div>
</template>

<style scoped>
.cl-row {
  display: flex;
  align-items: center;
  gap: var(--sp-3);
  padding: var(--sp-2) var(--sp-4);
  min-height: 46px;
  border-top: 1px solid var(--border);
}
.tick {
  width: 18px;
  height: 18px;
  flex: none;
  margin: 0;
  accent-color: var(--success);
  cursor: pointer;
}
.box {
  width: 18px;
  height: 18px;
  flex: none;
  display: grid;
  place-items: center;
  border: 1.5px solid var(--border-strong);
  border-radius: 4px;
}
.box.auto {
  border-style: dashed;
}
.box.on {
  border-color: var(--success);
  color: var(--success);
}
.txt {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.ttl {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 4px var(--sp-2);
}
.done .ttl {
  color: var(--text-muted);
}
.auto-badge {
  background: var(--accent-soft);
  color: var(--accent);
}
.off {
  background: var(--surface-3);
  color: var(--text-muted);
}
.side {
  display: flex;
  align-items: center;
  justify-content: flex-end;
  gap: var(--sp-3);
}
.who {
  width: 190px;
}
.due {
  min-width: 96px;
  text-align: right;
  white-space: nowrap;
}
.late {
  font-weight: 650;
}
@media (max-width: 767px) {
  .cl-row {
    flex-wrap: wrap;
    align-items: flex-start;
    padding: var(--sp-3);
  }
  .txt {
    flex: 1 0 calc(100% - 40px);
  }
  .side {
    width: 100%;
    padding-left: 30px;
    justify-content: flex-start;
    flex-wrap: wrap;
    gap: var(--sp-2) var(--sp-3);
  }
  .who {
    width: auto;
  }
  .due {
    min-width: 0;
    text-align: left;
  }
}
</style>
