# Contributing to Silksong Collectible Map

Thank you for your interest in contributing! For an overview of the repository layout, module boundaries, data flow, and interaction design principles, see [docs/architecture.en.md](docs/architecture.en.md) ([简体中文](docs/architecture.md)).

## Prerequisites

- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) (locked via `global.json`)
- [pnpm](https://pnpm.io/) (for Git hooks & `commitlint`)
- **No local game installation is required** for building or running unit tests—public NuGet packages (`Silksong.GameLibs`, `BepInEx.Core`, `UnityEngine.Modules`) are configured in `nuget.config`.

## Local Setup

```bash
pnpm install
dotnet restore SilksongCollectibleMap.sln
```

## Development Workflow

```bash
# Format C# code
dotnet format SilksongCollectibleMap.sln

# Verify formatting (enforced by CI & pre-commit)
dotnet format SilksongCollectibleMap.sln --verify-no-changes

# Build Release (warnings are treated as errors)
dotnet build SilksongCollectibleMap.sln -c Release

# Run unit tests
dotnet test SilksongCollectibleMap.sln -c Release

# Build release zip archive (dist/SilksongCollectibleMap-v<Version>.zip)
dotnet build src/SilksongCollectibleMap/SilksongCollectibleMap.csproj -c Release -t:PackageRelease
```

### Building Against Local Steam Libraries (Optional)

If you want to compile directly against your local game installation:

```bash
SILKSONG_GAME_DIR="/path/to/Hollow Knight Silksong" \
  dotnet build SilksongCollectibleMap.sln -c Release -p:UseLocalGameLibs=true
```

## Code Style & Commit Conventions

- Follow `.editorconfig` and keep **0 warnings / 0 errors** (`TreatWarningsAsErrors=true`, `IDE0051`/`IDE0052` active).
- Commit messages must follow [Conventional Commits](https://www.conventionalcommits.org/) (`feat`, `fix`, `docs`, `style`, `refactor`, `perf`, `test`, `build`, `ci`, `chore`, `revert`) with header length `<= 100` characters.
- Do not bypass hooks with `--no-verify`.

## Releasing a New Version

1. Bump `<Version>` in `Directory.Build.props`, `"version"` in `package.json`, `versionNumber` in `thunderstore/thunderstore.toml`, and update `CHANGELOG.md`.
2. Push to `main` and create an annotated tag matching `v<Version>` (e.g. `v2.3.0`).
3. GitHub Actions `.github/workflows/release.yml` automatically validates version parity, runs tests, packages the ZIP + `SHA256SUMS.txt`, and publishes the GitHub Release.
