<script setup lang="ts">
import { computed, reactive, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { useToast } from 'primevue/usetoast'
import { useConfirm } from 'primevue/useconfirm'
import Card from 'primevue/card'
import InputText from 'primevue/inputtext'
import InputNumber from 'primevue/inputnumber'
import Password from 'primevue/password'
import SelectButton from 'primevue/selectbutton'
import Button from 'primevue/button'
import Message from 'primevue/message'
import Tag from 'primevue/tag'
import Skeleton from 'primevue/skeleton'
import FormField from '@/shared/components/FormField.vue'
import { useSubmit } from '@/shared/composables/useSubmit'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { householdKeys, householdsApi } from '@/features/households/api'
import {
  scopedModelApi,
  scopedModelKeys,
  type AccountModelMode,
  type DesktopConsent,
  type ScopedLlmCheck,
} from '@/features/jarvis/scopedModelApi'

// Settings -> JARVIS: my own model and the households' requests for my computer (jarvis-model-per-scope 3.4).
const { t } = useI18n()
const toast = useToast()
const confirm = useConfirm()
const queryClient = useQueryClient()

const { data: settings, error, isPending } = useQuery({
  queryKey: scopedModelKeys.account,
  queryFn: () => scopedModelApi.account(),
})
const { data: households } = useQuery({ queryKey: householdKeys.mine, queryFn: householdsApi.mine })
const busyConsent = ref<string | null>(null)
const { data: consents, error: consentsError, isPending: consentsPending } = useQuery({
  queryKey: scopedModelKeys.consents,
  queryFn: () => scopedModelApi.consents(),
})

const draft = reactive<{ mode: AccountModelMode; baseUrl: string; model: string; apiKey: string; timeoutSeconds: number }>({
  mode: 'ServerDefault',
  baseUrl: '',
  model: '',
  apiKey: '',
  timeoutSeconds: 10,
})

watch(
  settings,
  (value) => {
    if (!value) return
    draft.mode = value.mode
    draft.baseUrl = value.baseUrl ?? ''
    draft.model = value.model ?? ''
    draft.apiKey = ''
    draft.timeoutSeconds = value.timeoutSeconds
  },
  { immediate: true },
)

const locked = computed(() => settings.value?.allowScopedModels === false)
const modeOptions = computed(() =>
  (['ServerDefault', 'ExternalProvider', 'MyDesktop'] as const).map((value) => ({
    value,
    label: t(`account.jarvis.modes.${value}`),
  })),
)

const form = useSubmit()
const checking = ref(false)
const check = ref<ScopedLlmCheck | null>(null)

const problemFields: Record<string, string> = {
  'jarvis.llm_ssrf_blocked': 'baseUrl',
  'jarvis.llm_key_required': 'apiKey',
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
    form.fieldErrors.value = { baseUrl: [t('account.jarvis.baseUrlHttps')] }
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
    ...(external && key ? { apiKey: key } : {}),
  }
}

async function save() {
  if (locked.value || !validate()) return
  check.value = null
  const ok = await form.submit(async () => {
    const saved = await scopedModelApi.saveAccount(toInput())
    queryClient.setQueryData(scopedModelKeys.account, saved)
  }, mapProblem)
  if (ok) toast.add({ severity: 'success', summary: t('account.jarvis.saved'), life: 3000 })
}

async function test() {
  if (!validate()) return
  checking.value = true
  check.value = null
  form.formError.value = null
  try {
    check.value = await scopedModelApi.testAccount(toInput())
  } catch (e) {
    const problem = toProblem(e)
    if (!mapProblem(problem)) form.formError.value = errorMessage(problem)
  } finally {
    checking.value = false
  }
}

async function refreshConsents() {
  await queryClient.invalidateQueries({ queryKey: scopedModelKeys.consents })
}

function householdName(id: string) {
  return households.value?.find((h) => h.id === id)?.name ?? id
}

async function decide(consent: DesktopConsent, approve: boolean) {
  busyConsent.value = consent.householdId
  try {
    await scopedModelApi.decideConsent(consent.householdId, approve)
    await refreshConsents()
  } catch (e) {
    toast.add({ severity: 'error', summary: errorMessage(toProblem(e)), life: 6000 })
  } finally {
    busyConsent.value = null
  }
}

function revoke(consent: DesktopConsent) {
  confirm.require({
    header: t('account.jarvis.revokeTitle'),
    message: t('account.jarvis.revokeText'),
    acceptProps: { label: t('account.jarvis.revoke'), severity: 'danger' },
    rejectProps: { label: t('common.cancel'), severity: 'secondary', text: true },
    accept: async () => {
      busyConsent.value = consent.householdId
      try {
        await scopedModelApi.revokeConsent(consent.householdId)
        await refreshConsents()
      } catch (e) {
        toast.add({ severity: 'error', summary: errorMessage(toProblem(e)), life: 6000 })
      } finally {
        busyConsent.value = null
      }
    },
  })
}
</script>

