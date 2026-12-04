<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Card from 'primevue/card'
import Tag from 'primevue/tag'
import ToggleSwitch from 'primevue/toggleswitch'
import type { Automation } from '../api'
import { stateOf } from '../flow'

const props = defineProps<{ automation: Automation }>()
const emit = defineEmits<{ toggle: [enabled: boolean]; edit: []; history: []; remove: [] }>()
const { t, d } = useI18n()

const state = computed(() => stateOf(props.automation))
const severity = { active: 'success', off: 'secondary', failed: 'danger', pending: 'warn', rejected: 'danger' } as const
</script>

<template>
  <Card>
    <template #content>
      <div class="flex flex-wrap items-center gap-3">
        <ToggleSwitch
          :model-value="automation.enabled"
          :disabled="automation.approvalStatus !== 'Approved'"
          :aria-label="t('automations.enabled')"
          @update:model-value="(value: boolean) => emit('toggle', value)"
        />
        <div class="min-w-0 flex-1">
          <p class="font-semibold break-words">{{ automation.name }}</p>
          <p class="text-sm text-muted-color">
            <template v-if="automation.lastRunAt">
              {{ t('automations.lastRun', { when: d(new Date(automation.lastRunAt), 'long') }) }}
              <template v-if="automation.lastRunStatus"> · {{ t(`automations.run.${automation.lastRunStatus}`) }}</template>
            </template>
            <template v-else>{{ t('automations.neverRan') }}</template>
          </p>
          <p v-if="automation.approvalReason" class="text-sm">{{ automation.approvalReason }}</p>
          <p v-if="automation.lastError" class="text-sm break-words text-red-600 dark:text-red-400">{{ automation.lastError }}</p>
        </div>
        <Tag :value="t(`automations.state.${state}`)" :severity="severity[state]" />
        <Button icon="pi pi-history" text severity="secondary" :aria-label="t('automations.history')" @click="emit('history')" />
        <Button icon="pi pi-pencil" text severity="secondary" :aria-label="t('automations.edit')" @click="emit('edit')" />
        <Button icon="pi pi-trash" text severity="danger" :aria-label="t('automations.delete')" @click="emit('remove')" />
      </div>
    </template>
  </Card>
</template>
