# Dynamics Form Layout Guard

**Catch Dynamics 365 / model-driven form layout regressions — like a section
silently moving after a weekend Microsoft patch — that conventional functional
tests miss.**

Built with C# and [Microsoft.Playwright](https://playwright.dev/dotnet/). Runs
fully offline against a bundled mock form, so you can clone and prove the idea in
under five minutes, then point the same engine at a real Dynamics environment.

---

## The scenario

A Dynamics 365 case form's **Case Details** section changed position after a
Microsoft platform patch rolled out over a weekend. Nothing was broken
*functionally* — every field still worked — but the form users relied on no
longer looked the way it should, and nobody knew until Monday.

The uncomfortable part: a normal Playwright/Selenium functional test would
**not** have caught this. It locates a field by its stable anchor and fills it
in, completely indifferent to *where* on the form that field sits. A moved
section sails straight through.

> A section moving is a **layout** regression, not a **functional** one. They
> need different tests.

## What this proves

Run the demo and you will see both halves side by side:

```
1. APPROVED form  (case-form-baseline.html)
  Functional check : PASS  (field located and editable)
  Layout guard     : OK  (matches approved baseline)

2. PATCHED form   (case-form-patched.html)  <- a section moved
  Functional check : PASS  (field located and editable)
  Layout guard     : REGRESSION DETECTED
      Layout regression detected on the 'General' tab:
        - 'Case Details' moved from column 1 to column 2 (vertical position 2 -> 2).
```

The functional check is green on **both** forms — that is the blind spot. The
layout guard is the only thing that notices the move.

## How it works

The guard reduces a form tab to a small, **environment-stable fingerprint**:
for each section it records *which column* it lives in and its *vertical order*
within that column — deliberately **not** raw pixel coordinates, which vary by
OS, fonts and screen size and would make tests flaky. That fingerprint is saved
as JSON and committed as the approved baseline. On every run the live form is
re-fingerprinted and compared; anything that moved, appeared or disappeared is
reported with a plain-English diagnosis.

| Layer | What it catches | In this PoC |
| --- | --- | --- |
| Structural + geometric fingerprint | sections moving column / order, added / removed sections | **implemented** |
| Visual regression (screenshot diff) | pixel-level shifts the fingerprint doesn't model | documented extension |
| AI / vision diagnosis | plain-English "what moved", noise filtering | `ILayoutDiagnoser` extension point |

Because both the mock form and a real model-driven form expose sections via
stable `data-id` anchors, the **exact same inspector** drives both.

## Repository layout

```
src/FormGuard/            The reusable library (inspector, comparer, diagnoser, store)
src/FormGuard.Ai/         Azure AI Agents diagnoser (optional AI explainer)
tests/FormGuard.Tests/    NUnit tests: the blind spot + the catch
demo/FormGuard.Demo/      One-command narrative you can screenshot for a blog
assets/                   Mock case form: baseline + "after the patch" version
baselines/                The committed, approved layout fingerprint (JSON)
samples/RealDynamics/     How to point the same engine at a live D365 form
```

## Quick start

**Prerequisites:** [.NET 8 SDK](https://dotnet.microsoft.com/download). PowerShell
(`pwsh`) is handy for installing browsers the standard way, but a fallback is shown.

```bash
git clone <your-repo-url> DynamicsLayoutGuard
cd DynamicsLayoutGuard
dotnet build
```

Install the Chromium browser Playwright needs (standard way):

```bash
pwsh tests/FormGuard.Tests/bin/Debug/net8.0/playwright.ps1 install chromium
```

No `pwsh`? Use the bundled Node driver instead:

```bash
tests/FormGuard.Tests/bin/Debug/net8.0/.playwright/node/linux-x64/node \
  tests/FormGuard.Tests/bin/Debug/net8.0/.playwright/package/cli.js install chromium
```

Now see it work:

```bash
# The narrative (best for a screenshot)
dotnet run --project demo/FormGuard.Demo

# The tests: functional blind-spot tests pass on the broken form;
# the layout-guard test proves the move is detected
dotnet test
```

## Approving a new layout

When a layout change is intentional, regenerate the baseline and commit the new
JSON (so the change is reviewed like any other code):

```bash
dotnet test --filter "Name=Regenerate_the_baseline"
```

## Pointing at a real Dynamics 365 environment

See [`samples/RealDynamics`](samples/RealDynamics/README.md). The only additions
over the demo are: authenticate once and reuse the saved session, navigate to the
form URL, and wait for the Xrm form runtime to be ready before fingerprinting.
The sample exits non-zero on a regression so an Azure DevOps step can gate on it.

## The strategy that actually beats weekend patches

Detecting the move is half the value; catching it *before users do* is the other
half. Microsoft updates environments during weekend maintenance windows, and you
can put a sandbox on the **Monthly / early-access release channel** so it gets the
update **first**. Run this guard on a **schedule** against that early sandbox: when
the run goes red, you have days of warning before the same patch reaches
production — a planned fix instead of a Monday fire drill.

## Where AI fits (Azure AI Agents)

The deterministic layers decide **whether** the layout regressed. An optional
**Azure AI Agent** (built on the `Azure.AI.Agents.Persistent` SDK, in
`src/FormGuard.Ai`) then explains it: it takes the structured diff and writes a
short, stakeholder-friendly analysis of *what* moved, *why* it disrupts case
workers, and a severity rating. The deterministic fingerprint stays the **gate**;
the agent is the **explainer**.

It is opt-in, so the repo still runs offline. To switch it on:

```bash
# point at your Azure AI Foundry project + a model deployment, then sign in
setx FORMGUARD_AI_PROJECT_ENDPOINT "https://your-project.services.ai.azure.com/api/projects/yourProject"
setx FORMGUARD_AI_MODEL_DEPLOYMENT "gpt-4o"
az login
```

Open a fresh terminal and run `dotnet run --project demo/FormGuard.Demo` again —
the demo header now reads `AI analysis : ON`, and under the detected regression
the agent prints its analysis. The same hook runs in the real-Dynamics connector.
With the variables unset, the demo simply shows `AI analysis : OFF` and uses the
offline rule-based diagnoser.

## Honest limitations

- The fingerprint models **column + vertical order**, which is what catches a
  section relocating. Fine-grained spacing or styling shifts want the visual
  regression layer (documented, not yet implemented here).
- Real UCI `data-id` selectors differ from the mock's; expect a few minutes
  tuning `SectionSelector` / `FormSelector` against your environment's DOM.
- Pixel-based visual baselines are environment-sensitive; this PoC avoids them on
  purpose by comparing structural invariants instead.

## License

MIT — see [LICENSE](LICENSE).
