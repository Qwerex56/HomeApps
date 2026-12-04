<script setup lang="ts">
import { RouterLink, RouterView, useRoute } from 'vue-router'
import { useI18n } from 'vue-i18n'
import Message from 'primevue/message'
import ColorSchemeToggle from '@/shared/components/ColorSchemeToggle.vue'
import { useMyAccount } from '@/features/account/api'
import { useEventBusStream } from '@/features/events/useEventBusStream'
import { useMixRealtime } from '@/features/homemix/realtime'
import QuickLinks from '@/features/homemix/QuickLinks.vue'
import NotificationBell from '@/features/notifications/NotificationBell.vue'
import UserMenu from './UserMenu.vue'

const { t } = useI18n()
const { pending } = useMyAccount()
// HomeMix realtime while signed in: notifications of add-ons show as toasts on any page (docs/homemix.md, "RealTime").
useMixRealtime()
// The one live connection to the event bus (household-events 2.11).
useEventBusStream()

// The main bar (2.4.1, U1): my account and administration live in the account menu, the store stands on the right.
const links = [
  // "Domy" is the home page and stays lit inside a household (/homes/...).
  { to: { name: 'home' }, label: 'app.households', icon: 'pi pi-home', exact: true },
  { to: { name: 'my-apps' }, label: 'app.apps', icon: 'pi pi-th-large' },
  { to: { name: 'jarvis' }, label: 'app.jarvis', icon: 'pi pi-sparkles' },
]
const route = useRoute()
const inHousehold = (link: { to: { name: string } }) => link.to.name === 'home' && route.path.startsWith('/homes/')
const store = { to: { name: 'store' }, label: 'app.store', icon: 'pi pi-shop', exact: false }
</script>

<template>
  <div class="flex min-h-dvh flex-col">
    <header
      class="sticky top-0 z-10 border-b border-surface-200 bg-surface-0/90 backdrop-blur dark:border-surface-800 dark:bg-surface-900/90"
    >
      <div class="mx-auto flex h-14 max-w-6xl items-center gap-2 px-4 sm:gap-4">
        <RouterLink :to="{ name: 'home' }" class="flex shrink-0 items-center gap-2 font-semibold text-primary">
          <i class="pi pi-home text-xl" aria-hidden="true" />
          <span class="hidden md:inline">{{ t('app.name') }}</span>
        </RouterLink>
        <nav :aria-label="t('app.menu')" class="hidden flex-1 items-center gap-1 overflow-x-auto sm:flex">
          <RouterLink
            v-for="link in links"
            :key="link.label"
            :to="link.to"
            class="flex items-center gap-2 rounded-md px-3 py-2 text-sm whitespace-nowrap text-muted-color hover:bg-emphasis"
            :class="{ '!text-primary bg-highlight': inHousehold(link) }"
            :active-class="link.exact ? '' : '!text-primary bg-highlight'"
            exact-active-class="!text-primary bg-highlight"
          >
            <i :class="link.icon" aria-hidden="true" />
            <span>{{ t(link.label) }}</span>
          </RouterLink>
        </nav>
        <div class="flex min-w-0 flex-1 sm:hidden" />
        <div class="flex shrink-0 items-center gap-1">
          <RouterLink
            :to="store.to"
            class="hidden items-center gap-2 rounded-md px-3 py-2 text-sm whitespace-nowrap text-muted-color hover:bg-emphasis sm:flex"
            active-class="!text-primary bg-highlight"
          >
            <i :class="store.icon" aria-hidden="true" />
            <span>{{ t(store.label) }}</span>
          </RouterLink>
          <ColorSchemeToggle />
          <NotificationBell />
          <UserMenu />
        </div>
      </div>
      <QuickLinks class="border-t border-surface-200 dark:border-surface-800" />
    </header>
    <main
      class="mx-auto w-full max-w-6xl flex-1 px-4 py-6 pb-[calc(5rem+env(safe-area-inset-bottom))] sm:pb-[calc(1.5rem+env(safe-area-inset-bottom))]"
    >
      <!-- Right after sign-up Accounts needs a moment to create the account (user.pending). -->
      <Message v-if="pending" severity="info" :closable="false" class="mb-4">{{ t('errors.user.pending') }}</Message>
      <RouterView />
    </main>
    <!-- On a phone the menu is a tab bar at the bottom, within reach of the thumb (also as an installed PWA). -->
    <nav
      :aria-label="t('app.menu')"
      class="fixed inset-x-0 bottom-0 z-10 flex border-t border-surface-200 bg-surface-0/95 pb-[env(safe-area-inset-bottom)] backdrop-blur sm:hidden dark:border-surface-800 dark:bg-surface-900/95"
    >
      <RouterLink
        v-for="link in [...links, store]"
        :key="link.label"
        :to="link.to"
        class="flex flex-1 flex-col items-center gap-1 py-2 text-xs text-muted-color"
        :class="{ '!text-primary': inHousehold(link) }"
        :active-class="link.exact ? '' : '!text-primary'"
        exact-active-class="!text-primary"
      >
        <i :class="link.icon" class="text-lg" aria-hidden="true" />
        <span class="max-w-full truncate px-1">{{ t(link.label) }}</span>
      </RouterLink>
    </nav>
  </div>
</template>
