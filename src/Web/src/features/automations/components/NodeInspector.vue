<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import Select from 'primevue/select'
import type {
  AutomationCatalog,
  AutomationGraph,
  AutomationWarning,
  CallSettings,
  Edge,
  FlowAction,
  FlowCondition,
  FlowRule,
  FlowTrigger,
  GraphNode,
  JarvisSettings,
  ManualInputParam,
  RunStep,
  ScheduleSettings,
} from '../api'
import { actionOf, COMPARISONS, configOf, ruleValue } from '../flow'
import { catalogTrigger, isTrigger, rootOf, triggersOf, typedRules } from '../graph'
import { useNodeTitle } from '../useNodeTitle'
import ActionEditor from './ActionEditor.vue'
import DataTreePicker from './DataTreePicker.vue'
import JarvisFields from './JarvisFields.vue'
import ManualTriggerFields from './ManualTriggerFields.vue'
import SceneCallFields from './SceneCallFields.vue'
import ScheduleFields from './ScheduleFields.vue'

// The settings of one block, with the data it may use below.
const props = defineProps<{
  graph: AutomationGraph
  node: GraphNode
  catalog: AutomationCatalog
  people: { userId: string; name: string }[]
  me: string
  householdId: string | null
  isAdmin?: boolean
  adminOnlyRun: boolean
  allowGuests: boolean
  warnings?: AutomationWarning[]
  errors?: string[]
  steps?: RunStep[] | null
  sample?: Record<string, unknown> | null
}>()
const emit = defineEmits<{
  update: [node: GraphNode]
  remove: []
  sampled: []
  'update:adminOnlyRun': [value: boolean]
  'update:allowGuests': [value: boolean]
}>()
const { t } = useI18n()
const { warning } = useNodeTitle()
// A scene's trigger may go while another is left.
const removable = computed(() => isTrigger(props.node) && triggersOf(props.graph).length > 1)

const config = computed(() => props.node.config as Record<string, unknown>)
const root = computed(() => rootOf(props.graph, props.node.id))
const manual = computed(() => root.value?.type === 'trigger_manual')
const set = (patch: Record<string, unknown>) => emit('update', { ...props.node, config: { ...config.value, ...patch } })

const key = (trigger: { source?: unknown; eventType?: unknown; deviceId?: unknown }) =>
  `${trigger.source}|${trigger.eventType}|${trigger.deviceId ?? ''}`
const triggers = computed(() => props.catalog.triggers.map((c) => ({ value: key(c), label: `${c.sourceName} → ${c.title}` })))
const event = computed(() => config.value as unknown as FlowTrigger)
const fields = computed(() => {
  const trigger = root.value
  if (trigger?.type === 'trigger_manual') {
    return ((trigger.config.inputs as ManualInputParam[] | undefined) ?? []).filter((i) => i.name).map((i) => ({ value: i.name, label: i.label || i.name }))
  }
  return (catalogTrigger(props.graph, props.catalog, trigger)?.fields ?? []).map((f) => ({ value: f.name, label: f.title }))
})

function pickTrigger(value: string) {
  const found = props.catalog.triggers.find((c) => key(c) === value)
  if (found) set({ source: found.source, eventType: found.eventType, deviceId: found.deviceId, field: null, edge: null })
}

function setWindow(patch: { from?: string; to?: string }) {
  const window = { from: '', to: '', ...event.value.timeWindow, ...patch }
  set({ timeWindow: window.from || window.to ? window : null })
}

function setSchedule(schedule: ScheduleSettings) {
  emit('update', { ...props.node, config: { scope: config.value.scope, ...schedule } })
}

const condition = computed(() => config.value as unknown as FlowCondition)
const setRule = (index: number, patch: Partial<FlowRule>) =>
  set({
    rules: condition.value.rules.map((rule, i) => {
      if (i !== index) return rule
      const next = { ...rule, ...patch }
      // A typed value stays as written until the field is left (or the flow is saved).
      return patch.cmp ? { ...next, value: ruleValue(next.cmp, String(next.value)) } : next
    }),
  })

const edges = computed(() => (['any', 'changed', 'roseTo', 'fellTo'] as const).map((value) => ({ value, label: t(`automations.edge.${value}`) })))
const comparisons = computed(() => COMPARISONS.map((value) => ({ value, label: t(`automations.compare.${value}`) })))
const operators = computed(() => (['and', 'or'] as const).map((value) => ({ value, label: t(`automations.op.${value}`) })))

function setAction(action: FlowAction) {
  emit('update', { ...props.node, type: action.kind, config: configOf(action) })
}

// 2.21: a picked value goes where the cursor last was.
const focused = ref<HTMLInputElement | HTMLTextAreaElement | null>(null)

function remember(event: FocusEvent) {
  const target = event.target
  if (target instanceof HTMLTextAreaElement || (target instanceof HTMLInputElement && ['text', 'url', ''].includes(target.type))) {
    focused.value = target
  }
}

function insert(expression: string) {
  const input = focused.value
  if (!input?.isConnected) return
  input.setRangeText(expression, input.selectionStart ?? input.value.length, input.selectionEnd ?? input.value.length, 'end')
  input.dispatchEvent(new Event('input', { bubbles: true }))
  input.dispatchEvent(new Event('change', { bubbles: true }))
}
</script>

