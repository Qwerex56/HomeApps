<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import Select from 'primevue/select'
import { eventsApi, type BusEvent } from '@/features/events/api'
import type { AutomationCatalog, AutomationGraph, ManualInputParam, RunResult } from '../api'
import { parseValue } from '../flow'
import { catalogTrigger, triggerOf } from '../graph'

// automations 2.35: what a dry run starts from, and how it went.
const props = defineProps<{ graph: AutomationGraph; catalog: AutomationCatalog; householdId: string | null; result: RunResult | null; busy: boolean }>()
const emit = defineEmits<{ start: [request: { sampleEventId?: string; inputs?: Record<string, unknown> }, data: Record<string, unknown>]; close: [] }>()
const { t, d } = useI18n()

const trigger = computed(() => triggerOf(props.graph))
const params = computed(() =>
  trigger.value?.type === 'trigger_manual'
    ? ((trigger.value.config.inputs as ManualInputParam[] | undefined) ?? []).map((i) => ({ name: i.name, label: i.label || i.name }))
    : trigger.value?.type === 'trigger_event'
      ? (catalogTrigger(props.graph, props.catalog)?.fields ?? [])
          .filter((f) => f.type !== 'object' && f.type !== 'array')
          .map((f) => ({ name: f.name, label: f.title }))
      : [],
)
const values = reactive<Record<string, string>>({})
const events = ref<BusEvent[]>([])
const eventId = ref<string | null>(null)
const options = computed(() => events.value.map((e) => ({ value: e.id!, label: `${d(new Date(e.occurredAt), 'long')} · ${e.summary}` })))
const skipped = computed(() => props.result?.steps.filter((s) => s.status === 'SkippedDryRun').length ?? 0)
const severity = { Succeeded: 'success', PartialFailure: 'warn', Skipped: 'info', Failed: 'error', Rejected: 'error' } as const

onMounted(async () => {
  const node = trigger.value
  if (node?.type !== 'trigger_event') return
  try {
    const listed = await eventsApi.list({
      scope: props.householdId ? 'household' : 'account',
      householdId: props.householdId ?? undefined,
      limit: 200,
    })
    events.value = listed
      .filter((e) => e.id && e.source === node.config.source && e.type === node.config.eventType)
      .reverse()
    eventId.value = events.value[0]?.id ?? null
  } catch {
    // Without history the trial runs on sample data.
    events.value = []
  }
})

function start() {
  const chosen = events.value.find((e) => e.id === eventId.value)
  if (chosen) {
    emit('start', { sampleEventId: chosen.id }, chosen.data ?? {})
    return
  }
  const inputs = Object.fromEntries(Object.entries(values).filter(([, v]) => v !== '').map(([name, v]) => [name, parseValue(v)]))
  // A text parameter stays text even when it looks like a number.
  for (const input of (trigger.value?.config.inputs as ManualInputParam[] | undefined) ?? []) {
    if (inputs[input.name] !== undefined && (input.type === 'text' || input.type === 'choice')) inputs[input.name] = values[input.name]!
  }
  emit('start', { inputs }, inputs)
}
</script>

<template>
  <div class="flex flex-col gap-2 rounded-md border border-surface-300 p-3 dark:border-surface-600" data-test="dry-run">
    <div class="flex flex-wrap items-end gap-2">
      <Select
        v-if="options.length"
        v-model="eventId"
        :options="options"
        option-label="label"
        option-value="value"
        show-clear
        :placeholder="t('automations.dryRun.sampleData')"
        :aria-label="t('automations.dryRun.event')"
        class="min-w-0 flex-1"
      />
      <template v-if="!eventId">
        <label v-for="param in params" :key="param.name" class="flex flex-col text-sm">
          <span>{{ param.label }}</span>
          <InputText v-model="values[param.name]" size="small" />
        </label>
      </template>
      <Button :label="t('automations.dryRun.start')" icon="pi pi-play" size="small" :loading="busy" data-test="dry-run-start" @click="start" />
      <Button :label="t('automations.dryRun.close')" size="small" text severity="secondary" @click="emit('close')" />
    </div>
    <Message v-if="result" :severity="severity[result.status]" :closable="false">
      {{ t('automations.dryRun.result', { status: t(`automations.run.${result.status}`), skipped }) }}<template v-if="result.error">: {{ result.error }}</template>
      <template v-for="(value, name) in result.outputs" :key="name"> · {{ name }}: {{ typeof value === 'object' ? JSON.stringify(value) : value }}</template>
    </Message>
  </div>
</template>
