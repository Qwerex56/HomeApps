# C3 Power Lab: power modes of an ESP32-C3 weather board

Test app: `firmware/tests/c3-power-lab/` (reuses the `homeapps-device` component, no fork). It sends random
`temperature`, `humidity`, `pressure` (hPa) and `battery` (a random walk, each reading close to the last) plus its `mode`
as a `weather` + `power` device. The report interval is the control `interval_s` (10 s up to `POWERLAB_PERIOD_S`, which is
also the heartbeat; default 60). A member changes it in the app: a connected board applies it at once, a deep sleep board
gets it in the answer to its next report and reports the new value one wake later (then the app stops showing "waiting").
NVS encryption is off in `sdkconfig.defaults` (turning it on burns an eFuse key block on the first flash). The server accepts `pressure` (see `docs/device-capabilities.md`).
Wi-Fi transmit power is limited to 8.5 dBm (`HOMEAPPS_WIFI_MAX_TX_POWER=34`) because of the SuperMini's antenna; note it next to any current measurement.
Status: built with ESP-IDF 6.0.2 and run on an ESP32-C3 SuperMini (2026-12-07); CI builds it on `esp32c3` with 5.4.

## Modes

Pick one in `idf.py menuconfig` -> "C3 Power Lab" -> "Power mode":

| Mode | Behaviour |
| --- | --- |
| Deep sleep with report | Sleepy device: wakes, connects, one `POST /devices/report`, deep sleep for `interval_s`. |
| Light sleep | Always connected, `WIFI_PS_MAX_MODEM` and automatic light sleep (`esp_pm_configure`, 40-160 MHz). |
| Modem sleep | Always connected (`/devices/link`), `WIFI_PS_MIN_MODEM`, a report every period. |
| No power saving | Always connected, `WIFI_PS_NONE`, a report every period. |

The serial log prints `report OK|FAIL cycle=<n> mode=<m> interval_s=<s> rssi=<dBm> wake_to_send_ms=<n>` for every cycle.

## Measurement log

Every report also sends the event `cycle` (`n`, `mode`, `interval_s`, `ready_ms` from wake to ready to send,
`prev_cycle_ms` the whole previous cycle including the send, `failed_before`, `rssi`), and every start that is not a deep
sleep wake sends `boot` (`reason`: `power_on`, `brownout`, `panic`, `watchdog`, `restart`). Export them to CSV with a
member's token:

```bash
HOMEAPPS_TOKEN=... python3 scripts/devices-export-events.py https://app.localhost <deviceId> --insecure > cycles.csv
```

stderr prints the counts, the gaps longer than 2.5 intervals and the median / p95 of `prev_cycle_ms`.

## Metrics table

First run, 2026-12-07: ESP32-C3 SuperMini, power lab 0.3.0, TX power 8.5 dBm, period 60 s, one hour per mode, local dev
through a TLS proxy (TOFU), same board, router and distance. Numbers from the `cycle`/`boot` events and the server.

| Metric | Deep sleep | Light sleep | Modem sleep | No saving |
| --- | --- | --- | --- | --- |
| Reports received / expected | 58 / 58 | 58 / 58 | 78 / 78 (77 min) | 62 / 62 |
| Interval between reports, median / longest | 64 / 70 s | 64 / 66 s | 60 / 61 s | 60 / 61 s |
| Link drops during the run | n/a (no link) | 0 | 0 | 0 |
| Unplanned restarts (`boot`) | 0 | 0 | 0 | 0 |
| Times the device went "silent" | 0 | 0 | 0 | 0 |
| Cycle on the board, median / p95 | 4.0 / 7.5 s (wake to end of send; Wi-Fi 1.5 s) | 16 / 20 ms | 16 / 19 ms | 17 / 20 ms |
| RSSI, median / weakest | -46 / -62 dBm | -44 / -48 dBm | -46 / -62 dBm | -48 / -57 dBm |
| Average current | not measured | not measured | not measured | not measured |

Not covered yet: current (USB meter between a charger and the board, see below), the delay of a setting in the connected
modes, deep sleep at 300 and 900 s, router off for 5 min, phone hotspot, production (`home-apps.dev`), runs longer than an
hour. An earlier night (deep sleep, 12.8 h) only showed that the board comes back by itself after every gap: the host Mac
slept for 12.4 h of it.

## USB meter procedure (relative numbers)

1. Put the USB meter between the charger (not the computer) and the board; nothing else on the meter.
2. Per mode, note the average or the mAh counter over >= 1 h, plus idle and peak readings.
3. The numbers include the board's LED, USB circuitry and regulator: compare modes with each other, do not
   predict battery life from them. Deep sleep on a SuperMini through USB shows the board's floor, not the chip's.

## PPK2 procedure

1. Use a bare C3 board or one where the USB diode/regulator can be bypassed: do not measure through the USB port
   (the converter and LDO add their own current).
2. Set the PPK2 to source mode at 3.3 V and feed the board's 3.3V rail directly (PPK2 VOUT to 3V3, GND to GND),
   with nothing else powering the board. Flash first over USB, then disconnect USB.
3. Record at least one full cycle in each mode (deep sleep: several periods, to include the wake peak). Take the
   average over >= 1 h.
4. Keep the period identical across modes and note RSSI. Repeat the Wi-Fi loss test per mode.

## Recommendation for battery devices

From the one-hour runs, before current measurements:

- **Mains powered:** modem sleep. As stable as no saving (no lost report, no link drop), and it should draw less.
- **Battery:** deep sleep, but a cycle takes 4.0 s (median) against the 3 s goal. About 2.5 s of it are two TLS
  connections per wake (token, then report). First fix: keep the device token in RTC memory until it expires, so a wake
  needs one connection.
- **Light sleep:** stable, but reports every 64 s instead of 60 s (the timer drifts in light sleep); the board's USB is not
  reachable while it runs (to flash: hold BOOT, press RST, release BOOT).

Confirm with current numbers before choosing a mode for a real battery device.

## Baseline: phone hotspot (no firmware change)

With no home Wi-Fi, enable a phone hotspot (2.4 GHz) and enter its name and password in the board's setup page
(`HomeApps-XXXX`, `192.168.4.1`). The same binary pairs and reports through the hotspot: no rebuild, no code change.
Pass when the device card in the JARVIS tab shows the readings and `battery`, and the device is marked silent after
2.5 missed periods when the hotspot is switched off.
