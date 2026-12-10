<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import Select from 'primevue/select'
import FormField from '@/shared/components/FormField.vue'
import { useSubmit } from '@/shared/composables/useSubmit'
import {
  type AutomationWarning,
  automationsApi,
  type Automation,
  type AutomationCatalog,
  type Edge,
  type FlowAction,
  type ManualInputParam,
  type SaveAutomation,
  type ScheduleSettings,
} from '../api'
import { COMPARISONS, describeAction, flowOf, graphOf, isComplete, isFormShaped, MY_ACCOUNT, needsConfirmation, nextId, ruleValue, type FlowForm, type TriggerKind } from '../flow'
import ActionEditor from './ActionEditor.vue'
import ApprovalConfirmDialog from './ApprovalConfirmDialog.vue'
import ManualTriggerFields from './ManualTriggerFields.vue'
import ScheduleFields from './ScheduleFields.vue'

const props = defineProps<{
  catalog: AutomationCatalog
  automation: Automation | null
  householdId: string | null
  people: { userId: string; name: string }[]
  me: string
  /** Only an admin of the household says who else may run a manual automation. */
  isAdmin?: boolean
}>()
const emit = defineEmits<{ saved: []; cancel: [] }>()
const { t } = useI18n()

// 2.28: gone fields at their block; every reference outside the trigger is in a condition today.
const triggerId = props.automation?.graph.nodes.find((n) => n.type.startsWith('trigger_'))?.id
const triggerWarnings = (props.automation?.warnings ?? []).filter((w) => w.nodeId === triggerId)
const conditionWarnings = (props.automation?.warnings ?? []).filter((w) => w.nodeId !== triggerId)
const fieldGone = (w: AutomationWarning) =>
  t('automations.fieldGone', { field: w.field, source: [w.source, w.sourceVersion].filter(Boolean).join(' ') })

// The editor works on its own copy; it is created anew for every automation.
const start: FlowForm | null = props.automation ? (JSON.parse(JSON.stringify(flowOf(props.automation))) as FlowForm) : null

const name = ref(start?.name ?? '')
const key = (trigger: { source: string; eventType: string; deviceId?: string | null }) =>
  `${trigger.source}|${trigger.eventType}|${trigger.deviceId ?? ''}`
const kind = ref<TriggerKind>(start?.manual ? 'manual' : start?.schedule ? 'schedule' : 'event')
const kinds = computed(() => (['event', 'manual', 'schedule'] as const).map((value) => ({ value, label: t(`automations.triggerKind.${value}`) })))
const inputs = ref<ManualInputParam[]>(start?.manual?.inputs ?? [])
const schedule = ref<ScheduleSettings>(start?.schedule ?? { mode: 'daily', time: '08:00' })
const adminOnlyRun = ref(props.automation ? !props.automation.allowMembersToRun : false)
const allowGuests = ref(props.automation?.allowGuests ?? false)
const triggerKey = ref(start && kind.value === 'event' ? key(start.trigger) : '')
const triggers = computed(() => props.catalog.triggers.map((c) => ({ value: key(c), label: `${c.sourceName} → ${c.title}` })))
const picked = computed(() => props.catalog.triggers.find((c) => key(c) === triggerKey.value))

const field = ref(start?.trigger.field ?? '')
const edge = ref<Edge>(start?.trigger.edge ?? 'any')
const from = ref(start?.trigger.timeWindow?.from ?? '')
const to = ref(start?.trigger.timeWindow?.to ?? '')
const op = ref<'and' | 'or'>(start?.condition?.op ?? 'and')
const rules = ref((start?.condition?.rules ?? []).map((r) => ({ field: r.field, cmp: r.cmp, value: String(r.value) })))
const actions = ref<FlowAction[]>(start?.actions ?? [{ id: 'then_1', kind: 'notify', notify: { userIds: [props.me], title: '', body: '' } }])
const elseActions = ref<FlowAction[]>(start?.elseActions ?? [])

const fields = computed(() =>
  kind.value === 'manual'
    ? inputs.value.filter((i) => i.name).map((i) => ({ value: i.name, label: i.label || i.name }))
    : kind.value === 'event'
      ? (picked.value?.fields ?? []).map((f) => ({ value: f.name, label: f.title }))
      : [],
)
const edges = computed(() => (['any', 'changed', 'roseTo', 'fellTo'] as const).map((value) => ({ value, label: t(`automations.edge.${value}`) })))
const comparisons = computed(() => COMPARISONS.map((value) => ({ value, label: t(`automations.compare.${value}`) })))
// Braces are not written in messages, which would read them as their own placeholders.
const expressionHint = computed(() =>
  t('automations.expressionHint', { data: '{{trigger.data.temperature | round}}', input: '{{input.name}}', result: '{{nodes.then_1.result}}' }),
)
const formShaped = !props.automation || isFormShaped(props.automation)
const operators = computed(() => (['and', 'or'] as const).map((value) => ({ value, label: t(`automations.op.${value}`) })))

