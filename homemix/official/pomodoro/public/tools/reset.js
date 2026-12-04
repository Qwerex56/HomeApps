// pomodoro_reset for JARVIS: like the page's "Od nowa", optionally to the other mode. Announces nothing.
const defaults = { focus: 25, break: 5 };

export default async function ({ mode }, ctx) {
	if (mode && mode !== "focus" && mode !== "break") throw new Error("mode to focus albo break.");
	const lengths = (await ctx.data.get("settings", "lengths"))?.value ?? defaults;
	const doc = await ctx.data.get("timer", "current");
	const next = mode ?? doc?.value.mode ?? "focus";
	const by = (await ctx.context()).user.name;
	await ctx.data.put("timer", "current", { mode: next, startedAt: null, remaining: lengths[next] * 60, by }, { version: doc?.version });
	return `Od nowa: ${next === "focus" ? "skupienie" : "przerwa"}, ${lengths[next]} min, zatrzymany.`;
}
