<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useQuery } from '@tanstack/vue-query'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import Button from 'primevue/button'
import { automationKeys, automationsApi, type Automation, type AutomationRun } from '../api'
import { useNodeTitle } from '../useNodeTitle'

// household-events 2.23, 2.29: the last runs with their outcome, and the tools this automation called.
const props = defineProps<{
  automation: Automation
  people?: { userId: string; name: string }[]
  /** The automations whose history the person may go to. */
  reachable?: string[]
}>()
const emit = defineEmits<{ close: []; show: [run: AutomationRun]; open: [automationId: string] }>()
const { title } = useNodeTitle()
const nodeName = (id: string) => {
  const node = props.automation.graph.nodes.find((n) => n.id === id)
  return node ? title(node) : id
}
const { t, d } = useI18n()

const runs = useQuery({
  queryKey: computed(() => automationKeys.runs(props.automation.id)),
  queryFn: () => automationsApi.runs(props.automation.id),
})
const log = useQuery({
  queryKey: computed(() => automationKeys.log(props.automation.householdId)),
  queryFn: () => automationsApi.actionLog(props.automation.householdId),
  enabled: computed(() => props.automation.canEdit),
})
const who = (userId: string) => props.people?.find((p) => p.userId === userId)?.name
const calls = computed(() => (log.data.value ?? []).filter((c) => c.automationId === props.automation.id))
const error = computed(() => runs.error.value ?? log.error.value)
</script>

<template>
  <Dialog visible modal :header="`${t('automations.history')}: ${automation.name}`" class="w-full max-w-2xl" @update:visible="emit('close')">
    <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
    <Skeleton v-else-if="runs.isPending.value" height="6rem" />
    <p v-else-if="!runs.data.value?.length" class="text-muted-color">{{ t('automations.neverRan') }}</p>
    <ul v-else class="flex flex-col divide-y divide-surface-200 dark:divide-surface-700">
      <li v-for="run in runs.data.value" :key="run.id" class="py-2 text-sm">
        <p class="font-medium">{{ d(new Date(run.startedAt), 'long') }} · {{ t(`automations.run.${run.status}`) }}</p>
        <p v-if="run.triggeredVia && !run.parentRunId" class="text-muted-color">
          {{ t(`automations.via.${run.triggeredVia}`) }}<template v-if="run.triggeredByUserId && who(run.triggeredByUserId)">: {{ who(run.triggeredByUserId) }}</template>
        </p>
        <p v-if="run.parentRunId" class="text-muted-color" data-test="from-scene">
          {{ run.parentName ? t('automations.fromScene', { name: run.parentName }) : t('automations.via.scene')
          }}<template v-if="run.triggeredByUserId && who(run.triggeredByUserId)">: {{ who(run.triggeredByUserId) }}</template>
          <Button
            v-if="run.parentAutomationId && reachable?.includes(run.parentAutomationId)"
            :label="t('automations.openHistory')"
            size="small"
            text
            data-test="open-scene"
            @click="emit('open', run.parentAutomationId)"
          />
        </p>
        <p v-if="run.summary" class="break-words text-muted-color">{{ run.summary }}</p>
        <p v-if="run.error" class="break-words text-red-600 dark:text-red-400">{{ run.error }}</p>
        <details v-if="run.steps?.length" class="mt-1">
          <summary class="cursor-pointer">{{ t('automations.steps') }}</summary>
          <ul class="pl-4">
            <li v-for="step in run.steps" :key="step.nodeId" class="break-words">
              {{ nodeName(step.nodeId) }}: {{ t(`automations.step.${step.status}`) }} ({{ step.durationMs }} ms)
              <span v-if="automation.canEdit && step.summary" class="text-muted-color"> {{ step.summary }}</span>
              <span v-if="step.error" class="text-red-600 dark:text-red-400"> {{ step.error }}</span>
              <Button
                v-if="step.childRunId && step.childAutomationId && reachable?.includes(step.childAutomationId)"
                :label="t('automations.openHistory')"
                size="small"
                text
                data-test="open-child"
                @click="emit('open', step.childAutomationId)"
              />
            </li>
          </ul>
        </details>
        <Button v-if="automation.canEdit && run.steps?.length" :label="t('automations.showOnCanvas')" icon="pi pi-sitemap" size="small" text data-test="show-run" @click="emit('show', run)" />
      </li>
    </ul>
    <template v-if="calls.length">
      <h3 class="mt-4 mb-2 font-semibold">{{ t('automations.actionLog') }}</h3>
      <ul class="flex flex-col gap-1 text-sm">
        <li v-for="call in calls" :key="call.id" class="break-words">
          {{ d(new Date(call.calledAt), 'long') }} · {{ call.tool }} · {{ call.automationName }}
          <span v-if="call.result" class="text-muted-color">: {{ call.result }}</span>
        </li>
      </ul>
    </template>
  </Dialog>
</template>
