// pomodoro_start for JARVIS: like the page's Start, on the shared document "timer/current"; announced as timer.started.
const defaults = { focus: 25, break: 5 };

export default async function ({ mode }, ctx) {
	if (mode && mode !== "focus" && mode !== "break") throw new Error("mode to focus albo break.");
	const lengths = (await ctx.data.get("settings", "lengths"))?.value ?? defaults;
	const doc = await ctx.data.get("timer", "current");
	let timer = doc?.value ?? { mode: "focus", startedAt: null, remaining: lengths.focus * 60, by: "" };
	const left = timer.startedAt ? Math.max(0, timer.remaining - Math.floor((Date.now() - Date.parse(timer.startedAt)) / 1000)) : timer.remaining;
	if (timer.startedAt && left > 0 && (!mode || mode === timer.mode)) return "Minutnik już biegnie.";
	if ((mode && mode !== timer.mode) || left === 0) timer = { mode: mode ?? timer.mode, startedAt: null, remaining: lengths[mode ?? timer.mode] * 60, by: "" };
	const by = (await ctx.context()).user.name;
	await ctx.data.put("timer", "current", { ...timer, startedAt: new Date().toISOString(), by }, { version: doc?.version });
	await ctx.events.publish("timer.started", `Pomodoro: start (${timer.mode})`, { mode: timer.mode }).catch(() => undefined);
	return `Start: ${timer.mode === "focus" ? "skupienie" : "przerwa"}, ${Math.round(timer.remaining / 60)} min.`;
}