<template>
  <div class="flex flex-col gap-3" data-test="inspector">
    <Message v-for="message in errors" :key="message" severity="error" :closable="false">{{ message }}</Message>
    <Message v-for="w in warnings" :key="w.field" severity="warn" :closable="false">
      {{ warning(w) }}
    </Message>
    <div class="flex flex-col gap-2" @focusin="remember">
      <InputText
        :model-value="node.label ?? ''"
        maxlength="60"
        :placeholder="t(`automations.node.${node.type}`)"
        :aria-label="t('automations.blockName')"
        @update:model-value="(label) => emit('update', { ...node, label: label || null })"
      />

      <template v-if="node.type === 'trigger_event'">
        <Select
          :model-value="event.eventType ? key(event) : ''"
          :options="triggers"
          option-label="label"
          option-value="value"
          filter
          :placeholder="t('automations.trigger')"
          @update:model-value="pickTrigger"
        />
        <Select
          v-if="fields.length || event.field"
          :model-value="event.field"
          :options="fields"
          option-label="label"
          option-value="value"
          show-clear
          :placeholder="t('automations.field')"
          @update:model-value="(field: string | null) => set({ field: field || null, edge: field ? (event.edge ?? 'any') : null })"
        />
        <Select
          v-if="event.field"
          :model-value="event.edge ?? 'any'"
          :options="edges"
          option-label="label"
          option-value="value"
          :aria-label="t('automations.edgeLabel')"
          @update:model-value="(edge: Edge) => set({ edge })"
        />
        <div class="flex flex-wrap items-center gap-2 text-sm">
          <span>{{ t('automations.hours') }}</span>
          <InputText type="time" :model-value="event.timeWindow?.from ?? ''" :aria-label="t('automations.from')" @update:model-value="(from) => setWindow({ from: from ?? '' })" />
          <InputText type="time" :model-value="event.timeWindow?.to ?? ''" :aria-label="t('automations.to')" @update:model-value="(to) => setWindow({ to: to ?? '' })" />
        </div>
      </template>

      <ScheduleFields
        v-else-if="node.type === 'trigger_schedule'"
        :model-value="config as unknown as ScheduleSettings"
        @update:model-value="setSchedule"
      />

      <template v-else-if="node.type === 'trigger_manual'">
        <ManualTriggerFields :model-value="(config.inputs as ManualInputParam[] | undefined) ?? []" @update:model-value="(inputs: ManualInputParam[]) => set({ inputs })" />
        <template v-if="householdId && isAdmin">
          <label class="flex items-center gap-2 text-sm">
            <Checkbox :model-value="adminOnlyRun" binary @update:model-value="(v: boolean) => emit('update:adminOnlyRun', v)" />{{ t('automations.adminOnlyRun') }}
          </label>
          <label class="flex items-center gap-2 text-sm">
            <Checkbox :model-value="allowGuests" binary @update:model-value="(v: boolean) => emit('update:allowGuests', v)" />{{ t('automations.allowGuests') }}
          </label>
        </template>
      </template>

      <template v-else-if="node.type === 'condition'">
        <Select
          v-if="condition.rules.length > 1"
          :model-value="condition.op"
          :options="operators"
          option-label="label"
          option-value="value"
          :aria-label="t('automations.join')"
          @update:model-value="(op: 'and' | 'or') => set({ op })"
        />
        <div v-for="(rule, index) in condition.rules" :key="index" class="flex flex-wrap gap-2">
          <Select
            v-if="fields.length"
            :model-value="rule.field"
            editable
            :options="fields"
            option-label="label"
            option-value="value"
            :placeholder="t('automations.field')"
            class="min-w-0 flex-1"
            @update:model-value="(field: string) => setRule(index, { field: field ?? '' })"
          />
          <InputText v-else :model-value="rule.field" :placeholder="t('automations.field')" class="min-w-0 flex-1" @update:model-value="(field) => setRule(index, { field: field ?? '' })" />
          <Select :model-value="rule.cmp" :options="comparisons" option-label="label" option-value="value" :aria-label="t('automations.comparison')" @update:model-value="(cmp: FlowRule['cmp']) => setRule(index, { cmp })" />
          <InputText
            v-if="rule.cmp !== 'isEmpty'"
            :model-value="String(rule.value)"
            :placeholder="t('automations.value')"
            class="w-28"
            @update:model-value="(value) => setRule(index, { value: value ?? '' })"
            @blur="emit('update', typedRules(node))"
          />
          <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="set({ rules: condition.rules.filter((_, i) => i !== index) })" />
        </div>
        <Button :label="t('automations.addRule')" icon="pi pi-plus" text class="self-start" @click="set({ rules: [...condition.rules, { field: '', cmp: 'eq', value: '' }] })" />
      </template>

      <SceneCallFields
        v-else-if="node.type === 'automation_call'"
        :model-value="config as unknown as CallSettings"
        :callable="catalog.callableAutomations ?? []"
        @update:model-value="(call: CallSettings, name?: string) => emit('update', { ...node, label: name ?? node.label, config: { ...call } })"
        @remove="emit('remove')"
      />

      <JarvisFields
        v-else-if="node.type === 'ask_jarvis'"
        :key="node.id"
        :model-value="config as unknown as JarvisSettings"
        :catalog="catalog.actions"
        @update:model-value="(jarvis: JarvisSettings) => emit('update', { ...node, config: { ...jarvis } })"
        @remove="emit('remove')"
      />

      <ActionEditor
        v-else
        :key="`${node.id}:${node.type}`"
        :model-value="actionOf(node)"
        :catalog="catalog.actions"
        :people="people"
        :me="me"
        :household-id="householdId"
        :manual="manual"
        @update:model-value="setAction"
        @remove="emit('remove')"
      />
      <Button v-if="node.type === 'condition' || removable" :label="t('automations.removeBlock')" icon="pi pi-trash" text severity="danger" class="self-start" @click="emit('remove')" />
    </div>
    <DataTreePicker
      v-if="!isTrigger(node)"
      :graph="graph"
      :node-id="node.id"
      :catalog="catalog"
      :household-id="householdId"
      :steps="steps"
      :sample="sample"
      @pick="insert"
      @sampled="emit('sampled')"
    />
  </div>
</template>
