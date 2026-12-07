/* C3 Power Lab (target: ESP32-C3): random weather readings with drift in one of four power modes, for current and
 * connection measurements. The report interval is a control (interval_s) a member sets from the app; a sleepy device
 * gets it in the /devices/report answer. Procedure and metrics: docs/c3-power-lab.md. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "esp_attr.h"
#include "esp_log.h"
#include "esp_pm.h"
#include "esp_random.h"
#include "esp_sleep.h"
#include "esp_system.h"
#include "esp_timer.h"
#include "esp_wifi.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "homeapps_device.h"

#define MAX_INTERVAL_S CONFIG_POWERLAB_PERIOD_S
#define MIN_INTERVAL_S 10
#define STR_(x) #x
#define STR(x) STR_(x)

#if defined(CONFIG_POWERLAB_MODE_DEEP_SLEEP)
#define SLEEPY true
#define MODE "deep"
#elif defined(CONFIG_POWERLAB_MODE_LIGHT_SLEEP)
#define SLEEPY false
#define MODE "light"
#elif defined(CONFIG_POWERLAB_MODE_MODEM_SLEEP)
#define SLEEPY false
#define MODE "modem"
#else
#define SLEEPY false
#define MODE "awake"
#endif

static const char *TAG = "powerlab";

/* Kept across deep sleep (RTC memory); a power-on starts from the defaults. */
RTC_DATA_ATTR static int interval_s;
RTC_DATA_ATTR static bool seeded;
RTC_DATA_ATTR static float temp, hum, pres, batt;
RTC_DATA_ATTR static unsigned cycles;
RTC_DATA_ATTR static int last_cycle_ms = -1;   /* previous cycle, wake to the end of the send (deep sleep: measured after the send) */
RTC_DATA_ATTR static unsigned failed;          /* cycles whose report did not get through since the last one that did */

static TaskHandle_t loop_task;

static const char *const roles[] = { "weather_station", NULL };
static const homeapps_item_t controls[] = {
    { .name = "interval_s", .label = "Report interval", .description = "Seconds between reports (" STR(MIN_INTERVAL_S) " to the heartbeat)",
      .schema_json = "{\"type\":\"integer\",\"minimum\":" STR(MIN_INTERVAL_S) ",\"maximum\":" STR(MAX_INTERVAL_S) "}", .widget = "slider", .unit = "s" } };
static const homeapps_item_t sensors[] = {
    { .name = "temperature", .label = "Temperature", .schema_json = "{\"type\":\"number\"}", .unit = "C" },
    { .name = "humidity", .label = "Humidity", .schema_json = "{\"type\":\"number\",\"minimum\":0,\"maximum\":100}", .unit = "%" },
    { .name = "pressure", .label = "Pressure", .schema_json = "{\"type\":\"number\"}", .unit = "hPa" },
    { .name = "battery", .label = "Battery", .schema_json = "{\"type\":\"number\",\"minimum\":0,\"maximum\":100}", .unit = "%" },
    { .name = "mode", .label = "Power mode", .schema_json = "{\"enum\":[\"deep\",\"light\",\"modem\",\"awake\"]}" } };
/* The measurement log (plan esp32-c3-test.md 4): one `cycle` per report and a `boot` per start that was not a deep sleep wake.
 * The event history keeps them 30 days; scripts/devices-export-events.py turns them into CSV. */
static const homeapps_item_t events[] = {
    { .name = "cycle", .label = "Cycle", .schema_json = "{\"type\":\"object\"}" },
    { .name = "boot", .label = "Boot", .schema_json = "{\"type\":\"object\"}" } };
static const homeapps_descriptor_t desc = {
    .model = "homeapps/c3-power-lab", .version = "0.3.0", .purpose = "smart_home", .roles = roles, .sleepy = SLEEPY,
    .heartbeat_s = MAX_INTERVAL_S, .capabilities_json = "[{\"type\":\"weather\"},{\"type\":\"power\"}]",
    .jarvis = "Test weather board measuring power modes. Its readings are random, never present them as real weather.",
    .controls = controls, .controls_len = 1, .sensors = sensors, .sensors_len = 5, .events = events, .events_len = 2 };

/* A random walk: each reading moves a little from the last one and stays in a plausible range. */
static float drift(float v, float step, float lo, float hi)
{
    v += ((float)(esp_random() % 2001) / 1000.0f - 1.0f) * step;
    return v < lo ? lo : v > hi ? hi : v;
}

static esp_err_t on_set(const char *name, const char *value_json, void *user)
{
    if (!name || strcmp(name, "interval_s") != 0) return ESP_ERR_NOT_SUPPORTED;
    int v = atoi(value_json);
    if (v < MIN_INTERVAL_S || v > MAX_INTERVAL_S) return ESP_ERR_INVALID_ARG;
    interval_s = v;
    ESP_LOGI(TAG, "interval_s=%d", v);
    /* The server clears the pending value once a state frame reports it. */
    char values[32];
    snprintf(values, sizeof(values), "{\"interval_s\":%d}", v);
    homeapps_send_state(values);
    if (loop_task) xTaskNotifyGive(loop_task);   /* connected modes: the new interval starts now */
    return ESP_OK;
}

