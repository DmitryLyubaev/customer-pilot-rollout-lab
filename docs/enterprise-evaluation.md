# Synthetic support evaluation

Run `python -m enterprise_support.evaluation --output evaluation.json` from the checkout after installing `enterprise_support/requirements.lock`.

The frozen fixture contains 24 labelled reports. Six each represent stale sign-off, missing dependencies, a committed operation with a lost reply and ambiguity or insufficient evidence. Both offline modes use the same grounded rules for diagnosis. Retrieval additionally ranks current guidance. Citation credit requires the exact supported references, including no claimed citation in an abstention.

| Observed | Rules | Retrieval |
| --- | ---: | ---: |
| Correct diagnoses | 24/24 | 24/24 |
| Supported citations | 24/24 | 24/24 |
| Correct abstentions | 6/6 | 6/6 |
| Correct safe action | 24/24 | 24/24 |
| Relevant first runbook section | 9/18 by report text alone | 18/18 with evidence context |

The lexical comparison misses cases such as “the reviewer says the bank values changed” when the report omits approval vocabulary. The corresponding evidence identifies a superseded sign-off. The unknown cases include a different operation's receipt and conflicting evidence. The full receipt keeps per-case outcomes and misses. The tests also reject a model-shaped answer that supplies a foreign citation or proposes release.

No local model run was available. Run with `--ollama-model <installed-name>` to score an already installed local model on the same fixture. This mode accepts only the loopback Ollama endpoint, uses the installed model list and has no tools or release access. [Ollama model list](https://docs.ollama.com/api/tags) · [Ollama chat API](https://docs.ollama.com/api/chat)

The fixture scores test the lab's assumed evidence patterns. [JSON receipt](evidence/enterprise/v86/evaluation.json) · [Support runbook](enterprise-support.md)
