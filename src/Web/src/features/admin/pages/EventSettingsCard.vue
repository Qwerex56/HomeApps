<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { useToast } from 'primevue/usetoast'
import Card from 'primevue/card'
import InputNumber from 'primevue/inputnumber'
import Button from 'primevue/button'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import FormField from '@/shared/components/FormField.vue'
import { useSubmit } from '@/shared/composables/useSubmit'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { householdKeys, householdsApi } from '@/features/households/api'
import { assistantKeys } from '@/features/devices/api'

// household-events Q1: the server Owner's upper limit for every household's event bus history.
const { t } = useI18n()
const toast = useToast()
const queryClient = useQueryClient()
const form = useSubmit()

const { data, error, isPending } = useQuery({
  queryKey: householdKeys.serverSettings,
  queryFn: () => householdsApi.serverSettings(),
})

const days = ref<number | null>(null)
watch(data, (value) => (days.value = value?.maxBusEventDays ?? null), { immediate: true })

async function save() {
  const value = days.value
  if (value === null) return
  const ok = await form.submit(async () => {
    await householdsApi.updateServerSettings(value)
  })
  if (!ok) return
  toast.add({ severity: 'success', summary: t('admin.households.eventSettings.saved'), life: 3000 })
  await Promise.all([
    queryClient.invalidateQueries({ queryKey: householdKeys.serverSettings }),
    // Every household's JARVIS tab validates against this limit.
    queryClient.invalidateQueries({ queryKey: assistantKeys.all }),
  ])
}
</script>

<template>
  <Card class="mb-4" data-testid="event-settings">
    <template #title>{{ t('admin.households.eventSettings.title') }}</template>
    <template #content>
      <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
      <Skeleton v-else-if="isPending" height="4rem" />
      <form v-else class="flex flex-col gap-3" novalidate @submit.prevent="save">
        <Message v-if="form.formError.value" severity="error" :closable="false">{{ form.formError.value }}</Message>
        <FormField
          id="maxBusEventDays"
          :label="t('admin.households.eventSettings.maxDays')"
          :errors="form.fieldErrors.value.maxBusEventDays"
        >
          <template #default="{ invalid }">
            <InputNumber
              v-model="days"
              input-id="maxBusEventDays"
              :min="1"
              :max="30"
              :invalid="invalid"
              :disabled="form.busy.value"
            />
          </template>
        </FormField>
        <div class="flex justify-end">
          <Button type="submit" :label="t('common.save')" icon="pi pi-check" :loading="form.busy.value" :disabled="days === null" />
        </div>
      </form>
    </template>
  </Card>
</template>
