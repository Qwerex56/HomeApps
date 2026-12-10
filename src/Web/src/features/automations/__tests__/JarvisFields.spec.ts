import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import PrimeVue from 'primevue/config'
import Checkbox from 'primevue/checkbox'
import InputText from 'primevue/inputtext'
import { i18n } from '@/shared/i18n'
import type { CatalogAction, JarvisSettings } from '../api'
import JarvisFields from '../components/JarvisFields.vue'

const action = (tool: string, readOnly: boolean, group: string) => ({ tool, title: tool, readOnly, group }) as CatalogAction
const catalog = [action('lock_set', false, 'devices'), action('sensor_read', true, 'devices'), action('core_change', false, 'core')]

const render = (modelValue: JarvisSettings) =>
  mount(JarvisFields, { props: { modelValue, catalog }, global: { plugins: [i18n, PrimeVue], stubs: { Textarea: true, Select: true } } })

describe('JarvisFields', () => {
  it('asks consent only for changing tools outside the core', () => {
    const wrapper = render({ prompt: 'x' })

    expect(wrapper.findAll('[data-tool]').map((l) => l.attributes('data-tool'))).toEqual(['lock_set'])
  })

  it('emits the chosen tools and the answer fields', async () => {
    const wrapper = render({ prompt: 'x' })

    wrapper.findComponent(Checkbox).vm.$emit('update:modelValue', true)
    const add = wrapper.findAll('button').find((b) => b.text() === i18n.global.t('automations.jarvis.addField'))!
    await add.trigger('click')
    wrapper.findComponent(InputText).vm.$emit('update:modelValue', 'reason')

    const emitted = wrapper.emitted<[JarvisSettings]>('update:modelValue')!
    expect(emitted[0]![0].allowedTools).toEqual(['lock_set'])
    expect(emitted[emitted.length - 1]![0].responseSchema).toEqual({ reason: 'string' })
  })
})
