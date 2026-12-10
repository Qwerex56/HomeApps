<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import InputNumber from 'primevue/inputnumber'
import InputText from 'primevue/inputtext'
import MultiSelect from 'primevue/multiselect'
import Select from 'primevue/select'
import type { ScheduleSettings, Weekday } from '../api'

// automations 2.10: every day, chosen weekdays, or every N minutes or hours (at least 5 minutes).
const model = defineModel<ScheduleSettings>({ required: true })
const { t } = useI18n()

const modes = computed(() => (['daily', 'weekly', 'interval'] as const).map((value) => ({ value, label: t(`automations.schedule.${value}`) })))
const days = computed(() =>
  (['mon', 'tue', 'wed', 'thu', 'fri', 'sat', 'sun'] as Weekday[]).map((value) => ({ value, label: t(`automations.days.${value}`) })),
)

function change(patch: Partial<ScheduleSettings>) {
  model.value = { ...model.value, ...patch }
}

function mode(value: ScheduleSettings['mode']) {
  model.value =
    value === 'interval'
      ? { mode: value, everyMinutes: 60 }
      : { mode: value, time: model.value.time ?? '08:00', days: value === 'weekly' ? ['mon'] : undefined }
}
</script>

<template>
  <div class="flex flex-wrap items-center gap-2">
    <Select :model-value="model.mode" :options="modes" option-label="label" option-value="value" :aria-label="t('automations.schedule.mode')" @update:model-value="mode" />
    <template v-if="model.mode === 'interval'">
      <InputNumber :model-value="model.everyMinutes ?? null" :min="5" :max="10080" :aria-label="t('automations.schedule.minutes')" @update:model-value="(v: number) => change({ everyMinutes: v })" />
      <span class="text-sm">{{ t('automations.schedule.minutes') }}</span>
    </template>
    <template v-else>
      <MultiSelect
        v-if="model.mode === 'weekly'"
        :model-value="model.days ?? []"
        :options="days"
        option-label="label"
        option-value="value"
        :placeholder="t('automations.schedule.days')"
        @update:model-value="(v: Weekday[]) => change({ days: v })"
      />
      <InputText :model-value="model.time ?? ''" type="time" :aria-label="t('automations.schedule.time')" @update:model-value="(v) => change({ time: v })" />
    </template>
  </div>
</template>
