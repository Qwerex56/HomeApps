import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, shallowMount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { ref, type Component } from 'vue'
import { useSessionStore } from '@/features/auth/session'
import { i18n } from '@/shared/i18n'
import WallPage from '../WallPage.vue'
import WallMixPage from '../WallMixPage.vue'

vi.mock('@/features/households/useCurrentHousehold', () => ({
  useCurrentHousehold: () => ({ current: ref(undefined), isPending: ref(false) }),
}))
vi.mock('@/features/widgets/board', () => ({ useHouseholdBoard: () => ({ cells: ref([]), byKey: ref(new Map()) }) }))
vi.mock('@/features/homemix/realtime', () => ({ useMixRealtime: () => undefined }))
vi.mock('@/features/homemix/api', () => ({
  useInstallations: () => ({ data: ref([]), isPending: ref(false), error: ref(null) }),
}))

const pages: [string, Component, Record<string, unknown>][] = [
  ['/wall', WallPage, {}],
  ['/wall/mix', WallMixPage, { addon: 'a' }],
]

describe('the wall and the live stream', () => {
  const requests: { url: string; signal: AbortSignal }[] = []

  beforeEach(() => {
    vi.useFakeTimers()
    setActivePinia(createPinia())
    requests.length = 0
    useSessionStore().accessToken = `x.${btoa(JSON.stringify({ sub: 'u1' }))}.x`
    vi.stubGlobal('fetch', (url: string, init: RequestInit) => {
      requests.push({ url, signal: init.signal! })
      // Open until aborted, with nothing to say.
      return Promise.resolve(new Response(new ReadableStream()))
    })
  })

  afterEach(() => {
    vi.useRealTimers()
    vi.unstubAllGlobals()
  })

  it.each(pages)('%s opens the event stream on mount and closes it after leaving', async (_, page, props) => {
    const wrapper = shallowMount(page, { props, global: { plugins: [i18n] } })
    await flushPromises()

    expect(requests.map((r) => r.url)).toEqual(['/jarvis/api/v1/events/stream'])
    expect(requests[0]!.signal.aborted).toBe(false)

    wrapper.unmount()
    // Kept over a route change, then closed.
    await vi.advanceTimersByTimeAsync(5000)
    expect(requests[0]!.signal.aborted).toBe(true)
  })
})
