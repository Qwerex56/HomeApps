# Pomodoro (official HomeMix add-on)

A shared focus and break timer: one timer for the household (or your account), visible on its page, as a widget on
the household page, the wall tablet and "Moje aplikacje". Each person's finished sessions are counted privately.
Admins set the lengths (permission `settings.write`). The end of a focus is pushed to everyone's devices, and JARVIS
can read the timer (summary, `pomodoro_timer`), your stats (`pomodoro_stats`) and start, pause or reset the timer
(`pomodoro_start`, `pomodoro_pause`, `pomodoro_reset`) when the installer allowed it.

From 1.3.0 (HomeApps 3.1+) it announces `timer.started`, `timer.paused` and `timer.finished` (`mode`: `focus` or
`break`) on the event bus. The end is seen by an open page (the first one whose write wins), so with nothing open the
timer runs out silently.

Written with `@home-apps/vue` as the living example of docs/homemix.md, "Building one".

```bash
cd src/Web/homemix && npm install && npm run build   # the SDK and @home-apps/vue, once
cd homemix/official/pomodoro
npm install
npm run dev     # a fake HomeApps at http://localhost:5180
npm run pack    # addon.zip and its SHA-256
```
