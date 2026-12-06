import { onBeforeUnmount, onMounted, watch } from 'vue'
import { useSessionStore } from '@/features/auth/session'
import type { BusEvent } from './api'
import { connectEventStreamOnce, EventStreamHttpError } from './stream'

export type BusEventListener = (type: 'bus_event' | 'device_state', event: BusEvent) => void

type Session = ReturnType<typeof useSessionStore>

/** A pause before connecting again, both after the server ended the stream and after a failure. */
export const RECONNECT_MS = 3000
/** A route change unmounts one holder and mounts the next: the connection is kept over that gap. */
const STOP_MS = 5000

// One connection per tab, whoever holds it (the app's layout, the wall).
const holders = new Set<{ listener?: BusEventListener }>()
let session: Session | null = null
let controller: AbortController | null = null
let reconnectTimer: ReturnType<typeof setTimeout> | undefined
let stopTimer: ReturnType<typeof setTimeout> | undefined
let owner: string | null = null
let lastEventId: string | null = null
let refused = false

function stop() {
  clearTimeout(reconnectTimer)
  controller?.abort()
  controller = null
}

function start() {
  const current = session
  if (!current || controller || refused || holders.size === 0 || document.visibilityState === 'hidden') return
  const person = current.claims?.sub ?? null
  if (!person) return
  if (person !== owner) {
    owner = person
    lastEventId = null
  }

  clearTimeout(reconnectTimer)
  const mine = new AbortController()
  controller = mine
  const again = () => {
    if (controller !== mine) return
    controller = null
    reconnectTimer = setTimeout(start, RECONNECT_MS)
  }
  connectEventStreamOnce({
    lastEventId,
    accessToken: () => current.accessToken,
    refresh: () => current.refresh(),
    signal: mine.signal,
    onEvent(event) {
      if (mine.signal.aborted) return
      // The first ping of a stream opened without a cursor carries one, so a break before any event loses nothing.
      if (event.id) lastEventId = event.id
      if (event.type === 'ping') return
      for (const holder of holders) holder.listener?.(event.type, event.data)
    },
  }).then(again, (error: unknown) => {
    if (controller === mine && error instanceof EventStreamHttpError && error.status === 403) refused = true
    again()
  })
}

function onVisibilityChange() {
  if (document.visibilityState === 'hidden') stop()
  else start()
}

/**
 * Keeps the app's one live connection to the event bus while this component is mounted (call in setup) and the tab is
 * visible; after a break it catches up from the last event seen. `listener` gets every event; the caller filters.
 */
export function useEventBusStream(listener?: BusEventListener) {
  const mySession = useSessionStore()
  const holder = { listener }

  watch(
    () => mySession.claims?.sub,
    () => {
      if (!holders.has(holder)) return
      stop()
      refused = false
      start()
    },
  )

  onMounted(() => {
    clearTimeout(stopTimer)
    session = mySession
    if (holders.size === 0) document.addEventListener('visibilitychange', onVisibilityChange)
    holders.add(holder)
    start()
  })

  onBeforeUnmount(() => {
    holders.delete(holder)
    if (holders.size > 0) return
    document.removeEventListener('visibilitychange', onVisibilityChange)
    stopTimer = setTimeout(() => {
      stop()
      refused = false
    }, STOP_MS)
  })
}
