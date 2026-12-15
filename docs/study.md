# Offline study and evidence limits

The initial experiment began with two read-only roles, code exploration and research. The team then wrote 15 role contracts and compared each in three client formats. The output is a design study. It does not assume that all roles were deployed or that every client actually loaded the full baseline.

## Accounting

For each role, both arms include the same task, boundary and evidence text. The full arm adds 19,347 bytes of policy sources and 64,557 bytes of discovery metadata for 249 skills. The scoped arm uses a shorter shared policy, a client-specific heading, the contract, and a reference and discovery entry for the selected skill. The research role selects none. The Codex format includes an additional delegation section.

The [CSV](../data/offline.csv) preserves the original single-line metadata convention. A second pass with parsed YAML and normalized whitespace increased the baseline by 273 bytes without changing selected sizes. These are distinct versions of the calculation. The private source documents are excluded. Readers can verify all arithmetic and reproduce the [synthetic example](../README.md), but cannot independently regenerate the private inputs from this release.

## Verify the published table

From the repository root, using Python 3 and its standard library:

```python
import csv
from pathlib import Path

with Path("data/offline.csv").open(encoding="utf-8", newline="") as stream:
    rows = list(csv.DictReader(stream))
roles = {r["role"] for r in rows}
clients = {"claude", "codex", "hermes"}
assert len(roles) == 15 and len(rows) == 45
assert {(r["role"], r["client"]) for r in rows} == {
    (role, client) for role in roles for client in clients
}
for row in rows:
    before, after = int(row["full_bytes"]), int(row["selected_bytes"])
    assert before > 0 and after >= 0
    assert after - before == int(row["delta_bytes"])
    assert round(100 * (after - before) / before, 1) == float(row["delta_percent"])
    assert row["measurement"] == "offline_design"
print("45 comparisons verified")
```

A negative delta means fewer bytes. Count growth as a result too. If the baseline is zero, report the absolute difference and leave the percentage undefined.

## What the pilot taught us

Source policy grew by 623 bytes between two snapshots while the scoped output stayed constant. Reviewing the change exposed an omitted release-monitoring rule. A size check alone would have rewarded that omission. Track each obligation, compare source revisions, and reject any candidate that weakens a required boundary.

The [next experiment](runtime.md) tests whether task outcomes survive context selection. Do not infer tool access from a role name or treat a reduced prompt as an enforcement mechanism.
