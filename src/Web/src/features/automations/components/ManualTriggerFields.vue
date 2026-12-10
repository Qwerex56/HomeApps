<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import type { InputType, ManualInputParam } from '../api'
import { parseValue } from '../flow'

// automations 2.6: up to 5 parameters asked when the automation is run.
const inputs = defineModel<ManualInputParam[]>({ required: true })
const { t } = useI18n()

const types = computed(() => (['text', 'number', 'boolean', 'choice'] as const).map((value) => ({ value, label: t(`automations.input.${value}`) })))

// What is typed, per row, under an id of its own: a removed row takes its text with it.
let last = 0
const draft = (input?: ManualInputParam) => ({
  id: ++last,
  options: input?.options?.join(', ') ?? '',
  fallback: input?.default == null ? '' : String(input.default),
})
const rows = ref(inputs.value.map((input) => draft(input)))

function add() {
  rows.value.push(draft())
  inputs.value = [...inputs.value, { name: '', type: 'text' }]
}

function remove(index: number) {
  rows.value.splice(index, 1)
  inputs.value = inputs.value.filter((_, i) => i !== index)
}

function typeOptions(index: number, text: string) {
  rows.value[index]!.options = text
  change(index, { options: options(text) })
}

function change(index: number, patch: Partial<ManualInputParam>) {
  inputs.value = inputs.value.map((input, i) => (i === index ? { ...input, ...patch } : input))
}

function retype(index: number, type: InputType) {
  rows.value[index] = { ...rows.value[index]!, options: '', fallback: '' }
  change(index, { type, default: null, options: type === 'choice' ? [] : null })
}

function fallback(index: number, type: InputType, text: string) {
  rows.value[index]!.fallback = text
  const value = parseValue(text)
  const typed = type === 'number' ? (typeof value === 'number' ? value : null) : type === 'boolean' ? (typeof value === 'boolean' ? value : null) : text
  change(index, { default: text === '' ? null : typed })
}

const booleans = computed(() => [
  { value: true, label: t('automations.yes') },
  { value: false, label: t('automations.no') },
])

const options = (text: string) =>
  text
    .split(',')
    .map((o) => o.trim())
    .filter(Boolean)
</script>

<template>
  <div class="flex flex-col gap-2">
    <div v-for="(input, index) in inputs" :key="rows[index]!.id" class="flex flex-wrap gap-2">
      <InputText :model-value="input.name" maxlength="40" :placeholder="t('automations.input.name')" class="flex-1" @update:model-value="(v) => change(index, { name: v ?? '' })" />
      <Select :model-value="input.type" :options="types" option-label="label" option-value="value" :aria-label="t('automations.input.type')" @update:model-value="(v: InputType) => retype(index, v)" />
      <InputText
        v-if="input.type === 'choice'"
        :model-value="rows[index]!.options"
        :placeholder="t('automations.input.options')"
        class="flex-1"
        @update:model-value="(v) => typeOptions(index, v ?? '')"
      />
      <Select
        v-if="input.type === 'boolean'"
        :model-value="input.default ?? null"
        :options="booleans"
        option-label="label"
        option-value="value"
        show-clear
        :placeholder="t('automations.input.default')"
        @update:model-value="(v: boolean | null) => change(index, { default: v })"
      />
      <InputText
        v-else
        :model-value="rows[index]!.fallback"
        :placeholder="t('automations.input.default')"
        class="w-36"
        @update:model-value="(v) => fallback(index, input.type, v ?? '')"
      />
      <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="remove(index)" />
    </div>
    <Button
      v-if="inputs.length < 5"
      :label="t('automations.input.add')"
      icon="pi pi-plus"
      text
      class="self-start"
      @click="add"
    />
  </div>
</template>
