<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import type { FlowAction, FlowRule } from '../api'
import { COMPARISONS, ruleValue } from '../flow'

// automations 2.14: a list from an earlier block and comparisons on the fields of one element.
const props = defineProps<{ modelValue: NonNullable<FlowAction['filter']> }>()
const emit = defineEmits<{ 'update:modelValue': [value: NonNullable<FlowAction['filter']>] }>()
const { t } = useI18n()

const comparisons = computed(() => COMPARISONS.map((value) => ({ value, label: t(`automations.compare.${value}`) })))
const operators = computed(() => (['and', 'or'] as const).map((value) => ({ value, label: t(`automations.op.${value}`) })))

function set(patch: Partial<NonNullable<FlowAction['filter']>>) {
  emit('update:modelValue', { ...props.modelValue, ...patch })
}

function setRule(index: number, patch: Partial<FlowRule>) {
  set({
    rules: props.modelValue.rules.map((rule, i) => {
      if (i !== index) return rule
      const next = { ...rule, ...patch }
      return { ...next, value: ruleValue(next.cmp, String(next.value)) }
    }),
  })
}
</script>

<template>
  <InputText
    :model-value="modelValue.list"
    :placeholder="t('automations.filterList')"
    :aria-label="t('automations.filterList')"
    @update:model-value="(list: string | undefined) => set({ list: list ?? '' })"
  />
  <Select
    v-if="modelValue.rules.length > 1"
    :model-value="modelValue.op"
    :options="operators"
    option-label="label"
    option-value="value"
    :aria-label="t('automations.join')"
    @update:model-value="(op: 'and' | 'or') => set({ op })"
  />
  <div v-for="(rule, index) in modelValue.rules" :key="index" class="flex flex-wrap gap-2">
    <InputText
      :model-value="rule.field"
      :placeholder="t('automations.filterField')"
      class="flex-1"
      @update:model-value="(field: string | undefined) => setRule(index, { field: field ?? '' })"
    />
    <Select
      :model-value="rule.cmp"
      :options="comparisons"
      option-label="label"
      option-value="value"
      :aria-label="t('automations.comparison')"
      @update:model-value="(cmp: FlowRule['cmp']) => setRule(index, { cmp })"
    />
    <InputText
      v-if="rule.cmp !== 'isEmpty'"
      :model-value="String(rule.value)"
      :placeholder="t('automations.value')"
      class="w-28"
      @change="(event: Event) => setRule(index, { value: (event.target as HTMLInputElement).value })"
    />
    <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="set({ rules: modelValue.rules.filter((_, i) => i !== index) })" />
  </div>
  <Button :label="t('automations.addRule')" icon="pi pi-plus" text class="self-start" @click="set({ rules: [...modelValue.rules, { field: '', cmp: 'eq', value: '' }] })" />
</template>
