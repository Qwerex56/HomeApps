<script setup lang="ts">
import { computed, defineAsyncComponent, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import InputText from 'primevue/inputtext'
import Message from 'primevue/message'
import FormField from '@/shared/components/FormField.vue'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { useSubmit } from '@/shared/composables/useSubmit'
import {
  automationsApi,
  type Automation,
  type AutomationCatalog,
  type AutomationGraph,
  type AutomationKind,
  type CallableAutomation,
  type AutomationRun,
  type GraphNode,
  type RunResult,
  type SaveAutomation,
} from '../api'
import { describeAction, MY_ACCOUNT, needsConfirmation } from '../flow'
import { actionsOf, addNode, addTrigger, connect, emptyGraph, emptyScene, isGraphDone, isTrigger, MAX_NODES, removeNode, triggerConfig, triggerOf, triggersOf, typedRules, updateNode, type Port, type StepType } from '../graph'
import { useNodeTitle } from '../useNodeTitle'
import { useWide } from '../useWide'
import ApprovalConfirmDialog from './ApprovalConfirmDialog.vue'
import DryRunBanner from './DryRunBanner.vue'
import MobileFlowList from './MobileFlowList.vue'
import NodeInspector from './NodeInspector.vue'
import NodePalette from './NodePalette.vue'
import NodeSettingsDrawer from './NodeSettingsDrawer.vue'

// The canvas and its library are fetched only when someone looks at it.
const FlowCanvas = defineAsyncComponent(() => import('./FlowCanvas.vue'))

const props = defineProps<{
  catalog: AutomationCatalog
  automation: Automation | null
  householdId: string | null
  people: { userId: string; name: string }[]
  me: string
  /** What a new one is; a saved one keeps its own. */
  kind?: AutomationKind
  /** Only an admin of the household says who else may run a manual automation. */
  isAdmin?: boolean
  /** A new automation started from a template. */
  template?: { name: string; graph: AutomationGraph } | null
  /** A past run to look at: nothing can be changed then (2.37). */
  run?: AutomationRun | null
}>()
const emit = defineEmits<{ saved: []; cancel: []; dirty: [value: boolean]; sampled: []; execute: []; history: []; reload: [] }>()
const { t, d } = useI18n()
const { title } = useNodeTitle()
const wide = useWide()

const scope = props.householdId ? 'Household' : 'Account'
const kind = props.automation?.kind ?? props.kind ?? 'Automation'
const scene = kind === 'Scene'
const copy = <T,>(value: T) => JSON.parse(JSON.stringify(value)) as T

// The editor works on its own copy; it is created anew for every automation.
const graph = ref<AutomationGraph>(copy(props.automation?.graph ?? props.template?.graph ?? (scene ? emptyScene(scope) : emptyGraph(scope, props.me))))
const name = ref(props.automation?.name ?? props.template?.name ?? '')
const adminOnlyRun = ref(props.automation ? props.automation.allowMembersToRun === false : false)
const allowGuests = ref(props.automation?.allowGuests ?? false)

const snapshot = () => JSON.stringify([name.value, graph.value, adminOnlyRun.value, allowGuests.value])
const initial = snapshot()
const dirty = computed(() => snapshot() !== initial)
watch(dirty, (value) => emit('dirty', value))

const selectedId = ref<string | null>(null)
const selected = computed(() => graph.value.nodes.find((n) => n.id === selectedId.value))
const trigger = computed(() => triggerOf(graph.value)!)
const manual = computed(() => trigger.value.type === 'trigger_manual')
const previewing = ref(false)

/** What the server said about single blocks at the last try or save. */
const problems = ref<{ nodeId?: string; message: string }[]>([])
const invalid = computed(() => problems.value.flatMap((p) => (p.nodeId ? [p.nodeId] : [])))
const errorsOf = (id: string) => problems.value.filter((p) => p.nodeId === id).map((p) => p.message)
const nodeName = (id: string) => {
  const node = graph.value.nodes.find((n) => n.id === id)
  return node ? title(node) : id
}

const trying = ref(false)
const tried = ref<RunResult | null>(null)
const sample = ref<Record<string, unknown> | null>(null)
const busyTrying = ref(false)
const tryError = ref('')
const steps = computed(() => props.run?.steps ?? tried.value?.steps ?? null)

function change(next: AutomationGraph) {
  graph.value = next
  problems.value = []
  tried.value = null
}

function add(parent: string, port: Port, type: StepType) {
  if (graph.value.nodes.length >= MAX_NODES) return
  const added = addNode(graph.value, parent, port, type, props.me)
  change(added.graph)
  selectedId.value = added.id
}

/** The palette adds under the chosen block, else under the trigger. */
const parent = computed(() => selected.value ?? trigger.value)

function setTrigger(type: GraphNode['type']) {
  const node = selected.value && isTrigger(selected.value) ? selected.value : trigger.value
  selectedId.value = node.id
  if (node.type === type) return
  const other = scene && type === 'trigger_manual' ? triggersOf(graph.value).find((n) => n.type === type) : undefined
  if (other) {
    selectedId.value = other.id
    return
  }
  change(updateNode(graph.value, { ...node, type, config: triggerConfig(type, scope) }))
}

/** The palette of a scene adds a trigger; of an automation it changes the one it has. A scene has one button at most. */
function pickTrigger(type: GraphNode['type']) {
  if (!scene) return setTrigger(type)
  const manualOne = triggersOf(graph.value).find((n) => n.type === 'trigger_manual')
  if (type === 'trigger_manual' && manualOne) {
    selectedId.value = manualOne.id
    return
  }
  if (graph.value.nodes.length >= MAX_NODES) return
  const added = addTrigger(graph.value, type, scope)
  change(added.graph)
  selectedId.value = added.id
}

function addCall(automation: CallableAutomation, port: Port) {
  if (graph.value.nodes.length >= MAX_NODES) return
  const added = addNode(graph.value, parent.value.id, port, 'automation_call', props.me)
  const node = added.graph.nodes.find((n) => n.id === added.id)!
  change(updateNode(added.graph, { ...node, label: automation.name, config: { automationId: automation.id, inputs: {} } }))
  selectedId.value = added.id
}

function move(id: string, position: { x: number; y: number }) {
  const node = graph.value.nodes.find((n) => n.id === id)
  if (node) graph.value = updateNode(graph.value, { ...node, position })
}

function link(from: string, port: Port, to: string) {
  const next = connect(graph.value, from, port, to)
  if (next) change(next)
}

function remove(id: string) {
  selectedId.value = null
  change(removeNode(graph.value, id))
}

/** The graph as it is saved: the trigger says whose flow it is. */
function current(): AutomationGraph {
  const typed = graph.value.nodes.reduce((next, node) => updateNode(next, typedRules(node)), graph.value)
  return triggersOf(typed).reduce((next, node) => updateNode(next, { ...node, config: { ...node.config, scope } }), typed)
}

function body(confirmActions: boolean): SaveAutomation {
  return {
    scope,
    householdId: props.householdId,
    name: name.value.trim(),
    graph: current(),
    kind,
    allowMembersToRun: !adminOnlyRun.value,
    allowGuests: allowGuests.value,
    confirmActions,
    expectedUpdatedAt: props.automation?.updatedAt,
  }
}

const complete = computed(() => !!name.value.trim() && isGraphDone(graph.value))
const confirming = ref(false)
const conflict = ref(false)
const confirmLines = computed(() => actionsOf(graph.value).map((a) => describeAction(a, props.catalog.actions)))
const form = useSubmit()

async function save(confirmed: boolean) {
  const actions = actionsOf(graph.value)
  if (!confirmed && needsConfirmation(actions, props.catalog.actions)) {
    confirming.value = true
    return
  }
  problems.value = []
  conflict.value = false
  const request = body(confirmed)
  const ok = await form.submit(
    () => (props.automation ? automationsApi.update(props.automation.id, request) : automationsApi.create(request)),
    (problem) => {
      problems.value = problem.errors.filter((e) => e.nodeId)
      if (problem.code === 'jarvis.forbidden' && actions.some((a) => a.args?.household === MY_ACCOUNT)) {
        form.formError.value = t('automations.myAccountForbidden')
        return true
      }
      if (problem.code === 'concurrency.conflict') {
        conflict.value = true
        return true
      }
      if (problem.code !== 'jarvis.confirmation_required') return false
      confirming.value = true
      return true
    },
  )
  if (ok) emit('saved')
  if (ok || form.formError.value || conflict.value) confirming.value = false
}

async function tryOut(request: { sampleEventId?: string; inputs?: Record<string, unknown> }, data: Record<string, unknown>) {
  busyTrying.value = true
  tryError.value = ''
  problems.value = []
  tried.value = null
  try {
    sample.value = data
    tried.value = await automationsApi.dryRun({
      automationId: props.automation?.id,
      householdId: props.householdId,
      scope,
      kind,
      graph: current(),
      ...request,
    })
  } catch (error) {
    const problem = toProblem(error)
    problems.value = problem.errors.filter((e) => e.nodeId)
    tryError.value = errorMessage(problem)
  } finally {
    busyTrying.value = false
  }
}

/** 2.35: the real thing only for what is saved, approved and switched on. */
const runnable = computed(() => !!props.automation?.canRun && props.automation.enabled && props.automation.approvalStatus === 'Approved')
</script>

<template>
  <form class="flex h-full min-h-0 flex-col gap-3" novalidate @submit.prevent="save(false)">
    <Message v-if="run" severity="info" :closable="false" data-test="run-view">
      {{ t('automations.runView', { when: d(new Date(run.startedAt), 'long'), status: t(`automations.run.${run.status}`) }) }}
    </Message>
    <template v-else>
      <Message v-if="conflict" severity="warn" :closable="false" data-test="conflict">
        {{ t('automations.conflict') }}
        <Button :label="t('automations.reload')" size="small" text @click="emit('reload')" />
      </Message>
      <Message v-if="form.formError.value" severity="error" :closable="false">{{ form.formError.value }}</Message>
      <div class="flex flex-wrap items-end gap-2">
        <div class="min-w-48 flex-1">
          <FormField id="automationName" :label="t('automations.name')" :errors="form.fieldErrors.value.name">
            <template #default="{ invalid: wrong }">
              <InputText id="automationName" v-model="name" :invalid="wrong" maxlength="100" />
            </template>
          </FormField>
        </div>
        <Button :label="t('automations.dryRun.title')" icon="pi pi-eye" severity="secondary" :disabled="!isGraphDone(graph)" data-test="try" @click="trying = true" />
        <Button v-if="runnable" :label="t('automations.executeReally')" icon="pi pi-play" severity="secondary" :disabled="dirty" @click="emit('execute')" />
        <Button v-if="automation" icon="pi pi-history" text severity="secondary" :aria-label="t('automations.history')" @click="emit('history')" />
        <Button v-if="!wide" icon="pi pi-sitemap" text severity="secondary" :aria-label="t('automations.preview')" @click="previewing = true" />
      </div>
      <DryRunBanner
        v-if="trying"
        :key="`${trigger.type}:${JSON.stringify(trigger.config)}`"
        :graph="graph"
        :catalog="catalog"
        :household-id="householdId"
        :result="tried"
        :busy="busyTrying"
        @start="tryOut"
        @close="(trying = false), (tried = null), (tryError = '')"
      />
      <Message v-if="tryError" severity="error" :closable="false">{{ tryError }}</Message>
    </template>

    <div v-if="wide" class="flex min-h-96 flex-1 gap-3">
      <NodePalette v-if="!run" class="w-48 shrink-0 overflow-y-auto" :parent="parent" :manual="manual" :full="graph.nodes.length >= MAX_NODES" :scene="scene" :callable="catalog.callableAutomations ?? []" @add="(type, port) => add(parent.id, port, type)" @call="addCall" @trigger="pickTrigger" />
      <div class="min-w-0 flex-1 rounded-md border border-surface-200 dark:border-surface-700">
        <FlowCanvas
          :graph="graph"
          :actions="catalog.actions"
          :selected="selectedId"
          :invalid="invalid"
          :steps="steps"
          :warnings="automation?.warnings"
          :readonly="!!run"
          @select="(id: string) => (selectedId = id)"
          @move="move"
          @connect="link"
        />
      </div>
      <aside v-if="!run" class="w-80 shrink-0 overflow-y-auto">
        <NodeInspector
          v-if="selected"
          :key="selected.id"
          v-model:admin-only-run="adminOnlyRun"
          v-model:allow-guests="allowGuests"
          :graph="graph"
          :node="selected"
          :catalog="catalog"
          :people="people"
          :me="me"
          :household-id="householdId"
          :is-admin="isAdmin"
          :warnings="automation?.warnings?.filter((w) => w.nodeId === selected!.id)"
          :errors="errorsOf(selected.id)"
          :steps="steps"
          :sample="sample"
          @update="(node: GraphNode) => change(updateNode(graph, node))"
          @remove="remove(selected!.id)"
          @sampled="emit('sampled')"
        />
        <p v-else class="text-sm text-muted-color">{{ t('automations.pickBlock') }}</p>
      </aside>
    </div>
    <div v-else class="min-h-0 flex-1 overflow-y-auto">
      <MobileFlowList
        :graph="graph"
        :actions="catalog.actions"
        :invalid="invalid"
        :warnings="automation?.warnings"
        :steps="steps"
        :readonly="!!run"
        :scene="scene"
        @select="(id: string) => !run && (selectedId = id)"
        @add="add"
      />
      <div v-if="scene && !run" class="mt-3 flex flex-wrap gap-2">
        <Button
          v-for="type in (['trigger_event', 'trigger_manual', 'trigger_schedule'] as const)"
          :key="type"
          :label="t(`automations.node.${type}`)"
          :data-add-trigger="type"
          icon="pi pi-plus"
          size="small"
          outlined
          @click="pickTrigger(type)"
        />
      </div>
    </div>

    <ul v-if="problems.length" class="text-sm text-red-600 dark:text-red-400" data-test="problems">
      <li v-for="(problem, index) in problems" :key="index">
        <button type="button" class="text-left" @click="selectedId = problem.nodeId ?? null">{{ nodeName(problem.nodeId!) }}: {{ problem.message }}</button>
      </li>
    </ul>
    <div class="flex justify-end gap-2">
      <Button :label="run ? t('automations.dryRun.close') : t('common.cancel')" text severity="secondary" @click="emit('cancel')" />
      <Button v-if="!run" type="submit" :label="t('automations.save')" :loading="form.busy.value" :disabled="!complete" />
    </div>

    <NodeSettingsDrawer v-if="!wide && selected && !run" :title="title(selected)" @close="selectedId = null">
      <NodeInspector
        :key="selected.id"
        v-model:admin-only-run="adminOnlyRun"
        v-model:allow-guests="allowGuests"
        :graph="graph"
        :node="selected"
        :catalog="catalog"
        :people="people"
        :me="me"
        :household-id="householdId"
        :is-admin="isAdmin"
        :warnings="automation?.warnings?.filter((w) => w.nodeId === selected!.id)"
        :errors="errorsOf(selected.id)"
        :steps="steps"
        :sample="sample"
        @update="(node: GraphNode) => change(updateNode(graph, node))"
        @remove="remove(selected!.id)"
        @sampled="emit('sampled')"
      />
      <template v-if="selected.type.startsWith('trigger_')">
        <p class="mt-4 font-semibold">{{ t('automations.triggerKind.label') }}</p>
        <div class="flex flex-wrap gap-2">
          <Button
            v-for="type in (['trigger_event', 'trigger_manual', 'trigger_schedule'] as const)"
            :key="type"
            :label="t(`automations.node.${type}`)"
            size="small"
            :outlined="selected.type !== type"
            @click="setTrigger(type)"
          />
        </div>
      </template>
    </NodeSettingsDrawer>
    <Dialog v-if="previewing" visible modal :header="t('automations.preview')" class="h-[80dvh] w-full" content-class="h-full" @update:visible="previewing = false">
      <FlowCanvas :graph="graph" :actions="catalog.actions" :steps="steps" :warnings="automation?.warnings" readonly />
    </Dialog>

    <ApprovalConfirmDialog :visible="confirming" :lines="confirmLines" :busy="form.busy.value" @confirm="save(true)" @cancel="confirming = false" />
  </form>
</template>
