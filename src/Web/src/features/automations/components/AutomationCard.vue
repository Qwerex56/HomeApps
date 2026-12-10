<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Card from 'primevue/card'
import InputText from 'primevue/inputtext'
import Tag from 'primevue/tag'
import ToggleSwitch from 'primevue/toggleswitch'
import type { Automation, CatalogAction, FlowCondition, FlowTrigger, GraphNode, ScheduleSettings } from '../api'
import { triggersOf } from '../graph'
import { describeAction, flowOf, stateOf, triggerKindOf } from '../flow'
import { useNodeTitle } from '../useNodeTitle'

const props = defineProps<{ automation: Automation; canDecide?: boolean; deciding?: boolean; catalog?: CatalogAction[]; canHistory?: boolean; names?: Record<string, string> }>()
const emit = defineEmits<{ run: []; toggle: [enabled: boolean]; edit: []; history: []; remove: []; decide: [approve: boolean, reason: string | null] }>()
const { t, d } = useI18n()
const { warning } = useNodeTitle()

const state = computed(() => stateOf(props.automation))
const kind = computed(() => triggerKindOf(props.automation))
const icons = { event: 'pi pi-bolt', manual: 'pi pi-play-circle', schedule: 'pi pi-clock' } as const
const waits = computed(() => props.automation.approvalStatus === 'Pending')
const reason = ref('')

function when(node: GraphNode) {
  if (node.type === 'trigger_manual') return t('automations.triggerKind.manual')
  if (node.type === 'trigger_schedule') {
    const schedule = node.config as unknown as ScheduleSettings
    return `${t(`automations.schedule.${schedule.mode}`)} ${schedule.days?.map((day) => t(`automations.days.${day}`)).join(', ') ?? ''} ${schedule.time ?? `${schedule.everyMinutes} min`}`
  }
  const trigger = node.config as unknown as FlowTrigger
  const window = trigger.timeWindow ? ` ${trigger.timeWindow.from}–${trigger.timeWindow.to}` : ''
  return `${trigger.source} · ${trigger.eventType}${trigger.field ? ` (${trigger.field})` : ''}${window}`
}

/** What an admin is asked to approve (2.27): the trigger, the comparisons and every action. */
const flow = computed(() => {
  const { actions, elseActions } = flowOf(props.automation)
  // Every trigger: a scene may have several, and an admin approves all of them.
  const triggers = triggersOf(props.automation.graph)
  const lines = [`${t('automations.when')}: ${triggers.map(when).join(` ${t('automations.op.or')} `)}`]
  if (triggers.some((n) => n.type === 'trigger_manual') && props.automation.allowGuests) lines.push(t('automations.allowGuests'))
  // Every condition of the tree, not only the first.
  for (const node of props.automation.graph.nodes.filter((n) => n.type === 'condition')) {
    const condition = node.config as unknown as FlowCondition
    const rules = condition.rules.map((r) => `${r.field} ${r.cmp} ${String(r.value)}`)
    lines.push(`${t('automations.if')}: ${rules.join(` ${t(`automations.op.${condition.op}`)} `)}`)
  }
  const list = (items: typeof actions) => items.map((a) => describeAction(a, props.catalog ?? [])).join('; ')
  // A scene by the real names of what it runs: a block's label is whatever its author typed.
  const calls = props.automation.graph.nodes
    .filter((n) => n.type === 'automation_call')
    .map((n) => props.names?.[String(n.config.automationId)] ?? '?')
  lines.push(`${t('automations.then')}: ${calls.length ? calls.join('; ') : list(actions)}`)
  if (elseActions.length) lines.push(`${t('automations.else')}: ${list(elseActions)}`)
  return lines
})

function decide(approve: boolean) {
  emit('decide', approve, approve ? null : reason.value.trim() || null)
}
const severity = { active: 'success', off: 'secondary', failed: 'danger', pending: 'warn', rejected: 'danger' } as const
</script>

<template>
  <Card>
    <template #content>
      <div class="flex flex-wrap items-center gap-3">
        <ToggleSwitch
          v-if="automation.canEdit"
          :model-value="automation.enabled"
          :disabled="automation.approvalStatus !== 'Approved'"
          :aria-label="t('automations.enabled')"
          @update:model-value="(value: boolean) => emit('toggle', value)"
        />
        <div class="min-w-0 flex-1">
          <p class="font-semibold break-words">
            <i :class="icons[kind]" class="mr-1" :title="t(`automations.triggerKind.${kind}`)" />{{ automation.name }}
          </p>
          <p class="text-sm text-muted-color">
            <template v-if="automation.lastRunAt">
              {{ t('automations.lastRun', { when: d(new Date(automation.lastRunAt), 'long') }) }}
              <template v-if="automation.lastRunStatus"> · {{ t(`automations.run.${automation.lastRunStatus}`) }}</template>
            </template>
            <template v-else>{{ t('automations.neverRan') }}</template>
          </p>
          <p v-if="automation.approvalReason" class="text-sm">{{ automation.approvalReason }}</p>
          <p v-if="automation.lastError" class="text-sm break-words text-red-600 dark:text-red-400">{{ automation.lastError }}</p>
          <p v-for="w in automation.warnings ?? []" :key="`${w.nodeId}:${w.field}`" class="text-sm break-words" data-test="warning">
            <Tag severity="warn" icon="pi pi-exclamation-triangle" class="mr-1" />{{ warning(w) }}
          </p>
        </div>
        <Tag :value="t(`automations.state.${state}`)" :severity="severity[state]" />
        <Button
          v-if="automation.canRun"
          :label="t('automations.execute')"
          icon="pi pi-play"
          size="small"
          data-test="run"
          :disabled="!automation.enabled || automation.approvalStatus !== 'Approved'"
          @click="emit('run')"
        />
        <Button v-if="canHistory" icon="pi pi-history" text severity="secondary" :aria-label="t('automations.history')" @click="emit('history')" />
        <Button v-if="automation.canEdit" icon="pi pi-pencil" text severity="secondary" :aria-label="t('automations.edit')" @click="emit('edit')" />
        <Button v-if="automation.canEdit" icon="pi pi-trash" text severity="danger" :aria-label="t('automations.delete')" @click="emit('remove')" />
      </div>
      <div v-if="waits && canDecide" class="mt-3 flex flex-col gap-2">
        <ul class="text-sm break-words">
          <li v-for="line in flow" :key="line">{{ line }}</li>
        </ul>
        <div class="flex flex-wrap items-center gap-2">
          <InputText v-model="reason" class="flex-1" maxlength="300" :placeholder="t('automations.reason')" :aria-label="t('automations.reason')" />
          <Button :label="t('automations.approve')" icon="pi pi-check" data-test="approve" :disabled="deciding" @click="decide(true)" />
          <Button :label="t('automations.reject')" icon="pi pi-times" severity="secondary" data-test="reject" :disabled="deciding" @click="decide(false)" />
        </div>
      </div>
    </template>
  </Card>
</template>
