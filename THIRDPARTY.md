# Third-Party Assets and Attributions

This file lists third-party assets bundled with this package that are not covered
by the package's own MIT license, along with their source, license, and required
credit. This list is expected to grow over time as more third-party assets are
vendored.

---

## Neovim logo (mark)

- **Component:** Neovim logo (mark-only variant, no text wordmark)
- **Source:** https://github.com/neovim/neovim.github.io/tree/master/static/logos
  (`neovim-mark-flat.svg`)
- **License:** CC BY 3.0 — https://creativecommons.org/licenses/by/3.0/
- **Credit:** "Neovim logo by Jason Long" (per https://neovim.io)
- **Note:** The bundled file (`Editor/Tooling/FeatureBrowser/Icons/neovim-logo.png`)
  is a PNG rasterized from the original SVG for use as a small Editor UI icon. It
  is a derivative image, not the original file.

---

## Gherkin (`Plugins/Gherkin.dll`)

- **Component:** Official Cucumber Gherkin parser, .NET build, v33.1.0
- **Source:** https://github.com/cucumber/gherkin (`dotnet/` folder; NuGet package `Gherkin`)
- **License:** MIT — https://github.com/cucumber/gherkin/blob/main/LICENSE
- **Credit:** Copyright (c) 2017 Cucumber Ltd, Gaspar Nagy, Björn Rasmusson, Peter Sergeant,
  and contributors
- **Note:** Vendored unmodified per ADR 0002 ("vendor and fully use upstream libraries");
  does Pickle's actual Gherkin parsing rather than a hand-rolled grammar.

## Cucumber Expressions (`Plugins/CucumberExpressions.dll`)

- **Component:** Official Cucumber Expressions compiler/matcher, .NET build, v20.1.0
- **Source:** https://github.com/cucumber/cucumber-expressions (`dotnet/` folder; NuGet
  package `Cucumber.CucumberExpressions`)
- **License:** MIT — https://github.com/cucumber/cucumber-expressions/blob/main/LICENSE
- **Credit:** Copyright (c) 2016 Cucumber Ltd and contributors
- **Note:** Vendored unmodified per ADR 0002; does Pickle's Cucumber Expression compiling
  and matching, including the official `CucumberExpressionGenerator` snippet generator.