function current(): FlowForm {
  const scope = props.householdId ? 'Household' : 'Account'
  const trigger = picked.value ?? start?.trigger
  return {
    name: name.value.trim(),
    manual: kind.value === 'manual' ? { inputs: inputs.value } : null,
    schedule: kind.value === 'schedule' ? schedule.value : null,
    trigger: {
      scope,
      source: trigger?.source ?? '',
      eventType: trigger?.eventType ?? '',
      deviceId: trigger?.deviceId ?? null,
      field: field.value || null,
      edge: field.value ? edge.value : null,
      timeWindow: from.value && to.value ? { from: from.value, to: to.value } : null,
    },
    condition: rules.value.length
      ? { op: op.value, rules: rules.value.map((r) => ({ field: r.field, cmp: r.cmp, value: ruleValue(r.cmp, r.value) })) }
      : null,
    actions: actions.value,
    elseActions: rules.value.length ? elseActions.value : [],
  }
}

function body(confirmActions: boolean): SaveAutomation {
  const flow = current()
  return {
    scope: props.householdId ? 'Household' : 'Account',
    householdId: props.householdId,
    name: flow.name,
    graph: graphOf(flow),
    kind: props.automation?.kind,
    allowMembersToRun: !adminOnlyRun.value,
    allowGuests: allowGuests.value,
    confirmActions,
    expectedUpdatedAt: props.automation?.updatedAt,
  }
}

const complete = computed(() => formShaped && isComplete(current()))
const confirming = ref(false)
const confirmLines = computed(() => [...actions.value, ...elseActions.value].map((a) => describeAction(a, props.catalog.actions)))
const form = useSubmit()

async function save(confirmed: boolean) {
  const request = body(confirmed)
  const flow = current()
  if (!confirmed && needsConfirmation([...flow.actions, ...flow.elseActions], props.catalog.actions)) {
    confirming.value = true
    return
  }
  const ok = await form.submit(
    () => (props.automation ? automationsApi.update(props.automation.id, request) : automationsApi.create(request)),
    (problem) => {
      const actsOnMyAccount = [...flow.actions, ...flow.elseActions].some((a) => a.args?.household === MY_ACCOUNT)
      if (problem.code === 'jarvis.forbidden' && actsOnMyAccount) {
        form.formError.value = t('automations.myAccountForbidden')
        return true
      }
      if (problem.code === 'concurrency.conflict') {
        form.formError.value = t('automations.conflict')
        return true
      }
      if (problem.code !== 'jarvis.confirmation_required') return false
      confirming.value = true
      return true
    },
  )
  if (ok) emit('saved')
  if (ok || form.formError.value) confirming.value = false
}

function newAction(prefix: 'then' | 'else'): FlowAction {
  const id = nextId(prefix, [...actions.value, ...elseActions.value].map((a) => a.id))
  return { id, kind: 'notify', notify: { userIds: [props.me], title: '', body: '' } }
}
</script>

