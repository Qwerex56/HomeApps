<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import InputText from 'primevue/inputtext'
import MultiSelect from 'primevue/multiselect'
import Select from 'primevue/select'
import type { CatalogAction, FlowAction, JsonProperty } from '../api'
import { argumentFields, MY_ACCOUNT, parseValue } from '../flow'
import FilterFields from './FilterFields.vue'
import OutputFields from './OutputFields.vue'

const props = defineProps<{
  modelValue: FlowAction
  catalog: CatalogAction[]
  people: { userId: string; name: string }[]
  me: string
  householdId: string | null
  /** Only a manual automation answers with an output. */
  manual?: boolean
}>()
const emit = defineEmits<{ 'update:modelValue': [value: FlowAction]; remove: [] }>()
const { t } = useI18n()

const kinds = computed(() =>
  (['notify', 'mcp_tool', 'webhook', 'filter', 'output'] as const)
    .filter((value) => value !== 'output' || props.manual || props.modelValue.kind === 'output')
    .map((value) => ({ value, label: t(`automations.kind.${value}`) })),
)
const limit = (text: string | undefined, plain: number) => (text?.includes('{{') ? 2000 : plain)
const selected = computed(() => props.catalog.find((c) => c.tool === props.modelValue.tool))
const tools = computed(() =>
  props.catalog.map((c) => ({ value: c.tool, label: `${t(`automations.group.${c.group}`)}: ${c.title}` })),
)
const places = computed(() => [
  { value: '', label: t('automations.thisHome') },
  { value: MY_ACCOUNT, label: t('automations.myAccount') },
])

function setKind(kind: FlowAction['kind']) {
  const id = props.modelValue.id
  if (kind === 'notify') emit('update:modelValue', { id, kind, notify: { userIds: [props.me], title: '', body: '' } })
  else if (kind === 'webhook') emit('update:modelValue', { id, kind, webhook: { url: '' } })
  else if (kind === 'filter') emit('update:modelValue', { id, kind, filter: { list: '', op: 'and', rules: [{ field: '', cmp: 'eq', value: '' }] } })
  else if (kind === 'output') emit('update:modelValue', { id, kind, output: { values: {} } })
  else emit('update:modelValue', { id, kind, tool: '', args: {} })
}

function setTool(tool: string) {
  const own = props.catalog.find((c) => c.tool === tool)?.account && !props.householdId
  emit('update:modelValue', { id: props.modelValue.id, kind: 'mcp_tool', tool, args: own ? { household: MY_ACCOUNT } : {} })
}

function setWebhook(patch: Partial<NonNullable<FlowAction['webhook']>>) {
  const webhook = { url: '', ...props.modelValue.webhook, ...patch }
  if (!webhook.body) delete webhook.body
  emit('update:modelValue', { ...props.modelValue, webhook })
}

function setArg(name: string, value: unknown) {
  const args = { ...(props.modelValue.args ?? {}) }
  if (value === '' || value === null || value === undefined) delete args[name]
  else args[name] = value
  emit('update:modelValue', { ...props.modelValue, args })
}

function typed(property: JsonProperty, text: string) {
  return property.type === 'string' ? text : parseValue(text)
}

function options(property: JsonProperty) {
  if (property.enum) return property.enum
  return property.type === 'boolean' ? [true, false] : null
}

function setNotify(patch: Partial<NonNullable<FlowAction['notify']>>) {
  emit('update:modelValue', { ...props.modelValue, notify: { ...props.modelValue.notify!, ...patch } })
}
</script>

<template>
  <div class="flex flex-col gap-2 rounded-md border border-surface-200 p-3 dark:border-surface-700">
    <div class="flex gap-2">
      <Select
        :model-value="modelValue.kind"
        :options="kinds"
        option-label="label"
        option-value="value"
        :aria-label="t('automations.action')"
        class="flex-1"
        @update:model-value="setKind"
      />
      <Button icon="pi pi-times" text severity="secondary" :aria-label="t('automations.remove')" @click="emit('remove')" />
    </div>
    <p v-if="modelValue.id && (modelValue.kind === 'mcp_tool' || modelValue.kind === 'filter')" class="text-xs text-muted-color">
      {{ t('automations.dataName', { name: `nodes.${modelValue.id}` }) }}
    </p>

    <template v-if="modelValue.kind === 'notify'">
      <MultiSelect
        :model-value="modelValue.notify?.userIds"
        :options="people"
        option-label="name"
        option-value="userId"
        :placeholder="t('automations.recipients')"
        @update:model-value="(userIds: string[]) => setNotify({ userIds })"
      />
      <InputText
        :model-value="modelValue.notify?.title"
        :placeholder="t('automations.notifyTitle')"
        :maxlength="limit(modelValue.notify?.title, 100)"
        @update:model-value="(title) => setNotify({ title: title ?? '' })"
      />
      <InputText
        :model-value="modelValue.notify?.body"
        :placeholder="t('automations.notifyBody')"
        :maxlength="limit(modelValue.notify?.body, 500)"
        @update:model-value="(body) => setNotify({ body: body ?? '' })"
      />
    </template>

    <template v-else-if="modelValue.kind === 'webhook'">
      <InputText
        :model-value="modelValue.webhook?.url"
        placeholder="https://"
        :aria-label="t('automations.webhookUrl')"
        @update:model-value="(url: string | undefined) => setWebhook({ url: url ?? '' })"
      />
      <InputText
        :model-value="modelValue.webhook?.body ?? ''"
        :placeholder="t('automations.webhookBody')"
        maxlength="2000"
        @update:model-value="(body: string | undefined) => setWebhook({ body })"
      />
    </template>

    <FilterFields
      v-else-if="modelValue.kind === 'filter'"
      :model-value="modelValue.filter!"
      @update:model-value="(filter) => emit('update:modelValue', { ...modelValue, filter })"
    />

    <OutputFields
      v-else-if="modelValue.kind === 'output'"
      :model-value="modelValue.output!.values"
      @update:model-value="(values) => emit('update:modelValue', { ...modelValue, output: { values } })"
    />

    <template v-else>
      <Select
        :model-value="modelValue.tool"
        :options="tools"
        option-label="label"
        option-value="value"
        filter
        :placeholder="t('automations.tool')"
        @update:model-value="setTool"
      />
      <p v-if="selected?.description" class="line-clamp-3 text-xs text-muted-color">{{ selected.description }}</p>
      <Select
        v-if="selected?.account && householdId"
        :model-value="(modelValue.args?.household as string | undefined) ?? ''"
        :options="places"
        option-label="label"
        option-value="value"
        :aria-label="t('automations.where')"
        @update:model-value="(value: string) => setArg('household', value)"
      />
      <label v-for="[name, property] in argumentFields(selected)" :key="name" class="flex flex-col gap-1 text-sm">
        <span>{{ name }}</span>
        <Select
          v-if="options(property)"
          :model-value="modelValue.args?.[name]"
          :options="options(property)!"
          show-clear
          @update:model-value="(value: unknown) => setArg(name, value)"
        />
        <InputText
          v-else
          :model-value="modelValue.args?.[name] === undefined ? '' : String(modelValue.args[name])"
          @change="(event: Event) => setArg(name, typed(property, (event.target as HTMLInputElement).value))"
        />
      </label>
    </template>
  </div>
</template>
