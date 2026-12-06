import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import PrimeVue from 'primevue/config'
import { i18n } from '@/shared/i18n'
import { appsApi } from '@/features/account/appsApi'
import { householdsApi } from '@/features/households/api'
import ConnectPage from '../pages/ConnectPage.vue'

vi.stubGlobal('matchMedia', () => ({ matches: false, addEventListener() {}, removeEventListener() {} }))
vi.mock('vue-router', () => ({ useRoute: () => ({ query: {} }), RouterLink: { template: '<a><slot /></a>' } }))
afterEach(() => vi.restoreAllMocks())

async function page(resource: string) {
  vi.spyOn(appsApi, 'preview').mockResolvedValue({ clientId: 'app', clientName: 'Agent', redirectHost: 'localhost', resource })
  vi.spyOn(householdsApi, 'mine').mockResolvedValue([])
  const wrapper = mount(ConnectPage, { global: { plugins: [i18n, PrimeVue] } })
  await flushPromises()
  return wrapper
}

// household-events 2.13: nothing about events is allowed unless ticked, and a webhook needs its host.
describe('event consent on /connect', () => {
  it('asks for a webhook host before allowing, without flagging an untouched field', async () => {
    const wrapper = await page('https://app.test/jarvis/mcp')
    const allow = () => wrapper.findAll('button').find((b) => b.text() === 'Zezwól')!

    await wrapper.findAll('input[type="checkbox"]')[1]!.setValue(true)

    const host = wrapper.get('#webhook-host')
    expect(host.classes()).not.toContain('p-invalid')
    expect(allow().attributes('disabled')).toBeDefined()
    await host.setValue('http://agent.example.com')
    expect(host.classes()).toContain('p-invalid')
    await host.setValue('https://agent.example.com/hook')
    expect(allow().attributes('disabled')).toBeUndefined()
  })

  it('sends nothing allowed when nothing is ticked', async () => {
    const decide = vi.spyOn(appsApi, 'decide').mockResolvedValue('#done')
    const wrapper = await page('https://app.test/jarvis/mcp')

    await wrapper.findAll('button').find((b) => b.text() === 'Zezwól')!.trigger('click')
    await flushPromises()

    expect(decide.mock.calls[0]![2]).toMatchObject({ eventsRead: false, eventsWebhook: false, eventsHouseholdIds: [] })
  })

  it('offers no events to HomeApps own audience', async () => {
    const wrapper = await page('homeapps')

    expect(wrapper.findAll('input[type="checkbox"]')).toHaveLength(0)
  })
})
