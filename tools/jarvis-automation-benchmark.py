#!/usr/bin/env python3
"""Measures a server model for the "Ask Jarvis" block (automations 2.18, A8): time with tools and JSON reliability.

Only the standard library. The tools are fake and answer from here, so nothing in a home is read or changed.

    python3 tools/jarvis-automation-benchmark.py --base-url http://localhost:11434/v1 --model <name> [--runs 30]
"""
import argparse
import json
import math
import os
import time
import urllib.request

SYSTEM = (
    "Jesteś Jarvis, asystent domowy, wywołany jako jeden krok automatyzacji. Nie zadawaj pytań. Używaj tylko podanych "
    "narzędzi. Ostateczną odpowiedź podaj wyłącznie jako obiekt JSON z polami: \"decision\" (boolean), \"reason\" (string). "
    "Bez żadnego innego tekstu."
)
PROMPT = "Sprawdź temperaturę w salonie i pogodę. Czy włączyć ogrzewanie (poniżej 19 stopni)?"
ANSWERS = {"sensor_read": {"room": "salon", "temperature": 17.5}, "weather_now": {"outside": 3, "sky": "rain"}}


def tool(name, description, properties):
    return {"type": "function", "function": {"name": name, "description": description,
                                             "parameters": {"type": "object", "properties": properties}}}


TOOLS = [
    tool("sensor_read", "Reads the temperature of a room.", {"room": {"type": "string"}}),
    tool("weather_now", "The weather outside now.", {}),
]


def chat(args, messages):
    body = json.dumps({"model": args.model, "messages": messages, "tools": TOOLS, "stream": False}).encode()
    headers = {"Content-Type": "application/json"}
    if os.environ.get("LLM_API_KEY"):
        headers["Authorization"] = "Bearer " + os.environ["LLM_API_KEY"]
    request = urllib.request.Request(args.base_url.rstrip("/") + "/chat/completions", body, headers)
    with urllib.request.urlopen(request, timeout=args.timeout) as response:
        return json.load(response)["choices"][0]["message"]


def fits(text):
    """The same rule as the server: the whole answer is the object (a code fence around it is allowed)."""
    text = text.strip()
    if text.startswith("```") and text.endswith("```") and "\n" in text:
        text = text[text.index("\n"):-3]
    try:
        value = json.loads(text)
    except ValueError:
        return False
    return isinstance(value, dict) and isinstance(value.get("decision"), bool) and isinstance(value.get("reason"), str)


def one(args):
    messages = [{"role": "system", "content": SYSTEM}, {"role": "user", "content": PROMPT}]
    used = 0
    for _ in range(8):
        answer = chat(args, messages)
        calls = answer.get("tool_calls") or []
        if not calls:
            return fits(answer.get("content") or ""), used
        messages.append(answer)
        for call in calls:
            used += 1
            result = ANSWERS.get(call["function"]["name"], {"error": "no such tool"})
            messages.append({"role": "tool", "tool_call_id": call.get("id", ""), "content": json.dumps(result)})
    return False, used


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--base-url", required=True)
    parser.add_argument("--model", required=True)
    parser.add_argument("--runs", type=int, default=30)
    parser.add_argument("--timeout", type=float, default=120, help="seconds for one model call")
    args = parser.parse_args()

    times, good, with_tools, failed = [], 0, 0, 0
    for number in range(1, args.runs + 1):
        started = time.monotonic()
        try:
            ok, used = one(args)
        except (OSError, ValueError, KeyError) as error:
            failed += 1
            print(f"{number:3}: error {error}")
            continue
        times.append(time.monotonic() - started)
        good += ok
        with_tools += used > 0
        print(f"{number:3}: {times[-1]:6.1f} s  tools {used}  json {'ok' if ok else 'BAD'}")

    if not times:
        raise SystemExit("No run finished.")
    times.sort()
    rank = lambda share: times[max(0, math.ceil(share * len(times)) - 1)]
    print(f"\nruns {args.runs}, errors {failed}")
    print(f"time p50 {rank(0.5):.1f} s, p95 {rank(0.95):.1f} s, max {times[-1]:.1f} s")
    print(f"used a tool {with_tools}/{len(times)}, JSON fits {good}/{len(times)}")


if __name__ == "__main__":
    main()
