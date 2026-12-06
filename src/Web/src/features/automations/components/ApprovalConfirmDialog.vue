<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'

// household-events 2.24: the actions that ask for a confirmation are confirmed when saving.
defineProps<{ visible: boolean; lines: string[]; busy: boolean }>()
const emit = defineEmits<{ confirm: []; cancel: [] }>()
const { t } = useI18n()
</script>

<template>
  <Dialog :visible="visible" modal :header="t('automations.confirmTitle')" class="w-full max-w-md" @update:visible="emit('cancel')">
    <p class="mb-2">{{ t('automations.confirmText') }}</p>
    <ul class="list-disc pl-5">
      <li v-for="(line, index) in lines" :key="index" class="break-words">{{ line }}</li>
    </ul>
    <template #footer>
      <Button :label="t('common.cancel')" text severity="secondary" @click="emit('cancel')" />
      <Button :label="t('automations.confirmSave')" :loading="busy" data-testid="confirm-actions" @click="emit('confirm')" />
    </template>
  </Dialog>
</template>