/* Returns ESP_OK when the report was taken. Logs the time from the start of the cycle to the end of the send. */
static esp_err_t report(int64_t cycle_start_us)
{
    temp = drift(temp, 0.2f, 15.0f, 30.0f);
    hum = drift(hum, 1.0f, 30.0f, 90.0f);
    pres = drift(pres, 0.3f, 980.0f, 1040.0f);
    batt = drift(batt, 0.3f, 60.0f, 100.0f);
    int battery = (int)(batt + 0.5f);
    char values[200];
    snprintf(values, sizeof(values), "{\"temperature\":%.1f,\"humidity\":%.0f,\"pressure\":%.1f,\"battery\":%d,\"mode\":\"" MODE "\",\"interval_s\":%d}",
             temp, hum, pres, battery, interval_s);
    wifi_ap_record_t ap;
    int rssi = esp_wifi_sta_get_ap_info(&ap) == ESP_OK ? ap.rssi : 0;
    int ready_ms = (int)((esp_timer_get_time() - cycle_start_us) / 1000);   /* wake (or loop tick) to ready to send */
    char cycle[192];
    snprintf(cycle, sizeof(cycle), "{\"n\":%u,\"mode\":\"" MODE "\",\"interval_s\":%d,\"ready_ms\":%d,\"prev_cycle_ms\":%d,\"failed_before\":%u,\"rssi\":%d}",
             cycles + 1, interval_s, ready_ms, last_cycle_ms, failed, rssi);
    esp_err_t e = homeapps_send_state(values);
    if (e == ESP_OK) e = homeapps_send_event("cycle", cycle);
    if (e == ESP_OK) e = homeapps_send_status(battery, 0, NULL);
    if (e == ESP_OK && SLEEPY) e = homeapps_flush();
    last_cycle_ms = (int)((esp_timer_get_time() - cycle_start_us) / 1000);
    failed = e == ESP_OK ? 0 : failed + 1;
    ESP_LOGI(TAG, "report %s cycle=%u mode=" MODE " interval_s=%d rssi=%d ready_ms=%d wake_to_send_ms=%d", e == ESP_OK ? "OK" : "FAIL",
             ++cycles, interval_s, rssi, ready_ms, last_cycle_ms);
    return e;
}

void app_main(void)
{
    int64_t t0 = esp_timer_get_time();
    if (!seeded || interval_s < MIN_INTERVAL_S || interval_s > MAX_INTERVAL_S) {
        interval_s = MAX_INTERVAL_S;
        temp = 21.0f; hum = 50.0f; pres = 1013.0f; batt = 100.0f; cycles = 0;
        seeded = true;
    }
    ESP_LOGI(TAG, "boot cause=%d mode=" MODE " interval_s=%d", (int)esp_sleep_get_wakeup_cause(), interval_s);
    homeapps_config_t cfg = { .descriptor = &desc, .on_set = on_set };
    esp_err_t e = homeapps_start(&cfg);
    esp_reset_reason_t reason = esp_reset_reason();
    if (e == ESP_OK && reason != ESP_RST_DEEPSLEEP) {
        const char *why = reason == ESP_RST_POWERON ? "power_on" : reason == ESP_RST_BROWNOUT ? "brownout"
            : reason == ESP_RST_PANIC ? "panic" : (reason == ESP_RST_INT_WDT || reason == ESP_RST_TASK_WDT || reason == ESP_RST_WDT) ? "watchdog"
            : reason == ESP_RST_SW ? "restart" : "other";
        char boot[96];
        snprintf(boot, sizeof(boot), "{\"reason\":\"%s\",\"mode\":\"" MODE "\"}", why);
        homeapps_send_event("boot", boot);   /* a sleepy device sends it with the first report */
    }
#ifdef CONFIG_POWERLAB_MODE_DEEP_SLEEP
    /* Failure (no Wi-Fi or server): sleep anyway, the next wake is the retry. A setting in the answer changes interval_s. */
    if (e == ESP_OK) report(t0); else ESP_LOGW(TAG, "start failed (%s), report skipped", esp_err_to_name(e));
    esp_deep_sleep((uint64_t)interval_s * 1000000ULL);
#else
    if (e != ESP_OK) ESP_LOGW(TAG, "start failed (%s)", esp_err_to_name(e));
#if defined(CONFIG_POWERLAB_MODE_LIGHT_SLEEP)
    esp_pm_config_t pm = { .max_freq_mhz = 160, .min_freq_mhz = 40, .light_sleep_enable = true };
    ESP_ERROR_CHECK(esp_pm_configure(&pm));
    esp_wifi_set_ps(WIFI_PS_MAX_MODEM);
#elif defined(CONFIG_POWERLAB_MODE_MODEM_SLEEP)
    esp_wifi_set_ps(WIFI_PS_MIN_MODEM);
#else
    esp_wifi_set_ps(WIFI_PS_NONE);
#endif
    loop_task = xTaskGetCurrentTaskHandle();
    for (;;) {
        report(esp_timer_get_time());
        /* Wait for the interval, or less when a member changes it (on_set notifies). */
        ulTaskNotifyTake(pdTRUE, pdMS_TO_TICKS((uint32_t)interval_s * 1000));
    }
#endif
}
