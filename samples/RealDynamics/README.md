# Pointing FormGuard at a real Dynamics 365 form

This sample runs the **same** `FormLayoutInspector` and `LayoutComparer` from the
core library against a live model-driven app form. The only extra concerns are
authentication, navigation and waiting for the form to be ready.

## 1. Capture an authenticated session (once)

Dynamics sign-in goes through Entra ID (often with MFA), so we sign in **once**
interactively and reuse the saved cookies/localStorage on every later run.

A minimal way to capture it with Playwright's codegen:

```bash
# from the repo root, after `dotnet build`
pwsh samples/RealDynamics/bin/Debug/net8.0/playwright.ps1 \
  codegen "https://your-org.crm.dynamics.com" \
  --channel msedge \
  --save-storage=samples/RealDynamics/auth/state.json
```

Sign in in the window that opens, then close it. `auth/state.json` now holds your
session. Point `StorageStatePath` at it. **Never commit this file** (it is in
`.gitignore`).

> For CI, prefer certificate-based auth for a service account and acquire the
> storage state headlessly in a setup step. Keep secrets in your pipeline's
> secret store, not in `appsettings.json`.

## 2. Verify the selectors against the real DOM

The defaults assume mock-style anchors. Real UCI forms differ, so confirm them:

1. Open your case form, press **F12**, and inspect a section container.
2. Note its `data-id` (sections, tabs and fields all carry stable `data-id`
   values) and set `SectionSelector` / `FormSelector` accordingly.
3. Set `ColumnCount` to the number of columns the tab actually uses.

This is the one place that needs a few minutes of real-environment tuning.

## 3. Run

```bash
cd samples/RealDynamics
cp appsettings.sample.json appsettings.json   # then edit it
dotnet run
```

- First run with no baseline: FormGuard saves the current layout as the baseline.
  Review and commit it.
- Later runs: it compares and **exits non-zero on a regression**, so an Azure
  DevOps step can gate on it.

## 4. The strategy that actually catches Microsoft's weekend patches

Run this on a **schedule** against a sandbox on the **Monthly / early-access
release channel**, so that environment receives Microsoft's update *before*
production. When the scheduled run goes red, you have days to react instead of
finding out from users on Monday morning.

## 5. Swapping in AI diagnosis

`RuleBasedDiagnoser` is offline and dependency-free. To get richer, plain-English
explanations of *what* moved, implement `ILayoutDiagnoser` with the Azure AI
Agents `browser_automation` tool or an Azure OpenAI vision model, and pass the
before/after screenshots. The deterministic layers stay the gate; the AI layer
is the explainer.
