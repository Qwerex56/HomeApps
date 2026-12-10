<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import SelectButton from 'primevue/selectbutton'
import type { CallableAutomation, GraphNode } from '../api'
import { ACTION_TYPES, FLOW_TYPES, portsOf, type Port, type StepType } from '../graph'

const props = defineProps<{
  /** The block a new step goes under. */
  parent: GraphNode
  /** Only a manual automation answers with an output. */
  manual: boolean
  full: boolean
  scene?: boolean
  /** In a scene: the person's automations it may run. */
  callable?: CallableAutomation[]
}>()
const emit = defineEmits<{ add: [type: StepType, port: Port]; call: [automation: CallableAutomation, port: Port]; trigger: [type: GraphNode['type']] }>()
const { t } = useI18n()

const triggers: GraphNode['type'][] = ['trigger_event', 'trigger_manual', 'trigger_schedule']
const port = ref<Port>('out')
watch(
  () => props.parent,
  (parent) => {
    if (!portsOf(parent).includes(port.value)) port.value = portsOf(parent)[0] ?? 'out'
  },
  { immediate: true },
)
const ports = computed(() => portsOf(props.parent).map((value) => ({ value, label: t(`automations.port.${value}`) })))
const groups = computed(() => [
  { key: 'flow', types: FLOW_TYPES },
  ...(props.scene ? [] : [{ key: 'actions', types: ACTION_TYPES.filter((type) => type !== 'output' || props.manual) }]),
])
const closed = computed(() => props.full || portsOf(props.parent).length === 0)
</script>

<template>
  <nav class="flex flex-col gap-2" :aria-label="t('automations.palette.label')">
    <p class="font-semibold">{{ t('automations.palette.triggers') }}</p>
    <Button v-for="type in triggers" :key="type" :label="t(`automations.node.${type}`)" size="small" text class="justify-start" @click="emit('trigger', type)" />
    <SelectButton v-if="ports.length > 1" v-model="port" :options="ports" option-label="label" option-value="value" :allow-empty="false" size="small" />
    <template v-for="group in groups" :key="group.key">
      <p class="font-semibold">{{ t(`automations.palette.${group.key}`) }}</p>
      <Button
        v-for="type in group.types"
        :key="type"
        :label="t(`automations.node.${type}`)"
        :data-add="type"
        icon="pi pi-plus"
        size="small"
        text
        class="justify-start"
        :disabled="closed"
        @click="emit('add', type, port)"
      />
    </template>
    <template v-if="scene">
      <p class="font-semibold">{{ t('automations.palette.yours') }}</p>
      <p v-if="!callable?.length" class="text-sm text-muted-color">{{ t('automations.palette.noneCallable') }}</p>
      <Button
        v-for="automation in callable"
        :key="automation.id"
        :label="automation.name"
        :data-call="automation.id"
        icon="pi pi-plus"
        size="small"
        text
        class="justify-start"
        :disabled="closed"
        @click="emit('call', automation, port)"
      />
    </template>
  </nav>
</template>
