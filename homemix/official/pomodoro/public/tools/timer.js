// pomodoro_timer for JARVIS: the shared timer as the page shows it (src/timer.ts), computed from the stored document.
const defaults = { focus: 25, break: 5 };

export default async function (args, ctx) {
	const lengths = (await ctx.data.get("settings", "lengths"))?.value ?? defaults;
	const timer = (await ctx.data.get("timer", "current"))?.value ?? { mode: "focus", startedAt: null, remaining: lengths.focus * 60, by: "" };
	const left = timer.startedAt
		? Math.max(0, timer.remaining - Math.floor((Date.now() - Date.parse(timer.startedAt)) / 1000))
		: timer.remaining;
	const clock = `${String(Math.floor(left / 60)).padStart(2, "0")}:${String(left % 60).padStart(2, "0")}`;
	const mode = timer.mode === "focus" ? "skupienie" : "przerwa";
	const state = timer.startedAt && left > 0 ? "biegnie" : left === 0 && timer.startedAt ? "skończony" : "zatrzymany";
	return `${mode}, ${state}, zostało ${clock}${timer.by ? `, ostatnio: ${timer.by}` : ""} (długości: skupienie ${lengths.focus} min, przerwa ${lengths.break} min).`;
}
