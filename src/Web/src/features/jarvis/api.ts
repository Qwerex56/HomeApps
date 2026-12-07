import { http } from '@/api/http'
import type { components } from '@/api/types/jarvis'
import { useSessionStore } from '@/features/auth/session'

// JARVIS in the app (docs/jarvis.md): the person's own conversations, answered live over server-sent events.

type Schemas = components['schemas']
export type Conversation = Schemas['ConversationView']
// model and fallbackNote until `npm run api:types` is rerun against the server.
export type ChatMessage = Schemas['MessageView'] & { model?: string | null; fallbackNote?: string | null }
export type Action = Schemas['ActionView']
export type ActionStatus = Schemas['ToolCallStatus']

/** A tool the person let JARVIS run without asking ("Narzędzia bez pytania"). */
export interface PreApprovedTool {
  toolName: string
  createdAt: string
}

export const jarvisKeys = {
  conversations: ['jarvis', 'conversations'] as const,
  search: (q: string) => ['jarvis', 'conversations', 'search', q] as const,
  preApproved: ['jarvis', 'preapproved-tools'] as const,
  messages: (id: string) => ['jarvis', 'conversations', id, 'messages'] as const,
}

/** What arrives while JARVIS answers: pieces of text and card lines, then the kept message. */
export interface AnswerHandlers {
  text: (piece: string) => void
  action: (action: Action) => void
}

/** An error event of the stream, shaped like a problem's code for errorMessage(). */
export class AnswerError extends Error {
  constructor(public readonly code: string) {
    super(code)
  }
}

export const jarvisApi = {
  /** q: a phrase in the title or in any message (at most 100 characters). */
  async conversations(q?: string) {
    return (await http.get<Conversation[]>('/jarvis/api/v1/conversations', { params: q ? { q } : {} })).data
  },

  /** 1-80 characters; 400 jarvis.conversation_title_invalid otherwise. */
  async rename(id: string, title: string) {
    await http.patch(`/jarvis/api/v1/conversations/${id}/title`, { title })
  },

  async start() {
    return (await http.post<Conversation>('/jarvis/api/v1/conversations', { title: null })).data
  },

  async remove(id: string) {
    await http.delete(`/jarvis/api/v1/conversations/${id}`)
  },

  async messages(id: string) {
    return (await http.get<ChatMessage[]>(`/jarvis/api/v1/conversations/${id}/messages`)).data
  },

  async decide(actionId: string, approve: boolean, remember: boolean = false) {
    return (await http.post<Action>(`/jarvis/api/v1/confirmations/${actionId}`, { approve, remember })).data
  },

  async preApprovedTools() {
    return (await http.get<PreApprovedTool[]>('/jarvis/api/v1/preapproved-tools')).data
  },

  async removePreApprovedTool(tool: string) {
    await http.delete(`/jarvis/api/v1/preapproved-tools/${encodeURIComponent(tool)}`)
  },

  /**
   * Sends a message and reads the answer as it comes. fetch, not EventSource: the request is a POST with a body and
   * the access token, and an expired token is refreshed once like in http.ts.
   */
  async send(id: string, text: string, householdId: string | null, on: AnswerHandlers, signal?: AbortSignal) {
    const session = useSessionStore()
    const post = (token: string | null) =>
      fetch(`/jarvis/api/v1/conversations/${id}/messages`, {
        method: 'POST',
        headers: {
          'Content-Type': 'application/json',
          Accept: 'text/event-stream',
          ...(token ? { Authorization: `Bearer ${token}` } : {}),
        },
        body: JSON.stringify({ text, householdId }),
        signal,
      })

    let response = await post(session.accessToken)
    if (response.status === 401) {
      response = await post(await session.refresh())
    }
    if (!response.ok || !response.body) {
      throw new AnswerError(response.status === 0 ? 'network' : 'unknown')
    }

    let message: ChatMessage | null = null
    for await (const event of readEvents(response.body)) {
      if (event.event === 'text') on.text(event.data as string)
      else if (event.event === 'action') on.action(event.data as Action)
      else if (event.event === 'message') message = event.data as ChatMessage
      else if (event.event === 'error') throw new AnswerError((event.data as { code?: string }).code ?? 'unknown')
    }
    if (!message) {
      throw new AnswerError('network')
    }
    return message
  },
}

export interface StreamEvent {
  event: string
  data: unknown
}

/** Server-sent events from a body: blocks split by a blank line, data as JSON (a text piece is a JSON string). */
export async function* readEvents(body: ReadableStream<Uint8Array>): AsyncGenerator<StreamEvent> {
  const reader = body.getReader()
  const decoder = new TextDecoder()
  let buffer = ''
  for (;;) {
    const { value, done } = await reader.read()
    buffer = (buffer + decoder.decode(value, { stream: !done })).replace(/\r\n/g, '\n')
    let end: number
    while ((end = buffer.indexOf('\n\n')) >= 0) {
      const parsed = parseBlock(buffer.slice(0, end))
      buffer = buffer.slice(end + 2)
      if (parsed) yield parsed
    }
    if (done) {
      const parsed = parseBlock(buffer)
      if (parsed) yield parsed
      return
    }
  }
}

function parseBlock(block: string): StreamEvent | null {
  let event = 'message'
  const data: string[] = []
  for (const line of block.split('\n')) {
    if (line.startsWith('event:')) event = line.slice(6).trim()
    else if (line.startsWith('data:')) data.push(line.slice(5).replace(/^ /, ''))
  }
  if (data.length === 0) return null
  const raw = data.join('\n')
  try {
    return { event, data: JSON.parse(raw) }
  } catch {
    return { event, data: raw }
  }
}
