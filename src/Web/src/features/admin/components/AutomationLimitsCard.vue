<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { useToast } from 'primevue/usetoast'
import Button from 'primevue/button'
import Card from 'primevue/card'
import InputNumber from 'primevue/inputnumber'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { useSessionStore } from '@/features/auth/session'
import { llmSettingsApi, llmSettingsKeys } from '../llmSettings'

// automations 2.18: limits of "Ask Jarvis" blocks; admins read them, the server Owner changes them.
const { t } = useI18n()
const toast = useToast()
const queryClient = useQueryClient()
const session = useSessionStore()

const { data: limits, isPending, isError, error } = useQuery({
  queryKey: llmSettingsKeys.automationLimits,
  queryFn: () => llmSettingsApi.automationLimits(),
})

// A cleared InputNumber gives null.
const householdDaily = ref<number | null>(50)
const accountDaily = ref<number | null>(20)
const timeoutSeconds = ref<number | null>(30)
const dailyBudgetUsd = ref<number | null>(null)
const busy = ref(false)
const incomplete = computed(
  () => householdDaily.value == null || accountDaily.value == null || timeoutSeconds.value == null,
)

watch(
  limits,
  (value) => {
    if (!value) return
    householdDaily.value = value.householdDaily
    accountDaily.value = value.accountDaily
    timeoutSeconds.value = value.timeoutSeconds
    dailyBudgetUsd.value = value.dailyBudgetUsd
  },
  { immediate: true },
)

async function save() {
  if (incomplete.value) return
  busy.value = true
  try {
    const saved = await llmSettingsApi.saveAutomationLimits({
      householdDaily: householdDaily.value!,
      accountDaily: accountDaily.value!,
      timeoutSeconds: timeoutSeconds.value!,
      dailyBudgetUsd: dailyBudgetUsd.value,
    })
    queryClient.setQueryData(llmSettingsKeys.automationLimits, saved)
    toast.add({ severity: 'success', summary: t('admin.jarvis.saved'), life: 3000 })
  } catch (problem) {
    toast.add({ severity: 'error', summary: errorMessage(toProblem(problem)), life: 6000 })
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <Card>
    <template #title>{{ t('admin.jarvis.limits.title') }}</template>
    <template #subtitle>{{ t('admin.jarvis.limits.subtitle') }}</template>
    <template #content>
      <Skeleton v-if="isPending" height="8rem" />
      <Message v-else-if="isError" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
      <form v-else class="flex max-w-xl flex-col gap-4" data-test="automation-limits" @submit.prevent="save">
        <label class="flex flex-col gap-1">
          <span class="text-sm">{{ t('admin.jarvis.limits.household') }}</span>
          <InputNumber v-model="householdDaily" :min="0" :max="10000" :disabled="!session.isOwner" />
        </label>
        <label class="flex flex-col gap-1">
          <span class="text-sm">{{ t('admin.jarvis.limits.account') }}</span>
          <InputNumber v-model="accountDaily" :min="0" :max="10000" :disabled="!session.isOwner" />
        </label>
        <label class="flex flex-col gap-1">
          <span class="text-sm">{{ t('admin.jarvis.limits.timeout') }}</span>
          <InputNumber v-model="timeoutSeconds" :min="5" :max="60" :disabled="!session.isOwner" />
        </label>
        <label class="flex flex-col gap-1">
          <span class="text-sm">{{ t('admin.jarvis.limits.budget') }}</span>
          <InputNumber v-model="dailyBudgetUsd" :min="0" :max="100000" :max-fraction-digits="4" :disabled="!session.isOwner" />
        </label>
        <p v-if="!session.isOwner" class="text-xs text-muted-color">{{ t('admin.jarvis.limits.ownerOnly') }}</p>
        <Button v-else type="submit" :label="t('admin.jarvis.save')" :loading="busy" :disabled="incomplete" class="self-start" />
      </form>
    </template>
  </Card>
</template>
