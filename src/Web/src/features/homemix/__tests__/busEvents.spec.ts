import { describe, expect, it } from 'vitest'
import { shallowMount } from '@vue/test-utils'
import { checkManifest } from '@home-apps/sdk'
import type { BusEvent } from '@/features/events/api'
import { i18n } from '@/shared/i18n'
import { fullConsent, type Package } from '../api'
import ConsentPanel from '../ConsentPanel.vue'
import { busFrameEvent } from '../frameEvents'

const event: BusEvent = {
  id: 'e1',
  scope: 'Household',
  householdId: 'h1',
  userId: null,
  source: 'devices',
  type: 'device.event.button',
  summary: 'Przycisk',
  visibility: 'Member',
  isLocation: false,
  occurredAt: '2026-12-04T12:00:00Z',
  data: { clicks: 1 },
}
const frame = {
  addonId: 'echo',
  listens: ['devices:device.event.button'],
  targetKind: 'Household',
  targetId: 'h1',
  householdId: 'h1',
  userId: 'u1',
}

describe('bus events of a frame', () => {
  it('passes only granted events of its own place', () => {
    expect(busFrameEvent(event, frame)).toMatchObject({ source: 'devices', data: { clicks: 1 } })
    expect(busFrameEvent(event, { ...frame, listens: [] })).toBeNull()
    expect(busFrameEvent(event, { ...frame, householdId: 'h2' })).toBeNull()
    expect(busFrameEvent(event, { ...frame, householdId: null })).toBeNull()
    expect(busFrameEvent(event, { ...frame, addonId: 'devices' })).toBeNull()
    const mine: BusEvent = { ...event, scope: 'Account', householdId: null, userId: 'u1' }
    expect(busFrameEvent(mine, frame)).toBeNull()
    expect(busFrameEvent(mine, { ...frame, householdId: null })).toBeNull()
    const account = { ...frame, targetKind: 'User', targetId: 'u1', householdId: null }
    expect(busFrameEvent(mine, account)).not.toBeNull()
    expect(busFrameEvent(mine, { ...account, userId: 'u2' })).toBeNull()
    expect(busFrameEvent(event, account)).toBeNull()
  })

  it('consents to the declared events', () => {
    const pkg = { capabilities: [], network: [], publishes: ['heard'], listens: ['devices:device.event.button'] }
    expect(fullConsent(pkg, false)).toMatchObject({ publishes: ['heard'], listens: pkg.listens })
  })

  it('shows the announced and heard events on the consent screen', () => {
    const consent = (publishes: string[], listens: string[]) => {
      const pkg = { name: { pl: 'Echo' }, version: '1.0.0', capabilities: [], network: [], publishes, listens }
      return shallowMount(ConsentPanel, { props: { pkg: pkg as unknown as Package }, global: { plugins: [i18n] } }).text()
    }

    const shown = consent(['heard'], ['devices:device.event.button'])
    for (const text of ['Ogłasza zdarzenia:', 'heard', 'Słucha zdarzeń:', 'devices:device.event.button']) {
      expect(shown).toContain(text)
    }
    const none = consent([], [])
    expect(none).not.toContain('Ogłasza zdarzenia:')
    expect(none).not.toContain('Słucha zdarzeń:')
  })

  it('checks events and bus triggers like the server', () => {
    const manifest = {
      homemixVersion: 1,
      id: 'echo',
      version: '1.0.0',
      requires: { homeApps: '2.3.0' },
      name: { pl: 'Echo' },
      entry: 'index.html',
      events: { publishes: [{ type: 'heard', title: { pl: 'Usłyszano' } }], listens: ['devices:device.event.button'] },
      triggers: [{ on: 'bus', source: 'devices', type: 'device.event.button', script: 'triggers/heard.js' }],
    }
    expect(checkManifest(manifest)).toEqual([])
    expect(checkManifest({ ...manifest, events: { listens: ['nope'] } }).length).toBeGreaterThan(0)
  })
})
