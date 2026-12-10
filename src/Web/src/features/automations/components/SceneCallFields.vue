<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import type { CallableAutomation, CallSettings, ManualInputParam } from '../api'
import { parseValue } from '../flow'

// automations 2.39: which automation a scene's block runs, and what it answers its questions with.
const props = defineProps<{ modelValue: CallSettings; callable: CallableAutomation[] }>()
const emit = defineEmits<{ 'update:modelValue': [call: CallSettings, name?: string]; remove: [] }>()
const { t } = useI18n()

const chosen = computed(() => props.callable.find((c) => c.id === props.modelValue.automationId))
const options = computed(() => props.callable.map((c) => ({ value: c.id, label: c.name })))

function pick(automationId: string) {
  emit('update:modelValue', { automationId, inputs: {} }, props.callable.find((c) => c.id === automationId)?.name)
}

/** A number or a yes/no is sent as one; an expression stays text until it is filled in. */
function set(input: ManualInputParam, text: string) {
  const inputs = { ...props.modelValue.inputs }
  if (text === '') delete inputs[input.name]
  else inputs[input.name] = input.type === 'number' || input.type === 'boolean' ? parseValue(text) : text
  emit('update:modelValue', { ...props.modelValue, inputs })
}
</script>

<template>
  <Select
    :model-value="modelValue.automationId"
    :options="options"
    option-label="label"
    option-value="value"
    filter
    :placeholder="t('automations.node.automation_call')"
    :aria-label="t('automations.node.automation_call')"
    @update:model-value="pick"
  />
  <label v-for="input in chosen?.inputs ?? []" :key="input.name" class="flex flex-col gap-1 text-sm">
    {{ input.label || input.name }}
    <InputText
      :model-value="String(modelValue.inputs?.[input.name] ?? '')"
      :placeholder="input.default != null ? String(input.default) : (input.options?.join(', ') ?? '')"
      :data-input="input.name"
      @update:model-value="(text) => set(input, text ?? '')"
    />
  </label>
  <Button :label="t('automations.removeBlock')" icon="pi pi-trash" text severity="danger" class="self-start" @click="emit('remove')" />
</template>
