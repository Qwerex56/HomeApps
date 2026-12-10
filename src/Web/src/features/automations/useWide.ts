import { onBeforeUnmount, ref } from 'vue'

/** A16: from 768 px the editor is a canvas, below it a list of cards. */
export function useWide() {
  const media = window.matchMedia?.('(min-width: 768px)')
  const wide = ref(media?.matches ?? true)
  const change = (event: MediaQueryListEvent) => (wide.value = event.matches)
  media?.addEventListener('change', change)
  onBeforeUnmount(() => media?.removeEventListener('change', change))
  return wide
}
