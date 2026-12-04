import { describe, expect, it } from 'vitest'
import { checkManifest } from '@home-apps/sdk'
import type { BusEvent } from '@/features/events/api'
import { fullConsent } from '../api'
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
const frame = { addonId: 'echo', listens: ['devices:device.event.button'], householdId: 'h1', userId: 'u1' }

describe('bus events of a frame', () => {
  it('passes only granted events of its own place', () => {
    expect(busFrameEvent(event, frame)).toMatchObject({ source: 'devices', data: { clicks: 1 } })
    expect(busFrameEvent(event, { ...frame, listens: [] })).toBeNull()
    expect(busFrameEvent(event, { ...frame, householdId: 'h2' })).toBeNull()
    expect(busFrameEvent(event, { ...frame, householdId: null })).toBeNull()
    expect(busFrameEvent(event, { ...frame, addonId: 'devices' })).toBeNull()
    const mine: BusEvent = { ...event, scope: 'Account', householdId: null, userId: 'u1' }
    expect(busFrameEvent(mine, { ...frame, householdId: null })).not.toBeNull()
    expect(busFrameEvent(mine, { ...frame, householdId: null, userId: 'u2' })).toBeNull()
  })

  it('consents to the declared events', () => {
    const pkg = { capabilities: [], network: [], publishes: ['heard'], listens: ['devices:device.event.button'] }
    expect(fullConsent(pkg, false)).toMatchObject({ publishes: ['heard'], listens: pkg.listens })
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
