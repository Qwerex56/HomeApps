// Server-Sent Events reader for /jarvis/api/v1/events/stream over fetch + ReadableStream with Bearer header and
// Last-Event-ID catch-up. No external library and no Pinia: the caller supplies accessToken() and refresh().
import type { BusEvent } from './api'

export type EventStreamEvent = { type: 'ping'; id?: string } | { type: 'bus_event' | 'device_state'; id?: string; data: BusEvent }

export class EventStreamHttpError extends Error {
  constructor(readonly status: number) {
    super(`Event stream failed with status ${status}`)
  }
}

export function parseEventBlock(block: string): EventStreamEvent | null {
  let event = 'message'
  let id: string | undefined
  const dataLines: string[] = []
  for (const line of block.split('\n')) {
    if (line.startsWith('event:')) event = line.slice(6).trim()
    else if (line.startsWith('id:')) id = line.slice(3).trim() || undefined
    else if (line.startsWith('data:')) dataLines.push(line.slice(5).replace(/^ /, ''))
  }
  if (event === 'ping') return { type: 'ping', id }
  if ((event !== 'bus_event' && event !== 'device_state') || dataLines.length === 0) return null
  try {
    const data: unknown = JSON.parse(dataLines.join('\n'))
    return data && typeof data === 'object' ? { type: event, id, data: data as BusEvent } : null
  } catch {
    return null
  }
}

/** Parses SSE blocks from a ReadableStream of bytes; handles arbitrary chunk boundaries and CRLF. */
export async function* readEventStream(body: ReadableStream<Uint8Array>): AsyncGenerator<EventStreamEvent> {
  const reader = body.getReader()
  const decoder = new TextDecoder()
  let buffer = ''
  try {
    for (;;) {
      const { value, done } = await reader.read()
      buffer = (buffer + decoder.decode(value, { stream: !done })).replace(/\r\n/g, '\n')
      let end: number
      while ((end = buffer.indexOf('\n\n')) >= 0) {
        const parsed = parseEventBlock(buffer.slice(0, end))
        buffer = buffer.slice(end + 2)
        if (parsed) yield parsed
      }
      // A block cut off by the end of the stream is dropped: the catch-up brings it again.
      if (done) return
    }
  } finally {
    reader.releaseLock()
  }
}

export interface ConnectEventStreamOptions {
  lastEventId?: string | null
  accessToken: () => string | null
  refresh: () => Promise<string | null>
  signal: AbortSignal
  fetchImpl?: typeof fetch
  onEvent: (event: EventStreamEvent) => void
}

/**
 * Opens one request to the live stream (refreshing the token once on 401) and forwards every event until the server
 * closes it or `signal` aborts.
 */
export async function connectEventStreamOnce(options: ConnectEventStreamOptions): Promise<void> {
  const fetchFn = options.fetchImpl ?? fetch
  const open = (token: string | null) =>
    fetchFn('/jarvis/api/v1/events/stream', {
      method: 'GET',
      headers: {
        Accept: 'text/event-stream',
        ...(token ? { Authorization: `Bearer ${token}` } : {}),
        ...(options.lastEventId ? { 'Last-Event-ID': options.lastEventId } : {}),
      },
      signal: options.signal,
    })

  let response = await open(options.accessToken())
  if (response.status === 401 && !options.signal.aborted) {
    const refreshed = await options.refresh()
    if (refreshed) response = await open(refreshed)
  }
  if (!response.ok || !response.body) throw new EventStreamHttpError(response.status)

  for await (const event of readEventStream(response.body)) {
    if (options.signal.aborted) return
    options.onEvent(event)
  }
}
