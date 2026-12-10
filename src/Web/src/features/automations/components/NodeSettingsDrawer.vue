<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import Drawer from 'primevue/drawer'

// A16: on a phone a block's settings take the whole screen.
defineProps<{ title: string }>()
const emit = defineEmits<{ close: [] }>()
const { t } = useI18n()
</script>

<template>
  <Drawer visible position="full" :header="title || t('automations.settings')" @update:visible="emit('close')">
    <slot />
  </Drawer>
</template>
