import type { EventName, Events } from '@home-apps/sdk'
import type { BusEvent } from '@/features/events/api'
import type { MixEvent } from './realtime'

/** What a frame of this installation hears of a realtime event, or null when it is not its own. */
export function frameEvent(
  event: MixEvent,
  frame: { installationId: string; householdId: string | null },
): { name: EventName; data: Events[EventName] } | 'permissions' | null {
  switch (event.event) {
    case 'data.changed': {
      if (event.data.installationId !== frame.installationId) return null
      const { scope, collection, key, by } = event.data
      return { name: 'data.changed', data: { scope, collection, key, by } }
    }
    case 'installation.changed': {
      if (event.data.installationId !== frame.installationId || event.data.change === 'installed') return null
      const { change, version } = event.data
      return { name: 'installation.changed', data: { change, version } }
    }
    case 'notification': {
      if (event.data.installationId !== frame.installationId) return null
      const { title, body, path, tag } = event.data
      return { name: 'notification', data: { title, body, path, tag } }
    }
    case 'board.changed':
      // The household's layout is the app's own business.
      return null
    case 'permissions.changed':
      // The new permissions are asked for by the host before the frame hears about them.
      return event.data.householdId === frame.householdId ? 'permissions' : null
  }
}

/**
 * What a frame hears of the event bus (household-events 2.10): only what its installation was granted to listen to, in
 * its own household or account, and never its own add-on's events. The stream already holds only what the person may see.
 */
export function busFrameEvent(
  event: BusEvent,
  frame: {
    addonId: string
    listens: readonly string[]
    targetKind: string
    targetId: string
    householdId: string | null
    userId: string
  },
): Events['bus.event'] | null {
  // The installation's target decides the place, never what the page happens to know of the household yet.
  const inScope =
    frame.targetKind === 'Household'
      ? event.scope === 'Household' && event.householdId === frame.targetId && frame.householdId === frame.targetId
      : event.scope === 'Account' && event.userId === frame.targetId && frame.userId === frame.targetId
  if (!inScope || event.source === frame.addonId || !frame.listens.includes(`${event.source}:${event.type}`)) return null
  const { id, source, type, summary, data, occurredAt } = event
  return { id: id ?? null, source, type, summary, data, at: occurredAt }
}
