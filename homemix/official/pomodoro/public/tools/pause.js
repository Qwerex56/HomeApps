// pomodoro_pause for JARVIS: like the page's Pauza; announced as timer.paused.
export default async function (args, ctx) {
	const doc = await ctx.data.get("timer", "current");
	const timer = doc?.value;
	if (!timer?.startedAt) return "Minutnik nie biegnie.";
	const left = Math.max(0, timer.remaining - Math.floor((Date.now() - Date.parse(timer.startedAt)) / 1000));
	const by = (await ctx.context()).user.name;
	await ctx.data.put("timer", "current", { ...timer, startedAt: null, remaining: left, by }, { version: doc.version });
	await ctx.events.publish("timer.paused", `Pomodoro: pauza (${timer.mode})`, { mode: timer.mode }).catch(() => undefined);
	return `Pauza, zostało ${Math.floor(left / 60)} min ${left % 60} s.`;
}
