<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputText from 'primevue/inputtext'
import Select from 'primevue/select'
import Textarea from 'primevue/textarea'
import type { CatalogAction, JarvisFieldType, JarvisSettings } from '../api'
import { JARVIS_FIELD_NAME } from '../flow'

// automations 2.16, 2.17: what Jarvis is asked, what he may change and what fields he must answer with.
const props = defineProps<{ modelValue: JarvisSettings; catalog: CatalogAction[] }>()
const emit = defineEmits<{ 'update:modelValue': [value: JarvisSettings]; remove: [] }>()
const { t } = useI18n()

const set = (patch: Partial<JarvisSettings>) => emit('update:modelValue', { ...props.modelValue, ...patch })

const chosen = computed(() => props.modelValue.allowedTools ?? [])
/** The tools that change something; a chosen one that is gone stays listed, so it can be unticked. */
const tools = computed(() => {
  const offered = props.catalog.filter((a) => !a.readOnly && a.group !== 'core').map((a) => ({ name: a.tool, title: a.title }))
  const gone = chosen.value.filter((name) => !offered.some((o) => o.name === name)).map((name) => ({ name, title: name }))
  return [...offered, ...gone]
})
const toggle = (name: string, on: boolean) => set({ allowedTools: on ? [...chosen.value, name] : chosen.value.filter((n) => n !== name) })

// Rows of their own, so that a name being typed may be empty or equal to another for a moment.
const rows = ref(Object.entries(props.modelValue.responseSchema ?? {}).map(([name, type]) => ({ name, type })))
const types = computed(() =>
  (['string', 'number', 'boolean'] as JarvisFieldType[]).map((value) => ({ value, label: t(`automations.input.${value === 'string' ? 'text' : value}`) })),
)

function publish() {
  set({ responseSchema: rows.value.length ? Object.fromEntries(rows.value.map((r) => [r.name, r.type])) : null })
}

function add() {
  rows.value.push({ name: '', type: 'string' })
  publish()
}

function remove(index: number) {
  rows.value.splice(index, 1)
  publish()
}
</script>

<template>
  <Textarea
    :model-value="modelValue.prompt"
    rows="4"
    auto-resize
    maxlength="4000"
    :placeholder="t('automations.jarvis.prompt')"
    :aria-label="t('automations.jarvis.prompt')"
    data-test="jarvis-prompt"
    @update:model-value="(prompt: string) => set({ prompt })"
  />
  <fieldset class="flex flex-col gap-1">
    <legend class="font-semibold">{{ t('automations.jarvis.tools') }}</legend>
    <p class="text-xs text-muted-color">{{ t('automations.jarvis.toolsHint') }}</p>
    <label v-for="tool in tools" :key="tool.name" class="flex items-center gap-2 text-sm" :data-tool="tool.name">
      <Checkbox :model-value="chosen.includes(tool.name)" binary @update:model-value="(on: boolean) => toggle(tool.name, on)" />{{ tool.title }}
    </label>
  </fieldset>
  <p class="font-semibold">{{ t('automations.jarvis.fields') }}</p>
  <p class="text-xs text-muted-color">{{ t('automations.jarvis.fieldsHint') }}</p>
  <div v-for="(row, index) in rows" :key="index" class="flex flex-wrap gap-2">
    <InputText
      v-model="row.name"
      :invalid="!!row.name && !JARVIS_FIELD_NAME.test(row.name)"
      :placeholder="t('automations.outputName')"
      class="w-32"
      @update:model-value="publish"
    />
    <Select v-model="row.type" :options="types" option-label="label" option-value="value" :aria-label="t('automations.input.type')" @update:model-value="publish" />
    <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="remove(index)" />
  </div>
  <Button :label="t('automations.jarvis.addField')" icon="pi pi-plus" text class="self-start" :disabled="rows.length >= 10" @click="add" />
  <Button :label="t('automations.removeBlock')" icon="pi pi-trash" text severity="danger" class="self-start" @click="emit('remove')" />
</template>
