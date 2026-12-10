<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { useConfirm } from 'primevue/useconfirm'
import { useToast } from 'primevue/usetoast'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import SelectButton from 'primevue/selectbutton'
import Skeleton from 'primevue/skeleton'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { useSessionStore } from '@/features/auth/session'
import { householdKeys, householdsApi, type Household, type HouseholdPermissions } from '@/features/households/api'
import { automationKeys, automationsApi, type Automation, type AutomationGraph, type AutomationKind, type AutomationRun } from '../api'
import { TEMPLATES, templateGraph, type TemplateKey } from '../templates'
import AutomationCard from '../components/AutomationCard.vue'
import FlowEditor from '../components/FlowEditor.vue'
import RunInputsDialog from '../components/RunInputsDialog.vue'
import RunHistoryDialog from '../components/RunHistoryDialog.vue'

// household-events 2.18–2.29: the automations of a household (a tab of its page) or, without one, of my account.
const props = defineProps<{ household?: Household; can?: HouseholdPermissions }>()
const { t } = useI18n()
const toast = useToast()
const confirm = useConfirm()
const queryClient = useQueryClient()
const session = useSessionStore()

const householdId = computed(() => props.household?.id ?? null)
const allowed = computed(() => !props.household || !!props.household.myRole)
// automations 2.32: a Guest only sees and runs what is for guests.
const guest = computed(() => props.household?.myRole === 'Guest')
const manages = computed(() => allowed.value && !guest.value)
const canDecide = computed(() => props.household?.myRole === 'Owner' || props.household?.myRole === 'Admin')
const me = computed(() => session.claims?.sub ?? '')

const { data: automations, error, isPending } = useQuery({
  queryKey: computed(() => automationKeys.list(householdId.value)),
  queryFn: () => automationsApi.list(householdId.value),
  enabled: allowed,
})
const tab = ref<AutomationKind>('Automation')
const tabs = computed(() => [
  { value: 'Automation' as const, label: t('automations.title') },
  { value: 'Scene' as const, label: t('automations.scenes') },
])
const kindOf = (automation: Automation) => automation.kind ?? 'Automation'
const listed = computed(() => (automations.value ?? []).filter((a) => kindOf(a) === tab.value))
const names = computed(() => Object.fromEntries((automations.value ?? []).map((a) => [a.id, a.name])))
const reachable = computed(() => (automations.value ?? []).filter((a) => !guest.value && (a.canEdit || a.canRun)).map((a) => a.id))

const catalog = useQuery({
  queryKey: computed(() => automationKeys.catalog(householdId.value, tab.value)),
  queryFn: () => automationsApi.catalog(householdId.value, tab.value),
  enabled: manages,
})
const members = useQuery({
  queryKey: computed(() => householdKeys.names(householdId.value ?? '')),
  queryFn: () => householdsApi.names(householdId.value!),
  enabled: computed(() => manages.value && !!householdId.value),
})
const people = computed(() =>
  householdId.value
    ? (members.data.value ?? []).map((m) => ({ userId: m.userId, name: m.name }))
    : [{ userId: me.value, name: t('automations.me') }],
)

/** `undefined`: closed; `null`: a new one. */
const editing = ref<Automation | null | undefined>(undefined)
const template = ref<{ name: string; graph: AutomationGraph } | null>(null)
/** A past run shown on the canvas of the automation being looked at. */
const shown = ref<AutomationRun | null>(null)
const dirty = ref(false)
/** Counts openings, so a reload gets a fresh editor. */
const opened = ref(0)
const history = ref<Automation | null>(null)
const running = ref<Automation | null>(null)
const canHistory = (automation: Automation) => !guest.value && (automation.canEdit || automation.canRun)

function openHistory() {
  history.value = running.value
  running.value = null
}

function refresh() {
  return queryClient.invalidateQueries({ queryKey: automationKeys.all })
}

async function run(action: () => Promise<unknown>) {
  try {
    await action()
  } catch (problem) {
    toast.add({ severity: 'error', summary: errorMessage(toProblem(problem)), life: 5000 })
  }
  await refresh()
}

function toggle(id: string, enabled: boolean) {
  return run(() => automationsApi.setEnabled(id, enabled))
}

const deciding = ref<string | null>(null)

async function decide(automation: Automation, approve: boolean, reason: string | null) {
  deciding.value = automation.id
  try {
    await run(() => automationsApi.decide(automation.id, approve, reason, automation.updatedAt))
  } finally {
    deciding.value = null
  }
}

function remove(automation: Automation) {
  confirm.require({
    header: t('automations.delete'),
    message: t('automations.deleteConfirm', { name: automation.name }),
    acceptProps: { label: t('automations.delete'), severity: 'danger' },
    rejectProps: { label: t('common.cancel'), severity: 'secondary', text: true },
    accept: () => void run(() => automationsApi.remove(automation.id)),
  })
}

