<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Select from 'primevue/select'
import type { AutomationGraph, AutomationWarning, CatalogAction, GraphNode, RunStep } from '../api'
import { ACTION_TYPES, childrenOf, FLOW_TYPES, MAX_NODES, portsOf, triggerOf, type Port, type StepType } from '../graph'
import { useNodeTitle } from '../useNodeTitle'

// A16: the same graph as a column of cards; branches and siblings are indented under their block.
const props = defineProps<{
  graph: AutomationGraph
  actions: CatalogAction[]
  invalid?: string[]
  warnings?: AutomationWarning[]
  steps?: RunStep[] | null
  readonly?: boolean
}>()
const emit = defineEmits<{ select: [id: string]; add: [parent: string, port: Port, type: StepType] }>()
const { t } = useI18n()
const { title, detail } = useNodeTitle()

type Row =
  | { key: string; kind: 'node'; depth: number; node: GraphNode }
  | { key: string; kind: 'port'; depth: number; port: Port }
  | { key: string; kind: 'add'; depth: number; parent: string; port: Port }

const rows = computed(() => {
  const out: Row[] = []
  const seen = new Set<string>()
  function walk(node: GraphNode, depth: number) {
    if (seen.has(node.id)) return
    seen.add(node.id)
    out.push({ key: node.id, kind: 'node', depth, node })
    for (const port of portsOf(node)) {
      if (port !== 'out') out.push({ key: `${node.id}:${port}`, kind: 'port', depth: depth + 1, port })
      childrenOf(props.graph, node.id, port).forEach((child) => walk(child, depth + 1))
      if (!props.readonly) out.push({ key: `${node.id}:${port}:add`, kind: 'add', depth: depth + 1, parent: node.id, port })
    }
  }
  const trigger = triggerOf(props.graph)
  if (trigger) walk(trigger, 0)
  return out
})

const manual = computed(() => triggerOf(props.graph)?.type === 'trigger_manual')
const types = computed(() =>
  [...FLOW_TYPES, ...ACTION_TYPES]
    .filter((type) => type !== 'output' || manual.value)
    .map((value) => ({ value, label: t(`automations.node.${value}`) })),
)
const stepOf = (id: string) => props.steps?.find((s) => s.nodeId === id)
const warningsOf = (id: string) => (props.warnings ?? []).filter((w) => w.nodeId === id)
const warningTest = (node: GraphNode) =>
  node.type === 'condition' ? 'condition-warning' : node.type.startsWith('trigger_') ? 'trigger-warning' : 'node-warning'
</script>

<template>
  <ol class="flex flex-col gap-2" data-test="mobile-list">
    <li v-for="row in rows" :key="row.key" :style="{ marginLeft: `${Math.min(row.depth, 6) * 0.75}rem` }">
      <template v-if="row.kind === 'node'">
        <button
          type="button"
          class="w-full rounded-md border border-surface-300 p-3 text-left text-sm dark:border-surface-600"
          :class="[invalid?.includes(row.node.id) ? 'ring-2 ring-red-500' : '', steps && row.depth && !stepOf(row.node.id) ? 'opacity-40' : '']"
          :data-node="row.node.id"
          @click="emit('select', row.node.id)"
        >
          <span class="block font-semibold">{{ title(row.node) }}</span>
          <span class="block break-words text-muted-color">{{ detail(row.node, actions) }}</span>
          <template v-if="stepOf(row.node.id)">
            <span class="block font-medium">{{ t(`automations.step.${stepOf(row.node.id)!.status}`) }}</span>
            <span class="block break-words text-xs">{{ stepOf(row.node.id)!.error ?? stepOf(row.node.id)!.summary }}</span>
          </template>
        </button>
        <p v-for="w in warningsOf(row.node.id)" :key="w.field" class="text-sm break-words text-orange-600 dark:text-orange-400" :data-test="warningTest(row.node)">
          <i class="pi pi-exclamation-triangle mr-1" />{{
            t('automations.fieldGone', { field: w.field, source: [w.source, w.sourceVersion].filter(Boolean).join(' ') })
          }}
        </p>
      </template>
      <p v-else-if="row.kind === 'port'" class="text-sm font-semibold">{{ t(`automations.port.${row.port}`) }}:</p>
      <Select
        v-else
        :model-value="null"
        :options="types"
        option-label="label"
        option-value="value"
        :placeholder="t('automations.addStep')"
        :disabled="graph.nodes.length >= MAX_NODES"
        size="small"
        @update:model-value="(type: StepType) => emit('add', row.parent, row.port, type)"
      />
    </li>
  </ol>
</template>
