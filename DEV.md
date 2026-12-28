# Structure

```
Charon/
├── .github/
│   └── workflows/
│       ├── ci-cd.yml         # CI build, test & package verification
│       ├── release.yml       # Tag-triggered SemVer release & package publishing
│       ├── dotnet.yml        # .NET build & test workflow
│       └── codeql.yml        # CodeQL security scanning
├── src/                      # .NET Projects (.NET 10)
│   ├── Charon.Api/           # Web API project
│   └── Charon.*/             # Libraries, Generators, and CLIs
│
├── tests/                    # .NET Unit Tests
├── frontend/                 # Next.js + React
│   ├── app/                  # Next.js App Router Pages
│   ├── components/           # React Components
│   ├── lib/                  # API-Clients, Hooks
│   ├── public/               # Static Assets
│   └── styles/               # Tailwind CSS
│
├── docker/                   # Dockerfiles for both parts
├── Directory.Build.props     # Shared NuGet metadata & Nerdbank.GitVersioning setup
├── version.json              # Global SemVer major.minor.patch configuration
├── docker-compose.yml
└── README.md
```
# Update

run `./update_dev.sh`

# Frontend Setup
Inside the `frontend` folder:
```
npx create-next-app@latest .
```
Add styling:
```
npm install tailwindcss @tailwindcss/forms @tailwindcss/typography
```
Add API Helper:
```
npm install axios @tanstack/react-query
```

# OAuth configuration
Create or edit `.env.local`:
```
GOOGLE_CLIENT_ID=
GOOGLE_CLIENT_SECRET=
GITHUB_CLIENT_ID=
GITHUB_CLIENT_SECRET=
APPLE_CLIENT_ID=
APPLE_CLIENT_SECRET=
BATTLENET_CLIENT_ID=
BATTLENET_CLIENT_SECRET=
NEXTAUTH_SECRET=long-random-string-see-below
NEXTAUTH_URL=http://localhost:3000
```

Set `NEXTAUTH_SECRET` with:
```
openssl rand -base64 32
```

# Deployment
Secrets to set in the repo:
- `AZURE_PUBLISH_PROFILE` (check Azure Portal)
- or `AWS_ACCESS_KEY_ID` + `AWS_SECRET_ACCESS_KEY` (if AWS ECS is used)
- optional `DOCKERHUB_USERNAME` + `DOCKERHUB_TOKEN`, if Docker Hub instead of GHCR is used

# Versioning & Automatic Package Publishing

All `.NET` libraries (`Charon.Core`, `Charon.Dojo`, `Charon.Elastic`, `Charon.Hosting`, `Charon.Generator`, `Charon.Console.Generator`) use Semantic Versioning 2.0 via **Nerdbank.GitVersioning** configured in [version.json](version.json) and [Directory.Build.props](Directory.Build.props).

- Non-library applications (`Charon.Api`, `Charon.Cli`, `Charon.Elastic.Cli`) and test projects (`tests/*`) set `<IsPackable>false</IsPackable>` so only libraries are packed into `.nupkg` artifacts.
- **Per-project versions (with global fallback)**: Any project can override the global [version.json](version.json) by either:
  1. Adding a project-local `src/<Project>/version.json` with `{ "inherit": true, "version": "1.2.0" }` (recommended; inherits shared NBGV settings from root `version.json`), or `frontend/version.json` for the Next.js frontend, or
  2. Setting `<ProjectVersion>1.2.0</ProjectVersion>` inside `src/<Project>/<Project>.csproj`.
  If neither is defined, the project automatically uses the global repo [version.json](version.json) (with `frontend/package.json` used only as an offline fallback when building `./frontend` outside the full repository context, e.g. Docker).
- **Frontend runtime/build version**: [next.config.ts](frontend/next.config.ts) injects `NEXT_PUBLIC_APP_VERSION`, `NEXT_PUBLIC_APP_BUILD_NUMBER`, `NEXT_PUBLIC_APP_COMMIT_SHA`, and `NEXT_PUBLIC_APP_INFORMATIONAL_VERSION` (exported via [version.ts](frontend/lib/version.ts)) using the same `<version>+build.<buildNumber>.<commit>` SemVer format.
- **Build number & commit metadata**:
  - Uses `GITHUB_RUN_NUMBER` in GitHub Actions (and `GitVersionHeight` for local builds).
  - `FileVersion` / `AssemblyFileVersion` includes the build number (`MAJOR.MINOR.PATCH.BUILD_NUMBER`, e.g. `1.0.0.42`).
  - `AssemblyInformationalVersion` / `InformationalVersion` uses 3-part SemVer 2.0 with build number and 10-character Git commit hash build metadata (`MAJOR.MINOR.PATCH+build.BUILD_NUMBER.COMMIT_HASH`, e.g. `1.0.0+build.42.0f0d84e4dc`).
