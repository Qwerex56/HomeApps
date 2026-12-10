<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputNumber from 'primevue/inputnumber'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import Select from 'primevue/select'
import Skeleton from 'primevue/skeleton'
import ToggleSwitch from 'primevue/toggleswitch'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { automationsApi, type Automation, type RunResult } from '../api'
import { inputsOf } from '../flow'

// automations 2.5, 2.6: asks for the parameters (if any), runs, and says how it went.
const props = defineProps<{ automation: Automation; canHistory: boolean }>()
const emit = defineEmits<{ close: []; ran: []; history: [] }>()
const { t } = useI18n()

const inputs = inputsOf(props.automation)
const values = reactive<Record<string, unknown>>(
  Object.fromEntries(inputs.map((i) => [i.name, i.default ?? (i.type === 'boolean' ? false : null)])),
)
const numberOf = (name: string) => values[name] as number | null
const textOf = (name: string) => (values[name] ?? '') as string
const busy = ref(inputs.length === 0)
const result = ref<RunResult | null>(null)
const failure = ref('')

async function run() {
  busy.value = true
  failure.value = ''
  try {
    const given = Object.fromEntries(Object.entries(values).filter(([, v]) => v !== null && v !== ''))
    result.value = await automationsApi.run(props.automation.id, given)
    emit('ran')
  } catch (problem) {
    failure.value = errorMessage(toProblem(problem))
  } finally {
    busy.value = false
  }
}

const severity = { Succeeded: 'success', PartialFailure: 'warn', Skipped: 'info', Failed: 'error', Rejected: 'error' } as const

onMounted(() => {
  if (!inputs.length) void run()
})
</script>

<template>
  <Dialog visible modal :header="`${t('automations.execute')}: ${automation.name}`" class="w-full max-w-md" @update:visible="emit('close')">
    <Message v-if="failure" severity="error" :closable="false">{{ failure }}</Message>
    <div v-if="result" class="flex flex-col gap-3">
      <Message :severity="severity[result.status]" :closable="false" data-test="run-result">
        {{ t(`automations.run.${result.status}`) }}<template v-if="result.error">: {{ result.error }}</template>
      </Message>
      <div v-if="Object.keys(result.outputs ?? {}).length" class="text-sm" data-test="outputs">
        <p class="font-semibold">{{ t('automations.outputs') }}</p>
        <p v-for="(value, name) in result.outputs" :key="name" class="break-words">{{ name }}: {{ typeof value === 'object' ? JSON.stringify(value) : value }}</p>
      </div>
      <Button v-if="canHistory" :label="t('automations.history')" icon="pi pi-history" text class="self-start" @click="emit('history')" />
    </div>
    <Skeleton v-else-if="!inputs.length && busy" height="3rem" />
    <form v-else class="flex flex-col gap-3" @submit.prevent="run">
      <label v-for="input in inputs" :key="input.name" class="flex flex-col gap-1 text-sm">
        <span>{{ input.label || input.name }}</span>
        <ToggleSwitch v-if="input.type === 'boolean'" :model-value="values[input.name] === true" @update:model-value="(v: boolean) => (values[input.name] = v)" />
        <InputNumber v-else-if="input.type === 'number'" :model-value="numberOf(input.name)" :max-fraction-digits="6" @update:model-value="(v: number) => (values[input.name] = v)" />
        <Select v-else-if="input.type === 'choice'" :model-value="textOf(input.name)" :options="input.options ?? []" @update:model-value="(v: string) => (values[input.name] = v)" />
        <InputText v-else :model-value="textOf(input.name)" maxlength="2000" @update:model-value="(v) => (values[input.name] = v)" />
      </label>
      <Button type="submit" :label="t('automations.execute')" icon="pi pi-play" :loading="busy" class="self-end" />
    </form>
  </Dialog>
</template>
