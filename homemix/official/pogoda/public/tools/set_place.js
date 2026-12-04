// pogoda_set_place for JARVIS: an Admin's choice of place, like the page's search (src/weather.ts); announced as
// place.changed. The "place" collection needs place.write (Admin), so a Member's call is refused by HomeMix.
export default async function ({ name, choice = 1 }, ctx) {
	const query = (name ?? "").trim();
	if (!query) throw new Error("Podaj miejscowość.");
	const url = `https://geocoding-api.open-meteo.com/v1/search?name=${encodeURIComponent(query)}&count=5&language=pl&format=json`;
	const response = await ctx.fetch(url);
	if (!response.ok) throw new Error(`Open-Meteo: ${response.status}`);
	const results = ((await response.json()).results ?? []).map((r) => ({
		name: r.admin1 && r.admin1 !== r.name ? `${r.name} (${r.admin1})` : r.name,
		country: r.country ?? "",
		latitude: r.latitude,
		longitude: r.longitude,
	}));
	if (!results.length) return `Nie znaleziono miejsca „${query}”.`;
	const index = Math.min(Math.max(Math.round(choice), 1), results.length) - 1;
	const place = results[index];
	const current = await ctx.data.get("place", "current");
	await ctx.data.put("place", "current", place, { version: current?.version });
	await ctx.events.publish("place.changed", `Pogoda dla: ${place.name}`, { name: place.name, country: place.country }).catch(() => undefined);
	return `Pogoda jest teraz dla: ${place.name}, ${place.country}.${results.length > 1 ? ` Inne wyniki (choice 1-${results.length}): ${results.map((r) => `${r.name}, ${r.country}`).join("; ")}.` : ""}`;
}