function open(automation: Automation | null, run: AutomationRun | null = null) {
  editing.value = automation
  shown.value = run
  dirty.value = false
  opened.value++
}

function openNew(key?: TemplateKey) {
  const scope = householdId.value ? 'Household' : 'Account'
  template.value = key
    ? { name: t(`automations.template.${key}`), graph: templateGraph(key, scope, me.value, t(`automations.template.${key}`)) }
    : null
  open(null)
}

function close() {
  editing.value = undefined
  shown.value = null
}

function askClose() {
  if (!dirty.value) return close()
  confirm.require({
    header: t('automations.discard'),
    message: t('automations.discardConfirm'),
    acceptProps: { label: t('automations.discard'), severity: 'danger' },
    rejectProps: { label: t('common.cancel'), severity: 'secondary', text: true },
    accept: close,
  })
}

async function reload() {
  const id = editing.value?.id
  await refresh()
  const fresh = automations.value?.find((a) => a.id === id)
  if (fresh) open(fresh)
  else close()
}

function openOther(id: string) {
  history.value = automations.value?.find((a) => a.id === id) ?? null
}

function showRun(run: AutomationRun) {
  const automation = history.value!
  history.value = null
  open(automation, run)
}

async function saved() {
  close()
  await refresh()
}
</script>

<template>
  <Message v-if="!allowed" severity="warn" :closable="false">{{ t('errors.jarvis.forbidden') }}</Message>
  <div v-else class="flex flex-col gap-4">
    <div class="flex flex-wrap items-center justify-between gap-2">
      <h2 class="text-xl font-semibold">{{ t('automations.title') }}</h2>
      <Button v-if="!guest" :label="t(tab === 'Scene' ? 'automations.newScene' : 'automations.new')" icon="pi pi-plus" :disabled="!catalog.data.value" @click="openNew()" />
    </div>
    <SelectButton v-model="tab" :options="tabs" option-label="label" option-value="value" :allow-empty="false" class="self-start" data-test="tabs" />
    <p v-if="household && !guest && !can?.edit" class="text-sm text-muted-color">{{ t('automations.memberHint') }}</p>
    <Message v-if="catalog.error.value" severity="error" :closable="false">{{ errorMessage(toProblem(catalog.error.value)) }}</Message>

    <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
    <Skeleton v-else-if="isPending" height="5rem" />
    <div v-else-if="!listed.length" class="flex flex-col gap-2">
      <p class="text-muted-color">{{ t(tab === 'Scene' ? 'automations.emptyScenes' : 'automations.empty') }}</p>
      <div v-if="!guest && tab === 'Automation' && catalog.data.value" class="flex flex-wrap gap-2">
        <Button v-for="key in TEMPLATES" :key="key" :label="t(`automations.template.${key}`)" :data-template="key" outlined size="small" @click="openNew(key)" />
      </div>
    </div>
    <template v-else>
      <AutomationCard
        v-for="automation in listed"
        :key="automation.id"
        :automation="automation"
        :names="names"
        :can-history="canHistory(automation)"
        @run="running = automation"
        :can-decide="canDecide"
        :catalog="catalog.data.value?.actions"
        :deciding="deciding === automation.id"
        @decide="(approve: boolean, reason: string | null) => decide(automation, approve, reason)"
        @toggle="(value: boolean) => toggle(automation.id, value)"
        @edit="open(automation)"
        @history="history = automation"
        @remove="remove(automation)"
      />
    </template>

    <Dialog
      :visible="editing !== undefined"
      modal
      :header="shown ? t('automations.history') : editing ? t('automations.edit') : t(tab === 'Scene' ? 'automations.newScene' : 'automations.new')"
      class="!m-0 h-dvh !max-h-dvh w-screen !rounded-none"
      content-class="h-full"
      @update:visible="askClose"
    >
      <FlowEditor
        v-if="editing !== undefined && catalog.data.value"
        :key="opened"
        :catalog="catalog.data.value"
        :automation="editing"
        :kind="tab"
        :template="template"
        :run="shown"
        :household-id="householdId"
        :people="people"
        :me="me"
        :is-admin="canDecide"
        @saved="saved"
        @cancel="askClose"
        @dirty="(value: boolean) => (dirty = value)"
        @sampled="refresh"
        @execute="running = editing ?? null"
        @history="history = editing ?? null"
        @reload="reload"
      />
    </Dialog>
    <RunHistoryDialog v-if="history" :automation="history" :key="history.id" :people="people" :reachable="reachable" @close="history = null" @show="showRun" @open="openOther" />
    <RunInputsDialog
      v-if="running"
      :key="running.id"
      :automation="running"
      :can-history="canHistory(running)"
      @ran="refresh"
      @history="openHistory"
      @close="running = null"
    />
  </div>
</template>
