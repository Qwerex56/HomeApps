<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { Handle, Position, VueFlow, type Connection, type NodeDragEvent, type NodeMouseEvent } from '@vue-flow/core'
import { Background } from '@vue-flow/background'
import { Controls } from '@vue-flow/controls'
import { MiniMap } from '@vue-flow/minimap'
import '@vue-flow/core/dist/style.css'
import '@vue-flow/core/dist/theme-default.css'
import '@vue-flow/controls/dist/style.css'
import '@vue-flow/minimap/dist/style.css'
import type { AutomationGraph, AutomationWarning, CatalogAction, GraphNode, RunStep } from '../api'
import { groupOf, isTrigger, portsOf, type Port } from '../graph'
import { useNodeTitle } from '../useNodeTitle'

const props = defineProps<{
  graph: AutomationGraph
  actions: CatalogAction[]
  selected?: string | null
  /** Blocks with something wrong get a red ring. */
  invalid?: string[]
  /** The steps of a run or a dry run: the way taken is highlighted (2.37). */
  steps?: RunStep[] | null
  /** 2.28: fields a block reads that their source no longer has. */
  warnings?: AutomationWarning[]
  readonly?: boolean
}>()
const emit = defineEmits<{ select: [id: string]; move: [id: string, position: { x: number; y: number }]; connect: [from: string, port: Port, to: string] }>()
const { t } = useI18n()
const { title, detail } = useNodeTitle()

const stepOf = (id: string) => props.steps?.find((s) => s.nodeId === id)
const warningsOf = (id: string) => (props.warnings ?? []).filter((w) => w.nodeId === id)
const taken = (node: GraphNode) => isTrigger(node) || !!stepOf(node.id)

const nodes = computed(() =>
  props.graph.nodes.map((node) => ({ id: node.id, type: 'block', position: { ...node.position }, data: { node } })),
)
const edges = computed(() =>
  props.graph.edges.map((edge) => ({
    id: edge.id,
    source: edge.from,
    sourceHandle: edge.fromPort,
    target: edge.to,
    label: edge.fromPort === 'out' ? undefined : t(`automations.port.${edge.fromPort}`),
    animated: !!props.steps && !!stepOf(edge.to),
  })),
)

const colours = { trigger: 'border-emerald-500', flow: 'border-amber-500', action: 'border-sky-500' } as const

function connected(link: Connection) {
  emit('connect', link.source, (link.sourceHandle ?? 'out') as Port, link.target)
}
</script>

<template>
  <VueFlow
    :nodes="nodes"
    :edges="edges"
    :nodes-draggable="!readonly"
    :nodes-connectable="!readonly"
    :delete-key-code="null"
    fit-view-on-init
    :max-zoom="1.5"
    class="h-full w-full"
    @connect="connected"
    @node-click="(event: NodeMouseEvent) => emit('select', event.node.id)"
    @node-drag-stop="(event: NodeDragEvent) => emit('move', event.node.id, { x: event.node.position.x, y: event.node.position.y })"
  >
    <Background />
    <Controls :show-interactive="false" />
    <MiniMap pannable zoomable />
    <template #node-block="{ data, id }">
      <div
        class="w-56 rounded-md border-2 bg-surface-0 p-2 text-left text-sm shadow-sm dark:bg-surface-900"
        :class="[
          colours[groupOf(data.node.type)],
          invalid?.includes(id) ? 'ring-2 ring-red-500' : '',
          selected === id ? 'outline-2 outline-primary' : '',
          steps && !taken(data.node) ? 'opacity-40' : '',
        ]"
        :data-node="id"
      >
        <Handle v-if="!isTrigger(data.node)" type="target" :position="Position.Left" />
        <p class="truncate font-semibold">{{ title(data.node) }}</p>
        <p class="line-clamp-2 break-words text-muted-color">{{ detail(data.node, actions) }}</p>
        <p v-for="w in warningsOf(id)" :key="w.field" class="text-xs break-words text-orange-600 dark:text-orange-400" data-test="node-warning">
          <i class="pi pi-exclamation-triangle mr-1" />{{
            t('automations.fieldGone', { field: w.field, source: [w.source, w.sourceVersion].filter(Boolean).join(' ') })
          }}
        </p>
        <template v-if="stepOf(id)">
          <p class="font-medium" :class="stepOf(id)!.status === 'Failed' ? 'text-red-600 dark:text-red-400' : ''">
            {{ t(`automations.step.${stepOf(id)!.status}`) }}
          </p>
          <p class="line-clamp-3 break-words text-xs">{{ stepOf(id)!.error ?? stepOf(id)!.summary }}</p>
        </template>
        <Handle
          v-for="(port, index) in portsOf(data.node)"
          :id="port"
          :key="port"
          type="source"
          :position="Position.Right"
          :style="portsOf(data.node).length > 1 ? { top: index ? '75%' : '25%' } : undefined"
          :title="port === 'out' ? undefined : t(`automations.port.${port}`)"
        />
      </div>
    </template>
  </VueFlow>
</template>
