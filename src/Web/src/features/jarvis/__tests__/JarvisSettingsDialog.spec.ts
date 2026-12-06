import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { VueQueryPlugin } from '@tanstack/vue-query'
import PrimeVue from 'primevue/config'
import ToastService from 'primevue/toastservice'
import { i18n } from '@/shared/i18n'
import { jarvisApi } from '../api'
import JarvisSettingsDialog from '../JarvisSettingsDialog.vue'

afterEach(() => {
  vi.restoreAllMocks()
  document.body.innerHTML = ''
})

function render() {
  return mount(JarvisSettingsDialog, {
    props: { visible: true },
    attachTo: document.body,
    global: { plugins: [i18n, PrimeVue, ToastService, VueQueryPlugin] },
  })
}

describe('JARVIS settings: tools without asking', () => {
  it('lists the remembered tools and removes one', async () => {
    vi.spyOn(jarvisApi, 'preApprovedTools').mockResolvedValue([{ toolName: 'devboard_entry_move', createdAt: '2026-11-29T10:00:00Z' }])
    const remove = vi.spyOn(jarvisApi, 'removePreApprovedTool').mockResolvedValue()
    render()
    await flushPromises()

    expect(document.body.textContent).toContain('devboard_entry_move')
    document.body.querySelector<HTMLButtonElement>('[data-testid="jarvis-preapproved-list"] button')!.click()
    await flushPromises()

    expect(remove).toHaveBeenCalledWith('devboard_entry_move')
  })

  it('says so when nothing is remembered', async () => {
    vi.spyOn(jarvisApi, 'preApprovedTools').mockResolvedValue([])
    render()
    await flushPromises()

    expect(document.body.querySelector('[data-testid="jarvis-preapproved-empty"]')).not.toBeNull()
  })
})
