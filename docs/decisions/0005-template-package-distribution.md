# ADR-0005: Template Package Distribution

- **Status:** Proposed
- **Date:** 2026-12-05

## Context

OpenFlowErp is a **starter kit** meant to be customized by adopters, rather than a closed SaaS product or a monolithic runtime framework. We need a clean, idiomatic way for .NET developers to scaffold new projects from the kit.

## Decision

We will distribute OpenFlowErp primarily as a **`.NET Template Package`** (`dotnet new` templates published to NuGet as `OpenFlowErp.Templates`), with future support for Visual Studio project template integration.

## Consequences

### Positive
- **Idiomatic .NET workflow**: Developers can install and scaffold via standard `dotnet new install` and `dotnet new openerp` commands.
- **Full code ownership**: Generated projects belong to the adopter, allowing unrestricted customization of entities, workflows, and UI.
- **Parameterization**: `template.json` supports options such as project name, database provider, and optional modules.

### Negative / Risks
- **Upstream updates**: Once a project is generated from a template, pulling upstream starter-kit improvements requires manual merging (unlike a versioned NuGet library dependency).
- **Template maintenance**: Keeping template placeholders and conditional blocks tested requires dedicated CI validation (planned for Milestone 8).
