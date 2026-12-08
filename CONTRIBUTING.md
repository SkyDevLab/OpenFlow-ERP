# Contributing to OpenFlowErp

Thank you for your interest in contributing to **OpenFlowErp**! We welcome contributions of all kinds, including documentation improvements, architectural feedback, bug reports, tests, and code.

Please note that this project is in **early development** (Milestone 1: Repository Foundation). Before writing significant code, please check [ROADMAP.md](ROADMAP.md) and open an issue to discuss your proposal.

## Code of Conduct

All contributors and maintainers are expected to abide by our [Code of Conduct](CODE_OF_CONDUCT.md).

## How to Contribute

### Reporting Bugs

- Use the **Bug Report** issue template in `.github/ISSUE_TEMPLATE/`.
- Include clear reproduction steps, expected vs. actual behavior, and environment details (.NET SDK version, OS, database provider).

### Proposing Features or Architecture Changes

- Use the **Feature Request** issue template.
- For significant architectural changes, propose an Architecture Decision Record (ADR) in `docs/decisions/` following the existing numbering and format.

### Pull Request Process

1. **Fork & Branch**: Fork the repository and create a feature branch from `main` (e.g., `feat/inventory-module`, `docs/adr-006`).
2. **Follow Conventions**:
   - Adhere to `.editorconfig` formatting rules.
   - Keep module boundaries clean—do not introduce direct cross-module internal dependencies.
   - Avoid unnecessary third-party NuGet or npm packages without clear justification.
   - Write or update xUnit tests for backend changes and relevant frontend tests when applicable.
   - Keep documentation accurate; do not document unimplemented features as working.
3. **Verify Locally**: Ensure builds, tests, and linters pass locally before opening a PR.
4. **Submit PR**: Provide a concise summary of what changed, why, and link any related issues.

## Development Setup

See [docs/development/README.md](docs/development/README.md) for current development guidelines and repository layout details.