- NuGet packages use clean SemVer on `main`, `v*`, and `<Project>/v*` tags (e.g. `1.0.0`, or `1.0.0-rc.1`) and `-g<commit>` prerelease suffixes on feature/PR branches.

## One-Time GitHub Setup

1. **Workflow Permissions**:
   In GitHub under **Settings → Actions → General → Workflow permissions**, ensure GitHub Actions is allowed to run workflows with repository `contents: write`, `packages: write`, and `id-token: write` permissions declared in [release.yml](.github/workflows/release.yml).
2. **GitHub Packages (automatic)**:
   [release.yml](.github/workflows/release.yml) publishes all `.nupkg` files to GitHub Packages (`https://nuget.pkg.github.com/<owner>/index.json`) automatically using `${{ github.token }}`. No extra secret is required.
3. **NuGet.org via Trusted Publishing (optional, keyless OIDC)**:
   [release.yml](.github/workflows/release.yml) uses OpenID Connect (`NuGet/login@v1` with `id-token: write`) to mint a short-lived NuGet.org API key without storing any long-lived `NUGET_API_KEY` secret:
   - Open [nuget.org/account/trustedpublishing](https://www.nuget.org/account/trustedpublishing) and create a new **Trusted Publishing Policy**:
     - **Policy Name**: e.g., `Charon Release`
     - **Package Owner**: your NuGet.org username (or organization)
     - **Repository Owner**: `montague247`
     - **Repository**: `Charon`
     - **Workflow File**: `release.yml` (filename only, without `.github/workflows/`)
     - **Environment**: leave blank (unless you add a matching `environment:` to the `publish-packages` job in [release.yml](.github/workflows/release.yml))
   - In GitHub under **Settings → Secrets and variables → Actions → Variables** (or **Secrets**), add `NUGET_USER` set to your NuGet.org profile username (not email).
   - If you previously configured a static `NUGET_API_KEY` secret, remove it from GitHub repository secrets and revoke the old key on nuget.org.
   - When `NUGET_USER` is unset, the NuGet.org publishing step is skipped automatically.

## Creating a Release

Run the interactive release helper script from the repository root:
```bash
./release.sh
# or for a single project (e.g. Charon.Core or frontend):
./release.sh --project Charon.Core
./release.sh --project frontend
```
It displays the current version (global [version.json](version.json) or the project override), prompts for the new SemVer version, updates and commits the version file (if changed), pushes the branch, and creates and pushes the matching `v*` (or `<Project>/v*`) Git tag.

Or manually:
1. Update `"version"` in [version.json](version.json) (for a global release) or `src/<Project>/version.json` / `<ProjectVersion>` (for a single project, e.g., `"1.0.0"` → `"1.1.0"` or `"1.1.0-rc.1"`) and commit/merge to `main`:
   ```bash
   git add version.json
   git commit -m "chore(release): bump version to 1.1.0"
   git push origin main
   ```
2. Create and push the matching `v*` (or `<Project>/v*`) Git tag:
   ```bash
   git tag v1.1.0
   git push origin v1.1.0
   ```
3. Pushing a `v*` or `<Project>/v*` tag triggers [release.yml](.github/workflows/release.yml), which automatically:
   - Validates that the tag is valid SemVer 2.0 and matches the project's version (falling back to global [version.json](version.json)).
   - Restores, builds, tests, and packs the target `.NET` library or all libraries (`dotnet pack --configuration Release --no-build`), and builds `./frontend` on global `v*` releases.
   - Creates a GitHub Release with `SemVer: <version>+build.<run_number>.<commit>` notes, auto-generated changelog, and attached `.nupkg` files (marked as prerelease if the tag contains `-`).
   - Publishes all `.nupkg` packages to GitHub Packages (and to NuGet.org via OIDC Trusted Publishing if `NUGET_USER` is configured).

## Local Packaging & Consuming Packages

To test package building locally:
```bash
dotnet pack ./src --configuration Release --output ./artifacts/packages
```

To install packages from GitHub Packages locally (using a GitHub Personal Access Token with `read:packages`):
```bash
dotnet nuget add source "https://nuget.pkg.github.com/montague247/index.json" \
  --name github-charon \
  --username <github-username> \
  --password <github-pat> \
  --store-password-in-clear-text
```

# Ollama

## Start model
```bash
ollama run mistral
```
## Show models

```bash
ollama list
```

## Start local API server
```bash
ollama serve
```
→ `http://localhost:11434`

# Using Continue as AI agent

- Install `Continue` as an extension
- Edit `~/.continue/config.json`:
```json
{
  "models": [
    {
      "title": "Local Llama",
      "provider": "ollama",
      "model": "llama3.2:3b"
    }
  ]
}
```