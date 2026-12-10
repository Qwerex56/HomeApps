# Benchmark of the "Ask Jarvis" block

The limits of the block (`specs/automation/automations.md` 2.18, decision A8) are to be set by measuring the server's
model. **The measurement has not been run yet**: the target 8B model was not available when the block was built. The
numbers in force are provisional: 30 s for a block, 50 calls a day per household, 20 per account. The server Owner
changes them in the admin panel (JARVIS settings).

## How to run it

On the server (or a machine that reaches the model), with the model already loaded:

```bash
python3 tools/jarvis-automation-benchmark.py --base-url http://<model-host>/v1 --model <model-name> --runs 30
```

Set `LLM_API_KEY` if the endpoint needs a key. The tools are fake, so nothing in a home is touched. Run it once on an
idle server and once while it does its usual work (speech recognition, other talks).

## How to read it

| Result | What to do |
|---|---|
| p95 time under 20 s | keep 30 s |
| p95 time between 20 and 40 s | set the block's time limit to about 1.5 times p95 (at most 60 s, the limit of a whole run) |
| p95 time over 40 s | the model is too slow for this block: use a smaller one or tell authors to give Jarvis fewer tasks |
| JSON fits under 90% | do not rely on response fields with this model |

The daily limits bound the load: 50 calls of p50 seconds each is the model time one household can take in a day.

The script asks with two small tools and without streaming. A real automation offers every reading tool of the
household, which makes the prompt longer, so treat the times as a lower bound.
