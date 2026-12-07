import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia } from 'pinia'
import { createMemoryHistory, createRouter } from 'vue-router'
import { QueryClient, VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import { i18n } from '@/shared/i18n'
import { jarvisApi, type ChatMessage } from '../api'
import JarvisPage from '../JarvisPage.vue'

vi.stubGlobal('ResizeObserver', class { observe() {} unobserve() {} disconnect() {} })

Element.prototype.scrollTo = () => undefined

const reply = (over: Partial<ChatMessage>): ChatMessage => ({
  id: 'm1',
  role: 'Assistant',
  text: 'Gotowe',
  sentAt: '2026-12-01T10:00:00Z',
  actions: [],
  ...over,
}) as ChatMessage

async function render(messages: ChatMessage[]) {
  vi.spyOn(jarvisApi, 'conversations').mockResolvedValue([])
  vi.spyOn(jarvisApi, 'messages').mockResolvedValue(messages)
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/jarvis/:conversationId?', name: 'jarvis', component: JarvisPage, props: true }],
  })
  await router.push('/jarvis/c1')
  await router.isReady()
  const wrapper = mount(JarvisPage, {
    props: { conversationId: 'c1' },
    global: {
      plugins: [
        router,
        createPinia(),
        i18n,
        PrimeVue,
        ToastService,
        [VueQueryPlugin, { queryClient: new QueryClient({ defaultOptions: { queries: { retry: false } } }) }],
      ],
    },
  })
  await flushPromises()
  return wrapper
}

afterEach(() => vi.restoreAllMocks())

describe('JarvisPage', () => {
  it('shows the fallback note under the answer as a polite live region', async () => {
    const wrapper = await render([reply({ fallbackNote: 'Odpowiedział model serwera' })])

    const note = wrapper.find('[data-testid="fallback-note"]')
    expect(note.text()).toBe('Odpowiedział model serwera')
    expect(note.attributes('aria-live')).toBe('polite')
  })

  it('shows no note when there was no fallback', async () => {
    const wrapper = await render([reply({ fallbackNote: null })])

    expect(wrapper.find('[data-testid="fallback-note"]').exists()).toBe(false)
  })
})
