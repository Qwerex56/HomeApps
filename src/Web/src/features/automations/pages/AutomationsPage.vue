<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { useConfirm } from 'primevue/useconfirm'
import { useToast } from 'primevue/usetoast'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { useSessionStore } from '@/features/auth/session'
import { householdKeys, householdsApi, type Household, type HouseholdPermissions } from '@/features/households/api'
import { automationKeys, automationsApi, type Automation } from '../api'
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
const catalog = useQuery({
  queryKey: computed(() => automationKeys.catalog(householdId.value)),
  queryFn: () => automationsApi.catalog(householdId.value),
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

async function saved() {
  editing.value = undefined
  await refresh()
}
</script>

<template>
  <Message v-if="!allowed" severity="warn" :closable="false">{{ t('errors.jarvis.forbidden') }}</Message>
  <div v-else class="flex flex-col gap-4">
    <div class="flex flex-wrap items-center justify-between gap-2">
      <h2 class="text-xl font-semibold">{{ t('automations.title') }}</h2>
      <Button v-if="!guest" :label="t('automations.new')" icon="pi pi-plus" :disabled="!catalog.data.value" @click="editing = null" />
    </div>
    <p v-if="household && !guest && !can?.edit" class="text-sm text-muted-color">{{ t('automations.memberHint') }}</p>
    <Message v-if="catalog.error.value" severity="error" :closable="false">{{ errorMessage(toProblem(catalog.error.value)) }}</Message>

    <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
    <Skeleton v-else-if="isPending" height="5rem" />
    <p v-else-if="!automations?.length" class="text-muted-color">{{ t('automations.empty') }}</p>
    <template v-else>
      <AutomationCard
        v-for="automation in automations"
        :key="automation.id"
        :automation="automation"
        :can-history="canHistory(automation)"
        @run="running = automation"
        :can-decide="canDecide"
        :catalog="catalog.data.value?.actions"
        :deciding="deciding === automation.id"
        @decide="(approve: boolean, reason: string | null) => decide(automation, approve, reason)"
        @toggle="(value: boolean) => toggle(automation.id, value)"
        @edit="editing = automation"
        @history="history = automation"
        @remove="remove(automation)"
      />
    </template>

    <Dialog
      :visible="editing !== undefined"
      modal
      :header="editing ? t('automations.edit') : t('automations.new')"
      class="w-full max-w-2xl"
      @update:visible="editing = undefined"
    >
      <FlowEditor
        v-if="editing !== undefined && catalog.data.value"
        :key="editing?.id ?? 'new'"
        :catalog="catalog.data.value"
        :automation="editing"
        :household-id="householdId"
        :people="people"
        :me="me"
        :is-admin="canDecide"
        @saved="saved"
        @cancel="editing = undefined"
      />
    </Dialog>
    <RunHistoryDialog v-if="history" :automation="history" :people="people" @close="history = null" />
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
