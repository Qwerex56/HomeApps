<script setup lang="ts">
import { ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'

// automations 2.20: the names and values a manual run answers with.
const props = defineProps<{ modelValue: Record<string, unknown> }>()
const emit = defineEmits<{ 'update:modelValue': [value: Record<string, unknown>] }>()
const { t } = useI18n()

// Rows of their own, so that a name being typed may be empty or equal to another for a moment.
const rows = ref(Object.entries(props.modelValue).map(([name, value]) => ({ name, value: String(value) })))

function publish() {
  emit('update:modelValue', Object.fromEntries(rows.value.map((row) => [row.name, row.value])))
}

function add() {
  rows.value.push({ name: '', value: '' })
  publish()
}

function remove(index: number) {
  rows.value.splice(index, 1)
  publish()
}
</script>

<template>
  <div v-for="(row, index) in rows" :key="index" class="flex flex-wrap gap-2">
    <InputText v-model="row.name" :placeholder="t('automations.outputName')" class="w-32" @update:model-value="publish" />
    <InputText v-model="row.value" :placeholder="t('automations.value')" class="flex-1" @update:model-value="publish" />
    <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="remove(index)" />
  </div>
  <Button :label="t('automations.addOutput')" icon="pi pi-plus" text class="self-start" @click="add" />
</template>
