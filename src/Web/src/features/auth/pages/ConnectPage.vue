<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import Card from 'primevue/card'
import Button from 'primevue/button'
import Checkbox from 'primevue/checkbox'
import InputText from 'primevue/inputtext'
import MultiSelect from 'primevue/multiselect'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import { errorMessage } from '@/api/errorMessage'
import { toProblem } from '@/api/problem'
import { appsApi, authorizationRequestFrom, webhookHostOf, type ConsentPreview, type EventConsent } from '@/features/account/appsApi'
import { householdsApi, type MyHousehold } from '@/features/households/api'

// The OAuth consent screen (jarvis-v1.md 3.1). Auth's /auth/oauth/authorize sends the browser here with the app's
// query; the router has already made the person sign in. Nothing is decided without a click.
const { t } = useI18n()
const route = useRoute()
const request = authorizationRequestFrom(route.query)

const preview = ref<ConsentPreview | null>(null)
const error = ref<string | null>(null)
const busy = ref<'allow' | 'deny' | null>(null)

// household-events 2.13: nothing about events is allowed unless ticked here.
const events = reactive({ read: false, location: false, webhook: false, account: false, households: [] as string[], host: '' })
const households = ref<MyHousehold[]>([])
const householdsError = ref<string | null>(null)
// HomeApps' own desktop app asks for the person's own audience: it reads events as the person does.
const offersEvents = computed(() => preview.value !== null && preview.value.resource !== 'homeapps')
const webhookHost = computed(() => webhookHostOf(events.host))
const incomplete = computed(() => events.webhook && !webhookHost.value)

onMounted(async () => {
  try {
    preview.value = await appsApi.preview(request)
  } catch (problem) {
    error.value = errorMessage(toProblem(problem))
    return
  }
  if (!offersEvents.value) return
  try {
    households.value = await householdsApi.mine()
  } catch (problem) {
    householdsError.value = errorMessage(toProblem(problem))
  }
})

function consent(): EventConsent {
  const any = events.read || events.webhook
  return {
    eventsRead: events.read,
    eventsWebhook: events.webhook,
    eventsLocation: any && events.location,
    eventsAccount: any && events.account,
    eventsHouseholdIds: any ? events.households : [],
    eventsWebhookHost: events.webhook ? webhookHost.value : null,
  }
}

async function decide(allow: boolean) {
  busy.value = allow ? 'allow' : 'deny'
  try {
    window.location.assign(await appsApi.decide(request, allow, allow && offersEvents.value ? consent() : undefined))
  } catch (problem) {
    error.value = errorMessage(toProblem(problem))
    busy.value = null
  }
}
</script>

<template>
  <Card>
    <template #title>{{ t('connect.title') }}</template>
    <template #content>
      <div v-if="error" class="flex flex-col gap-4">
        <Message severity="error" :closable="false">{{ error }}</Message>
        <p class="text-sm text-muted-color">{{ t('connect.errorHint') }}</p>
        <RouterLink :to="{ name: 'home' }" class="text-primary hover:underline">{{ t('connect.backHome') }}</RouterLink>
      </div>
      <div v-else-if="!preview" class="flex justify-center py-6">
        <ProgressSpinner style="width: 2.5rem; height: 2.5rem" />
      </div>
      <div v-else class="flex flex-col gap-4">
        <p class="text-lg">
          <i18n-t keypath="connect.intro" tag="span">
            <template #app>
              <strong>{{ preview.clientName }}</strong>
            </template>
          </i18n-t>
        </p>
        <div>
          <h3 class="mb-1 font-semibold">{{ t('connect.canTitle') }}</h3>
          <ul class="ml-5 list-disc text-muted-color">
            <li>{{ t('connect.can.read') }}</li>
            <li>{{ t('connect.can.apps') }}</li>
          </ul>
        </div>
        <div>
          <h3 class="mb-1 font-semibold">{{ t('connect.cannotTitle') }}</h3>
          <ul class="ml-5 list-disc text-muted-color">
            <li>{{ t('connect.cannot.password') }}</li>
            <li>{{ t('connect.cannot.core') }}</li>
          </ul>
        </div>
        <div v-if="offersEvents" class="flex flex-col gap-3">
          <h3 class="font-semibold">{{ t('connect.events.title') }}</h3>
          <label class="flex items-center gap-2">
            <Checkbox v-model="events.read" binary />
            <span>{{ t('connect.events.read') }}</span>
          </label>
          <label class="flex items-center gap-2">
            <Checkbox v-model="events.webhook" binary />
            <span>{{ t('connect.events.webhook') }}</span>
          </label>
          <div v-if="events.webhook" class="flex flex-col gap-1">
            <label for="webhook-host" class="text-sm">{{ t('connect.events.host') }}</label>
            <InputText id="webhook-host" v-model="events.host" placeholder="https://agent.example.com" :invalid="events.host.trim().length > 0 && !webhookHost" />
            <small v-if="webhookHost" class="text-muted-color">{{ t('connect.events.hostApproved', { host: webhookHost }) }}</small>
          </div>
          <template v-if="events.read || events.webhook">
            <label class="flex items-center gap-2">
              <Checkbox v-model="events.account" binary />
              <span>{{ t('connect.events.account') }}</span>
            </label>
            <Message v-if="householdsError" severity="error" :closable="false">{{ householdsError }}</Message>
            <MultiSelect
              v-else
              v-model="events.households"
              :options="households"
              option-label="name"
              option-value="id"
              :placeholder="t('connect.events.households')"
              :aria-label="t('connect.events.households')"
              display="chip"
            />
            <label class="flex items-center gap-2">
              <Checkbox v-model="events.location" binary />
              <span>{{ t('connect.events.location') }}</span>
            </label>
          </template>
        </div>
        <Message severity="secondary" :closable="false">
          {{ t('connect.unverified', { app: preview?.clientName, host: preview?.redirectHost }) }}
        </Message>
        <p class="text-sm text-muted-color">{{ t('connect.revokeHint') }}</p>
        <div class="flex flex-col gap-2 sm:flex-row-reverse">
          <Button
            :label="t('connect.allow')"
            class="flex-1"
            :loading="busy === 'allow'"
            :disabled="busy !== null || incomplete"
            @click="decide(true)"
          />
          <Button
            :label="t('connect.deny')"
            severity="secondary"
            text
            class="flex-1"
            :loading="busy === 'deny'"
            :disabled="busy !== null"
            @click="decide(false)"
          />
        </div>
      </div>
    </template>
  </Card>
</template>
