<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { useToast } from 'primevue/usetoast'
import Button from 'primevue/button'
import Dialog from 'primevue/dialog'
import Message from 'primevue/message'
import Skeleton from 'primevue/skeleton'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { jarvisApi, jarvisKeys } from './api'

// Spec 2.13: the tools JARVIS runs without asking; removing one makes him ask again. Only the person can change this list.
const visible = defineModel<boolean>('visible', { required: true })

const { t } = useI18n()
const toast = useToast()
const queryClient = useQueryClient()

const { data: tools, isPending, error } = useQuery({
  queryKey: jarvisKeys.preApproved,
  queryFn: () => jarvisApi.preApprovedTools(),
  enabled: visible,
})

const remove = useMutation({
  mutationFn: (tool: string) => jarvisApi.removePreApprovedTool(tool),
  onSuccess: () => queryClient.invalidateQueries({ queryKey: jarvisKeys.preApproved }),
  onError: () => toast.add({ severity: 'error', summary: t('jarvis.settings.removeFailed'), life: 6000 }),
})
</script>

<template>
  <Dialog v-model:visible="visible" modal :header="t('jarvis.settings.title')" class="w-full max-w-lg">
    <h2 class="mb-2 text-sm font-semibold">{{ t('jarvis.settings.preApproved') }}</h2>
    <Message v-if="error" severity="error" :closable="false">{{ errorMessage(toProblem(error)) }}</Message>
    <Skeleton v-else-if="isPending" height="3rem" />
    <p v-else-if="!tools?.length" class="text-sm text-muted-color" data-testid="jarvis-preapproved-empty">
      {{ t('jarvis.settings.emptyPreApproved') }}
    </p>
    <ul v-else class="flex flex-col gap-1" data-testid="jarvis-preapproved-list">
      <li v-for="tool in tools" :key="tool.toolName" class="flex items-center gap-2">
        <span class="flex-1 truncate font-mono text-sm">{{ tool.toolName }}</span>
        <Button
          icon="pi pi-trash"
          severity="secondary"
          text
          rounded
          :aria-label="t('jarvis.settings.remove', { tool: tool.toolName })"
          :loading="remove.isPending.value && remove.variables.value === tool.toolName"
          @click="remove.mutate(tool.toolName)"
        />
      </li>
    </ul>
  </Dialog>
</template>
