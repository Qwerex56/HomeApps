<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { useToast } from 'primevue/usetoast'
import InputText from 'primevue/inputtext'
import InputNumber from 'primevue/inputnumber'
import Password from 'primevue/password'
import Select from 'primevue/select'
import SelectButton from 'primevue/selectbutton'
import ToggleSwitch from 'primevue/toggleswitch'
import Button from 'primevue/button'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import FormField from '@/shared/components/FormField.vue'
import { useSubmit } from '@/shared/composables/useSubmit'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { householdKeys, householdsApi } from '@/features/households/api'
import {
  scopedModelApi,
  scopedModelKeys,
  type HouseholdModelMode,
  type ScopedLlmCheck,
} from '@/features/jarvis/scopedModelApi'

// The household's own JARVIS model (jarvis-model-per-scope 3.4): Guest/Member see the active model, Admin+ edit it.
const props = defineProps<{ householdId: string; canEdit: boolean }>()
const { t } = useI18n()
const toast = useToast()
const queryClient = useQueryClient()

const {
  data: settings,
  error,
  isPending,
} = useQuery({
  queryKey: computed(() => scopedModelKeys.household(props.householdId)),
  queryFn: () => scopedModelApi.household(props.householdId),
})

const { data: members } = useQuery({
  queryKey: computed(() => householdKeys.members(props.householdId)),
  queryFn: () => householdsApi.members(props.householdId),
  enabled: computed(() => props.canEdit),
})
const candidates = computed(() => (members.value ?? []).filter((m) => m.role !== 'Guest' && m.isActive !== false))

const draft = reactive<{
  mode: HouseholdModelMode
  baseUrl: string
  model: string
  apiKey: string
  timeoutSeconds: number
  onlyHouseholdOrServer: boolean
  desktopUserId: string | null
}>({
  mode: 'ServerDefault',
  baseUrl: '',
  model: '',
  apiKey: '',
  timeoutSeconds: 10,
  onlyHouseholdOrServer: false,
  desktopUserId: null,
})

watch(
  settings,
  (value) => {
    if (!value) return
    draft.mode = value.mode ?? 'ServerDefault'
    draft.baseUrl = value.baseUrl ?? ''
    draft.model = value.model ?? ''
    draft.apiKey = ''
    draft.timeoutSeconds = value.timeoutSeconds ?? 10
    draft.onlyHouseholdOrServer = value.onlyHouseholdOrServer ?? false
    draft.desktopUserId = value.desktopUserId ?? null
  },
  { immediate: true },
)

const locked = computed(() => settings.value?.allowScopedModels === false)
const modeOptions = computed(() =>
  (['ServerDefault', 'ExternalProvider', 'MemberDesktop'] as const).map((value) => ({
    value,
    label: t(`jarvis.model.modes.${value}`),
  })),
)

const activeLabel = computed(() => {
  const value = settings.value
  if (!value) return ''
  if (value.effectiveMode === 'Household') return t('jarvis.model.activeHousehold', { model: value.effectiveModel ?? '' })
  if (value.effectiveMode === 'HouseholdDesktop') {
    return t('jarvis.model.activeHouseholdDesktop', { model: value.effectiveModel ?? '' })
  }
  return t('jarvis.model.activeServer')
})

const consentLabel = computed(() => {
  const value = settings.value
  if (!value || !value.mode || value.mode !== 'MemberDesktop' || !value.consentStatus || value.consentStatus === 'None') {
    return null
  }
  return t('jarvis.model.consentOf', {
    status: t(`jarvis.model.consent.${value.consentStatus}`),
    name: value.desktopUserDisplayName ?? '',
  })
})

const form = useSubmit()
const checking = ref(false)
const check = ref<ScopedLlmCheck | null>(null)

const problemFields: Record<string, string> = {
  'jarvis.llm_ssrf_blocked': 'baseUrl',
  'jarvis.llm_key_required': 'apiKey',
  'jarvis.llm_desktop_member_invalid': 'desktopUserId',
}

function mapProblem(problem: { code?: string | null; status: number }) {
  const field = problem.code ? problemFields[problem.code] : undefined
  if (!field) return false
  form.fieldErrors.value = { [field]: [errorMessage(problem as Parameters<typeof errorMessage>[0])] }
  return true
}

function validate(): boolean {
  form.fieldErrors.value = {}
  if (draft.mode === 'ExternalProvider' && !/^https:\/\//i.test(draft.baseUrl.trim())) {
    form.fieldErrors.value = { baseUrl: [t('jarvis.model.baseUrlHttps')] }
    return false
  }
  return true
}

function toInput() {
  const external = draft.mode === 'ExternalProvider'
  const key = draft.apiKey.trim()
  return {
    mode: draft.mode,
    baseUrl: external ? draft.baseUrl.trim() : null,
    model: external ? draft.model.trim() : null,
    timeoutSeconds: Number(draft.timeoutSeconds),
    onlyHouseholdOrServer: draft.onlyHouseholdOrServer,
    desktopUserId: draft.mode === 'MemberDesktop' ? draft.desktopUserId : null,
    ...(external && key ? { apiKey: key } : {}),
  }
}

async function save() {
  if (!props.canEdit || locked.value || !validate()) return
  check.value = null
  const ok = await form.submit(async () => {
    const saved = await scopedModelApi.saveHousehold(props.householdId, toInput())
    queryClient.setQueryData(scopedModelKeys.household(props.householdId), saved)
  }, mapProblem)
  if (ok) toast.add({ severity: 'success', summary: t('jarvis.model.saved'), life: 3000 })
}

