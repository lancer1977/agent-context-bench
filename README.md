# Agent Context Bench

How much context does a specialist need to do the same job well?

This project separates three questions. How many bytes did we remove from the instruction bundle? How many tokens actually reached the model? Did the task still pass at a lower total cost?

**Only the first question has results so far.** The [45 offline comparisons](data/offline.csv) cover 15 roles in three document formats. The scoped documents were 94.1% to 95.5% smaller than a constructed full catalog. That comparison does not establish token savings, lower bills or equivalent task quality.

## Try it in 30 seconds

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

## Reproduce or contribute

Start with synthetic instructions and publish your byte-counting convention. For runtime results, include a fixed acceptance rubric, failures and cache state. Keep prompts, credentials, transcripts and private policy documents out of issues and pull requests.
