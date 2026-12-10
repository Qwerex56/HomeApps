<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Message from 'primevue/message'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { automationsApi, type AutomationCatalog, type AutomationGraph, type RunStep } from '../api'
import { ancestorsOf, dataOf } from '../graph'

// automations 2.21, 2.27: what this block may insert: the trigger's data and the results of the blocks above it.
const props = defineProps<{
  graph: AutomationGraph
  nodeId: string
  catalog: AutomationCatalog
  householdId: string | null
  /** The last dry run or run: what each block said. */
  steps?: RunStep[] | null
  /** The data of the last dry run's trigger. */
  sample?: Record<string, unknown> | null
}>()
const emit = defineEmits<{ pick: [expression: string]; sampled: [] }>()
const { t } = useI18n()

const entries = computed(() => dataOf(props.graph, props.nodeId, props.catalog, !!props.householdId))
const unknown = computed(() =>
  ancestorsOf(props.graph, props.nodeId).flatMap((node) => {
    const tool = node.type === 'mcp_tool' ? props.catalog.actions.find((a) => a.tool === node.config.tool) : undefined
    return tool?.readOnly && !tool.outputSchema && !tool.sampleSchema ? [{ node, tool }] : []
  }),
)

function valueOf(path: string) {
  const name = path.match(/^(?:trigger\.data|input)\.(\w+)$/)?.[1]
  if (name && props.sample?.[name] !== undefined) return String(props.sample[name])
  const node = path.match(/^nodes\.([\w-]+)\./)?.[1]
  return node ? props.steps?.find((s) => s.nodeId === node)?.summary : undefined
}

const busy = ref(false)
const failure = ref('')

async function fetchSample(tool: string, args: unknown) {
  busy.value = true
  failure.value = ''
  try {
    // Only what is written out: an expression has no value outside a run.
    const literal = Object.fromEntries(Object.entries((args ?? {}) as Record<string, unknown>).filter(([, v]) => !String(v).includes('{{')))
    await automationsApi.sample(props.householdId, tool, literal)
    emit('sampled')
  } catch (problem) {
    failure.value = errorMessage(toProblem(problem))
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <section class="flex flex-col gap-1" :aria-label="t('automations.data')">
    <p class="font-semibold">{{ t('automations.data') }}</p>
    <p class="text-xs text-muted-color">{{ t('automations.dataHint') }}</p>
    <Message v-if="failure" severity="error" :closable="false">{{ failure }}</Message>
    <button
      v-for="entry in entries"
      :key="entry.path"
      type="button"
      class="flex flex-wrap items-baseline gap-x-2 rounded px-1 text-left text-sm hover:bg-surface-100 dark:hover:bg-surface-800"
      :data-path="entry.path"
      @mousedown.prevent
      @click="emit('pick', `{{${entry.path}}}`)"
    >
      <span class="break-all">{{ entry.path }}</span>
      <span v-if="entry.label !== entry.path" class="text-muted-color">{{ entry.label }}</span>
      <span v-if="valueOf(entry.path)" class="line-clamp-1 text-xs">= {{ valueOf(entry.path) }}</span>
    </button>
    <Button
      v-for="item in unknown"
      :key="item.node.id"
      :label="`${t('automations.fetchSample')}: ${item.tool.title}`"
      size="small"
      text
      class="self-start"
      :loading="busy"
      @click="fetchSample(item.tool.tool, item.node.config.args)"
    />
  </section>
</template>