async function test() {
  if (!validate()) return
  checking.value = true
  check.value = null
  form.formError.value = null
  try {
    const input = toInput()
    check.value = await scopedModelApi.testHousehold(props.householdId, {
      mode: input.mode,
      baseUrl: input.baseUrl,
      model: input.model,
      timeoutSeconds: input.timeoutSeconds,
      desktopUserId: input.desktopUserId,
      ...('apiKey' in input ? { apiKey: input.apiKey } : {}),
    })
  } catch (e) {
    const problem = toProblem(e)
    if (!mapProblem(problem)) form.formError.value = errorMessage(problem)
  } finally {
    checking.value = false
  }
}

const busy = computed(() => form.busy.value || checking.value)
</script>

<template>
  <section class="flex flex-col gap-3" data-testid="household-model">
    <h3 class="text-base font-semibold">{{ t('jarvis.model.title') }}</h3>
    <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
    <Skeleton v-else-if="isPending" height="6rem" />
    <template v-else-if="settings">
      <Message v-if="locked" severity="warn" :closable="false" data-testid="scoped-disabled">
        {{ t('jarvis.model.disabledBanner') }}
      </Message>

      <p v-if="!canEdit" class="text-sm" data-testid="active-model">{{ activeLabel }}</p>

      <form v-else class="flex flex-col gap-4" novalidate @submit.prevent="save">
        <Message v-if="form.formError.value" severity="error" :closable="false">{{ form.formError.value }}</Message>

        <FormField id="modelMode" :label="t('jarvis.model.mode')" :errors="form.fieldErrors.value.mode">
          <SelectButton
            id="modelMode"
            v-model="draft.mode"
            :options="modeOptions"
            option-label="label"
            option-value="value"
            :allow-empty="false"
            :disabled="locked || busy"
          />
        </FormField>

        <template v-if="draft.mode === 'ExternalProvider'">
          <FormField id="modelBaseUrl" :label="t('jarvis.model.baseUrl')" :errors="form.fieldErrors.value.baseUrl">
            <template #default="{ invalid }">
              <InputText id="modelBaseUrl" v-model="draft.baseUrl" :disabled="locked || busy" :invalid="invalid" />
            </template>
          </FormField>
          <FormField id="modelName" :label="t('jarvis.model.modelName')" :errors="form.fieldErrors.value.model">
            <template #default="{ invalid }">
              <InputText id="modelName" v-model="draft.model" :disabled="locked || busy" :invalid="invalid" />
            </template>
          </FormField>
          <FormField id="modelApiKey" :label="t('jarvis.model.apiKey')" :errors="form.fieldErrors.value.apiKey">
            <template #default="{ invalid }">
              <Password
                v-model="draft.apiKey"
                input-id="modelApiKey"
                :feedback="false"
                toggle-mask
                fluid
                autocomplete="off"
                :disabled="locked || busy"
                :invalid="invalid"
                :placeholder="settings.apiKeySet ? t('jarvis.model.keyKept') : ''"
              />
            </template>
          </FormField>
          <FormField id="modelTimeout" :label="t('jarvis.model.timeout')" :errors="form.fieldErrors.value.timeoutSeconds">
            <template #default="{ invalid }">
              <InputNumber
                v-model="draft.timeoutSeconds"
                input-id="modelTimeout"
                :min="1"
                :max="120"
                :disabled="locked || busy"
                :invalid="invalid"
                fluid
              />
            </template>
          </FormField>
        </template>

        <template v-if="draft.mode === 'MemberDesktop'">
          <FormField
            id="modelDesktopUser"
            :label="t('jarvis.model.desktopUser')"
            :errors="form.fieldErrors.value.desktopUserId"
          >
            <template #default="{ invalid }">
              <Select
                v-model="draft.desktopUserId"
                input-id="modelDesktopUser"
                :options="candidates"
                option-label="displayName"
                option-value="userId"
                :placeholder="t('jarvis.model.desktopUserPlaceholder')"
                :disabled="locked || busy"
                :invalid="invalid"
                fluid
              />
            </template>
          </FormField>
          <p v-if="consentLabel" class="text-sm" data-testid="consent-status">
            {{ consentLabel }}
            <span v-if="settings.consentStatus === 'Approved'" class="text-muted-color">
              ({{ settings.desktopConnected ? t('jarvis.model.desktopOnline') : t('jarvis.model.desktopOffline') }})
            </span>
          </p>
        </template>

        <label class="flex items-center justify-between gap-3">
          <span class="text-sm font-medium">{{ t('jarvis.model.onlyHouseholdOrServer') }}</span>
          <ToggleSwitch
            v-model="draft.onlyHouseholdOrServer"
            input-id="model-only-household"
            :disabled="locked || busy"
          />
        </label>

        <Message v-if="check?.ok" severity="success" :closable="false">{{ t('jarvis.model.testOk') }}</Message>
        <Message v-else-if="check && check.toolsSupported === false && (!check.error || check.error === 'tools not supported')" severity="error" :closable="false">
          {{ t('jarvis.model.toolsNotSupported') }}
        </Message>
        <Message v-else-if="check" severity="error" :closable="false">
          {{ t('jarvis.model.testFailed', { error: check.error ?? '' }) }}
        </Message>

        <div class="flex justify-end gap-2">
          <Button
            type="button"
            :label="t('jarvis.model.test')"
            severity="secondary"
            outlined
            :loading="checking"
            :disabled="locked || form.busy.value"
            @click="test"
          />
          <Button
            type="submit"
            :label="t('common.save')"
            icon="pi pi-check"
            :loading="form.busy.value"
            :disabled="locked || checking"
          />
        </div>
      </form>
    </template>
  </section>
</template>
