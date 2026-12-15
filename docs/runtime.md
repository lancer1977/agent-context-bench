# Paired Runtime Experiment Protocol: Full vs Scoped Role Instructions

**Status:** protocol only. No runtime results have been measured, and none are claimed.

## Design
- **Arms:** *Full* gives every agent the baseline instructions and catalog. *Scoped* gives each role (parent, child) the same mandatory rules plus its role-specific instructions.
- **Pairing:** run each task once per arm, with the same task, model, source revision, effort, tool visibility and budget. Repeat pairs with fresh sessions.
- **Cold vs warm:** analyze cold-cache and warm-cache runs separately. Never pool them.
- **Randomization:** randomize arm order within each pair and pair order across the batch. Record the seed.

## Measurements (per run)
- Tokens for the parent and for each child, counted separately and summed.
- Report cache reads and writes separately. Check whether reported totals already include them before summing.
- Retries and failed tool calls.
- Quality: blinded accept/reject against a fixed rubric.
- Wall-clock latency.
- Cost using dated rates and the provider’s accounting rules.
- **Cost per accepted task** = total cost ÷ accepted tasks.
- Unknowns: log any field that is unavailable or uncertain as `unknown`. Never impute it.

## Privacy
Use only non-sensitive tasks. Keep transcripts private. Publish aggregates and sanitized task descriptions only.

## Safety stop
Halt the run on any of these:
- A budget cap is exceeded.
- A retry loop is detected.
- A tool attempts an unauthorized or destructive action.
- Sensitive data appears in output.

Record the stop reason. Include all incurred costs, failed attempts and retries in the assigned arm. When no tasks pass, cost per accepted task is undefined. Report interrupted pairs separately.

## Illustrative example (invented numbers, not results)
| Arm | Runs | Accepted | Total cost | Cost per accepted |
|---|---|---|---|---|
| Full | 10 | 8 | $4.00 | $0.50 |
| Scoped | 10 | 8 | $3.00 | $0.375 |

If real data looked like this, it would show equal acceptance and lower cost for Scoped, with caveats for cold and warm runs and for unknowns.

## Reporting
Report both arms, all excluded runs, stop events, and unknowns. State limits plainly.