<template>
  <div class="flex flex-col gap-6">
    <Card>
      <template #title>{{ t('account.jarvis.title') }}</template>
      <template #subtitle>{{ t('account.jarvis.subtitle') }}</template>
      <template #content>
        <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
        <Skeleton v-else-if="isPending" height="8rem" />
        <form v-else-if="settings" class="flex max-w-xl flex-col gap-4" novalidate @submit.prevent="save">
          <Message v-if="locked" severity="warn" :closable="false" data-testid="scoped-disabled">
            {{ t('account.jarvis.disabledBanner') }}
          </Message>
          <Message v-if="form.formError.value" severity="error" :closable="false">{{ form.formError.value }}</Message>

          <FormField id="accountMode" :label="t('account.jarvis.mode')" :errors="form.fieldErrors.value.mode">
            <SelectButton
              id="accountMode"
              v-model="draft.mode"
              :options="modeOptions"
              option-label="label"
              option-value="value"
              :allow-empty="false"
              :disabled="locked || form.busy.value"
            />
          </FormField>

          <div v-if="draft.mode === 'MyDesktop'" class="flex items-center gap-2 text-sm" data-testid="desktop-status">
            <Tag
              :value="settings.desktopConnected ? t('account.jarvis.connected') : t('account.jarvis.offline')"
              :severity="settings.desktopConnected ? 'success' : 'secondary'"
            />
            <span v-if="settings.desktopModelName">{{ settings.desktopModelName }}</span>
          </div>

          <template v-if="draft.mode === 'ExternalProvider'">
            <FormField id="accountBaseUrl" :label="t('account.jarvis.baseUrl')" :errors="form.fieldErrors.value.baseUrl">
              <template #default="{ invalid }">
                <InputText id="accountBaseUrl" v-model="draft.baseUrl" :disabled="locked || form.busy.value" :invalid="invalid" />
              </template>
            </FormField>
            <FormField id="accountModel" :label="t('account.jarvis.modelName')" :errors="form.fieldErrors.value.model">
              <template #default="{ invalid }">
                <InputText id="accountModel" v-model="draft.model" :disabled="locked || form.busy.value" :invalid="invalid" />
              </template>
            </FormField>
            <FormField id="accountApiKey" :label="t('account.jarvis.apiKey')" :errors="form.fieldErrors.value.apiKey">
              <template #default="{ invalid }">
                <Password
                  v-model="draft.apiKey"
                  input-id="accountApiKey"
                  :feedback="false"
                  toggle-mask
                  fluid
                  autocomplete="off"
                  :disabled="locked || form.busy.value"
                  :invalid="invalid"
                  :placeholder="settings.apiKeySet ? t('account.jarvis.keyKept') : ''"
                />
              </template>
            </FormField>
            <FormField id="accountTimeout" :label="t('account.jarvis.timeout')" :errors="form.fieldErrors.value.timeoutSeconds">
              <template #default="{ invalid }">
                <InputNumber
                  v-model="draft.timeoutSeconds"
                  input-id="accountTimeout"
                  :min="1"
                  :max="120"
                  :disabled="locked || form.busy.value"
                  :invalid="invalid"
                  fluid
                />
              </template>
            </FormField>
          </template>

          <Message v-if="check?.ok" severity="success" :closable="false">{{ t('account.jarvis.testOk') }}</Message>
          <Message v-else-if="check && check.toolsSupported === false && (!check.error || check.error === 'tools not supported')" severity="error" :closable="false">
            {{ t('account.jarvis.toolsNotSupported') }}
          </Message>
          <Message v-else-if="check" severity="error" :closable="false">
            {{ t('account.jarvis.testFailed', { error: check.error ?? '' }) }}
          </Message>

          <div class="flex gap-2">
            <Button type="submit" :label="t('common.save')" :loading="form.busy.value" :disabled="locked || checking" />
            <Button
              type="button"
              :label="t('account.jarvis.test')"
              severity="secondary"
              outlined
              :loading="checking"
              :disabled="locked || form.busy.value"
              @click="test"
            />
          </div>
        </form>
      </template>
    </Card>

    <Card>
      <template #title>{{ t('account.jarvis.requestsTitle') }}</template>
      <template #content>
        <Message v-if="consentsError" severity="error" :closable="false">{{ errorMessage(toProblem(consentsError)) }}</Message>
        <Skeleton v-else-if="consentsPending" height="4rem" />
        <p v-else-if="!consents?.length" class="text-sm text-muted-color">{{ t('account.jarvis.noRequests') }}</p>
        <ul v-else class="flex flex-col gap-3">
          <li
            v-for="consent in consents"
            :key="consent.householdId"
            class="flex flex-wrap items-center justify-between gap-2"
            data-testid="consent-row"
          >
            <span class="text-sm">
              {{ t('account.jarvis.requestFrom', { household: householdName(consent.householdId) }) }}
              <Tag :value="t(`jarvis.model.consent.${consent.status}`)" severity="secondary" />
            </span>
            <span class="flex gap-2">
              <template v-if="consent.status === 'Pending'">
                <Button :label="t('account.jarvis.approve')" size="small" :disabled="busyConsent === consent.householdId" @click="decide(consent, true)" />
                <Button
                  :label="t('account.jarvis.reject')"
                  size="small"
                  severity="secondary"
                  outlined
                  :disabled="busyConsent === consent.householdId"
                  @click="decide(consent, false)"
                />
              </template>
              <Button
                v-else-if="consent.status === 'Approved'"
                :label="t('account.jarvis.revoke')"
                size="small"
                severity="danger"
                outlined
                :disabled="busyConsent === consent.householdId"
                @click="revoke(consent)"
              />
            </span>
          </li>
        </ul>
      </template>
    </Card>
  </div>
</template>