<template>
  <form class="flex flex-col gap-4" novalidate @submit.prevent="save(false)">
    <Message v-if="form.formError.value" severity="error" :closable="false">{{ form.formError.value }}</Message>
    <Message v-if="!formShaped" severity="warn" :closable="false" data-test="unsupported">{{ t('automations.unsupportedShape') }}</Message>
    <p class="text-sm break-words text-muted-color" data-test="expression-hint">{{ expressionHint }}</p>
    <FormField id="automationName" :label="t('automations.name')" :errors="form.fieldErrors.value.name">
      <template #default="{ invalid }">
        <InputText id="automationName" v-model="name" :invalid="invalid" maxlength="100" />
      </template>
    </FormField>

    <fieldset class="flex flex-col gap-2">
      <legend class="mb-1 font-semibold">{{ t('automations.when') }}</legend>
      <Message v-for="w in triggerWarnings" :key="w.field" severity="warn" :closable="false" data-test="trigger-warning">{{ fieldGone(w) }}</Message>
      <Select v-model="kind" :options="kinds" option-label="label" option-value="value" :aria-label="t('automations.triggerKind.label')" />
      <ScheduleFields v-if="kind === 'schedule'" v-model="schedule" />
      <template v-if="kind === 'manual'">
        <ManualTriggerFields v-model="inputs" />
        <template v-if="householdId && isAdmin">
          <label class="flex items-center gap-2 text-sm"><Checkbox v-model="adminOnlyRun" binary />{{ t('automations.adminOnlyRun') }}</label>
          <label class="flex items-center gap-2 text-sm"><Checkbox v-model="allowGuests" binary />{{ t('automations.allowGuests') }}</label>
        </template>
      </template>
      <Select
        v-if="kind === 'event'"
        v-model="triggerKey"
        :options="triggers"
        option-label="label"
        option-value="value"
        filter
        :placeholder="t('automations.trigger')"
      />
      <div v-if="kind === 'event' && (fields.length || field)" class="flex flex-wrap gap-2">
        <Select v-model="field" :options="fields" option-label="label" option-value="value" show-clear :placeholder="t('automations.field')" class="flex-1" />
        <Select v-if="field" v-model="edge" :options="edges" option-label="label" option-value="value" :aria-label="t('automations.edgeLabel')" />
      </div>
      <div v-if="kind === 'event'" class="flex flex-wrap items-center gap-2 text-sm">
        <span>{{ t('automations.hours') }}</span>
        <InputText v-model="from" type="time" :aria-label="t('automations.from')" />
        <InputText v-model="to" type="time" :aria-label="t('automations.to')" />
      </div>
    </fieldset>

    <fieldset class="flex flex-col gap-2">
      <legend class="mb-1 font-semibold">{{ t('automations.if') }}</legend>
      <Message v-for="w in conditionWarnings" :key="`${w.nodeId}:${w.field}`" severity="warn" :closable="false" data-test="condition-warning">
        {{ fieldGone(w) }}
      </Message>
      <Select v-if="rules.length > 1" v-model="op" :options="operators" option-label="label" option-value="value" :aria-label="t('automations.join')" />
      <div v-for="(rule, index) in rules" :key="index" class="flex flex-wrap gap-2">
        <Select v-if="fields.length" v-model="rule.field" editable :options="fields" option-label="label" option-value="value" :placeholder="t('automations.field')" class="flex-1" />
        <InputText v-else v-model="rule.field" :placeholder="t('automations.field')" class="flex-1" />
        <Select v-model="rule.cmp" :options="comparisons" option-label="label" option-value="value" :aria-label="t('automations.comparison')" />
        <InputText v-if="rule.cmp !== 'isEmpty'" v-model="rule.value" :placeholder="t('automations.value')" class="w-28" />
        <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="rules.splice(index, 1)" />
      </div>
      <Button :label="t('automations.addRule')" icon="pi pi-plus" text class="self-start" @click="rules.push({ field: field, cmp: 'eq', value: '' })" />
    </fieldset>

    <fieldset class="flex flex-col gap-2">
      <legend class="mb-1 font-semibold">{{ t('automations.then') }}</legend>
      <ActionEditor
        v-for="(action, index) in actions"
        :key="action.id"
        :model-value="action"
        :catalog="catalog.actions"
        :people="people"
        :me="me"
        :household-id="householdId"
        :manual="kind === 'manual'"
        @update:model-value="(value) => (actions[index] = value)"
        @remove="actions.splice(index, 1)"
      />
      <Button :label="t('automations.addAction')" icon="pi pi-plus" text class="self-start" @click="actions.push(newAction('then'))" />
    </fieldset>

    <fieldset v-if="rules.length" class="flex flex-col gap-2">
      <legend class="mb-1 font-semibold">{{ t('automations.else') }}</legend>
      <ActionEditor
        v-for="(action, index) in elseActions"
        :key="action.id"
        :model-value="action"
        :catalog="catalog.actions"
        :people="people"
        :me="me"
        :household-id="householdId"
        :manual="kind === 'manual'"
        @update:model-value="(value) => (elseActions[index] = value)"
        @remove="elseActions.splice(index, 1)"
      />
      <Button :label="t('automations.addAction')" icon="pi pi-plus" text class="self-start" @click="elseActions.push(newAction('else'))" />
    </fieldset>

    <div class="flex justify-end gap-2">
      <Button :label="t('common.cancel')" text severity="secondary" @click="emit('cancel')" />
      <Button type="submit" :label="t('automations.save')" :loading="form.busy.value" :disabled="!complete" />
    </div>

    <ApprovalConfirmDialog :visible="confirming" :lines="confirmLines" :busy="form.busy.value" @confirm="save(true)" @cancel="confirming = false" />
  </form>
</template>
