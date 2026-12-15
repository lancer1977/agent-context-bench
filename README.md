# Agent Context Bench

How much context does a specialist need to do the same job well?

This project separates three questions. How many bytes did we remove from the instruction bundle? How many tokens actually reached the model? Did the task still pass at a lower total cost?

**Only the first question has results so far.** The [45 offline comparisons](data/offline.csv) cover 15 roles in three document formats. The scoped documents were 94.1% to 95.5% smaller than a constructed full catalog. That comparison does not establish token savings, lower bills or equivalent task quality.

## Run the benchmark

You need the .NET 10 SDK. From this checkout, compare the complete instruction set with a researcher's smaller bundle:

```sh
dotnet run --project src/AgentContextBench -- --root example \
  --before policy=shared.txt --before task=research.txt \
  --before task=review.txt --before task=writing.txt \
  --after policy=shared.txt --after task=research.txt
```

The full bundle is **279 bytes** and the scoped bundle is **127 bytes**. Both keep the same 76 bytes of shared rules. Removing two unrelated instructions saves 152 bytes (54.48%). [Check the numbers independently](#verify-the-example).

## Compare your own files

Give the tool a trusted directory and list the UTF-8 files for each side. For example, if you keep two versions of a Claude, Codex or Hermes configuration in a local folder:

```sh
dotnet run --project src/AgentContextBench -- --root ./snapshot \
  --before policy=original/CLAUDE.md --before discovery=skills.txt \
  --after policy=scoped/CLAUDE.md --after discovery=selected.txt \
  --before task=task.txt --after task=task.txt --json > comparison.json
```

Substitute your own filenames, such as `AGENTS.md` or `SOUL.md`. Use the same task on both sides to isolate the effect of changing the policy and skill list. The category is your label for the file. The tool reads only the files you list and never calls a model.

- Repeat `--before` or `--after` with `policy=PATH`, `discovery=PATH` or `task=PATH`. Use relative paths below the root. Avoid symlinks and repeated paths on the same side.
- Counts include UTF-8 byte order marks and line endings. Files are summed without separators. No filenames or document content appear in the report.
- JSON includes `total` and `categories`. Each has counts in `beforeBytes` and `afterBytes`, plus `deltaBytes` (after minus before) and `deltaPercent`. A negative delta means a smaller bundle. A zero baseline gives a null percentage.
- Exit status 0 means a valid comparison, including growth. Status 2 means invalid arguments or unreadable input. Keep output files separate from inputs.

For repeated runs, build once with `dotnet publish src/AgentContextBench -c Release -o artifacts/bench`. With the .NET 10 runtime installed, use `dotnet artifacts/bench/AgentContextBench.dll --help` to see the options.

## Verify the example

From the repository root, count a synthetic bundle for a research task. Both versions include the shared rules. The scoped version leaves out the writing and review instructions.

```sh
cat example/*.txt | wc -c
cat example/shared.txt example/research.txt | wc -c
```

With the checked-in UTF-8 files and LF endings, the result is **279 bytes versus 127 bytes**. The researcher receives 152 fewer bytes, a 54.5% reduction. This tiny fixture demonstrates the method independently of the study.

## First study

| Document format | Full bundle, bytes | Scoped bundle, bytes |
| --- | ---: | ---: |
| Claude | 84,078–84,269 | 3,747–4,230 |
| Codex | 84,078–84,269 | 4,506–4,989 |
| Hermes | 84,078–84,269 | 3,743–4,226 |

These labels describe formatting choices. No provider was called to produce the table. In particular, a client that already omits skill descriptions has less to remove. A shorter bundle also omitted a release-monitoring obligation in the pilot. That finding prevents treating these candidates as drop-in replacements.

- [Study design, limitations and arithmetic check](docs/study.md)
- [Paired runtime experiment](docs/runtime.md)
- [Milestone and validation plans](https://github.com/lancer1977/agent-context-bench/milestone/1)

## Run the regression tests

```sh
dotnet build src/AgentContextBench -c Release
dotnet run --project tests/RunnerTests -c Release -- src/AgentContextBench/bin/Release/net10.0/AgentContextBench.dll
```

The tests start the actual CLI against temporary fixtures. They check UTF-8 boundaries, line endings, category totals, growth, duplicate and escaping paths, and disclosure in error messages.

## Reproduce or contribute

Start with synthetic instructions and publish your byte-counting convention. For runtime results, include a fixed acceptance rubric, failures and cache state. Keep prompts, credentials, transcripts and private policy documents out of issues and pull requests.
