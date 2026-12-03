# Contributing

Thanks for your interest in contributing to **STranslate.Plugin.Translate.DoubaoWeb**.

## Development Workflow (GitHub Flow)

1. Keep `main` always buildable and passing all tests.
2. Create a short-lived branch from `main` for each change:
   - `feat/<short-name>` for new features
   - `fix/<short-name>` for bug fixes
   - `docs/<short-name>` for documentation updates
   - `refactor/<short-name>` / `test/<short-name>` for refactoring or tests
3. Open a Pull Request targeting `main` and make sure CI passes before merging.

## Commit Message Convention

This repository follows [Conventional Commits](https://www.conventionalcommits.org/) in English:

```text
<type>(<scope>): <short description>
```

Common types: `feat`, `fix`, `docs`, `refactor`, `test`, `chore`.

## Local Build & Testing

Requires [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows.

```powershell
# Build plugin and tests
dotnet build STranslate.Plugin.Translate.DoubaoWeb.sln -c Release

# Run unit tests
dotnet test STranslate.Plugin.Translate.DoubaoWeb.sln -c Release --no-build
```

The Release build automatically generates `.artifacts/plugins/STranslate.Plugin.Translate.DoubaoWeb.spkg`.

## Release Checklist (Maintainers)

1. Update `"Version"` in `STranslate.Plugin.Translate.DoubaoWeb/plugin.json` and add a matching `## [X.Y.Z] - YYYY-MM-DD` section in `CHANGELOG.md`.
2. Commit and create an annotated tag `vX.Y.Z`:
   ```powershell
   git add STranslate.Plugin.Translate.DoubaoWeb/plugin.json CHANGELOG.md
   git commit -m "chore(release): v1.0.1"
   git tag -a "v1.0.1" -m "Release v1.0.1"
   ```
3. Push `main` and the tag:
   ```powershell
   git push origin main --tags
   ```
