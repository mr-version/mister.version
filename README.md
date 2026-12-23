# Mister.Version

![version](https://img.shields.io/badge/version-3.1.1-blue.svg)
![.NET](https://img.shields.io/badge/.NET-8.0-purple.svg)
![License](https://img.shields.io/badge/license-MIT-green.svg)

A sophisticated automatic versioning system for .NET monorepos built on MSBuild with enhanced support for development workflows and feature branches. Mister.Version (MR Version → MonoRepo Version) provides intelligent, change-based versioning that increases version numbers only when actual changes are detected in a project or its dependencies.

## ✨ What's New in v3.1.1

- **Much faster in large monorepos**: Projects share one read of the git history and tags. A first MSBuild build of 675 projects in azure-sdk-for-net takes about 10 seconds instead of 167
- **Faster reports and `HasChangesTask`**: Feature and dev branches, file patterns and conventional commits gain the most
- **Same versions**: Calculated versions do not change

## ✨ What's New in v3.1.0

- **Only changed projects get a new version**: With a new `baseVersion` or a new release branch, a project keeps its last released version until it or one of its (transitive) dependencies changes. Tagging one project no longer hides another project's pending change
- **⚠️ Release branches**: Creating a release branch such as `release/9.0` no longer gives unchanged projects the branch's version
- **`HasChangesTask`**: Compares with the last release on release branches too, and ignores tags that are not reachable from HEAD
- **Changelog from MSBuild**: `MonoRepoGenerateChangelog` is implemented
- **All platforms**: The package ships libgit2 for every supported OS and architecture
- **CLI and MSBuild parity**: Both evaluate project references like MSBuild and report the same versions
- **Security**: System.Text.Json and YamlDotNet updated for high-severity advisories

## ✨ What's New in v3.0.0

- **📅 Calendar Versioning (CalVer) Support**: Use date-based versioning (e.g., 2025.11.0) as an alternative to SemVer. Supports YYYY.MM.PATCH, YY.0M.PATCH, YYYY.WW.PATCH formats. Perfect for time-based releases!
- **📋 Version Policies (Lock-Step & Grouped)**: Coordinate versions across projects with lock-step, grouped, or independent versioning strategies
- **🎯 Conventional Commits Support**: Automatic semantic version bump detection based on commit message conventions (BREAKING CHANGE → major, feat → minor, fix → patch)
- **📝 Automatic Changelog Generation**: Generate beautiful changelogs from commit history in Markdown, Plain Text, or JSON formats
- **🔧 Git Integration Enhancements**: Shallow clone support, custom tag patterns, submodule detection, branch metadata, and tag ancestry validation
- **📂 File Pattern-Based Change Detection**: Smart versioning based on which files changed (major/minor/patch patterns)
- **📁 Additional Directory Monitoring**: Monitor shared directories and external modules for changes that trigger version bumps
- **🏗️ Refactored Architecture**: Shared core library between MSBuild task and CLI tool
- **🔧 Dev Branch Support**: Development branches now increment patch versions like main branches
- **📊 Enhanced Feature Branches**: Feature branches include commit height in versioning (e.g., `v3.0.4-feature.1-{git-hash}`)
- **📄 JSON Reporting**: Full JSON report generation capability
- **🎯 Improved Change Detection**: Better detection of dependency changes and package updates
- **🧪 Enhanced Testing**: Comprehensive test coverage for core functionality
- **📊 Dependency Graph Visualization**: Generate visual dependency graphs in Mermaid, DOT, and ASCII formats

## Architecture

The solution is now structured with a shared core library:

```
Mister.Version.Core/          # Shared versioning logic
├── Models/                   # Data models and enums
├── Services/                 # Core services (Git, Versioning, Reporting)
└── Mister.Version.Core.csproj

Mister.Version/               # MSBuild task
├── MonoRepoVersionTask.cs    # MSBuild integration
└── Mister.Version.csproj

Mister.Version.CLI/           # Command-line tool
├── Program.cs                # CLI interface
└── Mister.Version.CLI.csproj
```

## Features

- **Calendar Versioning (CalVer) Support**: 📅 **NEW** - Date-based versioning alternative to SemVer with multiple format options
- **Version Policies**: 📋 **NEW** - Lock-step, grouped, or independent versioning strategies for coordinating project releases
- **Conventional Commits Support**: 🎯 **NEW** - Intelligent semantic versioning based on commit message conventions
- **Automatic Changelog Generation**: 📝 **NEW** - Generate changelogs automatically from conventional commits
- **File Pattern-Based Change Detection**: 📂 **NEW** - Smart versioning based on which files changed (ignore docs, force major for public API changes)
- **Change-Based Versioning**: Version numbers only increment when actual code changes are detected
- **Dependency-Aware**: Automatically bumps versions when dependencies change
- **Enhanced Branch Support**: Different versioning strategies for main, dev, release, and feature branches
- **Feature Branch Commit Height**: Feature branches include commit count for better traceability
- **Package Lock Detection**: Detects changes in dependencies via packages.lock.json
- **Project Type Filtering**: Skip versioning for test projects and non-packable projects
- **Multiple Output Formats**: Text, JSON, CSV, and dependency graph reporting
- **MSBuild Integration**: Seamlessly integrates with your build process
- **Zero-Commit Approach**: No need to commit version changes to your repo
- **Customizable**: Extensive configuration options

## How It Works

MonoRepo Versioning uses Git history to intelligently determine when to increment versions. At build time, it:

1. Identifies the current branch type (main, dev, release, feature)
2. Determines the base version from tags and branch context
3. Checks for changes in the project and its dependencies
4. Applies appropriate versioning rules based on context
5. Injects the calculated version into MSBuild properties

### Enhanced Versioning Rules

- **Main Branch**: Commits to main increment the patch version by default (8.2.0 → 8.2.1)
  - With conventional commits enabled: Analyzes commit messages to determine bump type
- **Dev Branch**: Dev branches produce a prerelease with the commit height (8.2.0 → 8.2.1-dev.3)
  - With conventional commits enabled: Analyzes commit messages to determine bump type
- **Release Branches**: Final versions within the branch's major.minor (`release/7.3` at 7.3.1 → 7.3.2). A release
  branch whose name holds no version (`release/next`, `release/foo`) is versioned like the main branch. A project
  without changes since its last release keeps that version; the branch's version starts with its first change
- **Feature Branches**: Prerelease named after the branch with the commit height (8.2.0 → 8.2.1-feature-name.3).
  `feature/`, `bugfix/` and `hotfix/` prefixes are removed; a numeric name loses leading zeros so the version stays
  valid SemVer (`feature/0042` → `8.2.1-42.3`). Without any version tag yet, the height counts all commits
- **Detached HEAD** (the default checkout in most CI systems): the branch is taken from `MonoRepoBranchName`,
  else from the CI system's variables when they describe the checked-out commit (GitHub Actions, GitLab, Azure
  Pipelines, Jenkins, Bitbucket), else from a branch whose tip is HEAD; otherwise it is versioned as `-no-branch`.
  `MonoRepoBranchName` / `--branch` accept `main`, `refs/heads/main`, `refs/remotes/origin/main` or `origin/main`
- **Dependencies**: a project is bumped when its own directory, any **direct or transitive** `ProjectReference`,
  or an additional monitored path changed since its base tag

### Conventional Commits for Semantic Versioning

✨ **NEW** - Mister.Version now supports automatic semantic version bump detection based on commit message conventions. When enabled, it analyzes commit messages to intelligently determine whether to bump major, minor, or patch versions.

#### How It Works

When conventional commits are enabled, the tool analyzes commit messages since the last version tag:

```bash
# These commits trigger MAJOR version bumps (1.0.0 → 2.0.0)
git commit -m "feat!: remove deprecated API"
git commit -m "fix: resolve bug

BREAKING CHANGE: The authentication flow has changed."

# These commits trigger MINOR version bumps (1.0.0 → 1.1.0)
git commit -m "feat: add new dashboard feature"
git commit -m "feature: implement user profiles"

# These commits trigger PATCH version bumps (1.0.0 → 1.0.1)
git commit -m "fix: resolve login bug"
git commit -m "bugfix: patch security issue"
git commit -m "perf: optimize database queries"
git commit -m "refactor: clean up authentication code"

# These commits are IGNORED for versioning
git commit -m "chore: update dependencies"
git commit -m "docs: update README"
git commit -m "style: format code"
git commit -m "test: add unit tests"
git commit -m "ci: update pipeline"
```

#### Commit Message Format

The tool supports the Angular conventional commits specification:

```
<type>[optional scope][optional !]: <description>

[optional body]

[optional footer(s)]
```

**Examples:**
- `feat: add user authentication` → Minor version bump
- `feat(api): add pagination support` → Minor version bump (with scope)
- `fix: resolve memory leak` → Patch version bump
- `feat!: redesign API` → Major version bump (breaking change indicator)
- `fix: resolve bug\n\nBREAKING CHANGE: API changed` → Major version bump (breaking change footer)

#### Default Patterns

| Bump Type | Default Patterns | Example |
|-----------|-----------------|---------|
| **Major** | `BREAKING CHANGE:`, `!:` | `feat!: remove old API` |
| **Minor** | `feat:`, `feature:` | `feat: add dashboard` |
| **Patch** | `fix:`, `bugfix:`, `perf:`, `refactor:` | `fix: resolve bug` |
| **None** | `chore:`, `docs:`, `style:`, `test:`, `ci:` | `chore: update deps` |

#### Priority Rules

When multiple commits exist, the highest priority bump type wins:
1. **Major** (breaking changes) takes precedence over everything
2. **Minor** (features) takes precedence over patch
3. **Patch** (fixes) is the baseline
4. **None** (ignored commits) doesn't affect versioning

**Example:** If you have commits `fix: bug`, `feat: feature`, and `feat!: breaking`, the result is a **major** version bump.

#### CLI Output

The CLI tool shows detailed analysis when conventional commits are enabled:

```bash
$ mr-version version -p src/MyProject/MyProject.csproj -d

Version: 2.0.0
Previous Version: 1.2.3
Version Changed: Yes
Change Reason: Main branch: Incrementing major version (breaking change detected)

Conventional Commits Analysis: Enabled
Detected Bump Type: Major

Analyzed Commits:
  Major (1):
    - abc1234: feat!: redesign authentication API
      Breaking change detected (! indicator)

  Minor (2):
    - def5678: feat: add user profiles
    - ghi9012: feature: implement dashboard

  Patch (3):
    - jkl3456: fix: resolve login bug
    - mno7890: perf: optimize queries
    - pqr1234: refactor: clean up code

  Ignored (2):
    - stu5678: chore: update dependencies
    - vwx9012: docs: update README
```

### File Pattern-Based Change Detection

✨ **NEW** - Control version bumps based on which files changed. Perfect for ignoring documentation-only changes or forcing major bumps for public API changes.

#### How It Works

When file pattern detection is enabled, Mister.Version analyzes changed files and applies significance rules:

```bash
# Documentation-only changes - NO version bump
# Changed: README.md, docs/guide.md
dotnet build
# Result: No version bump (files matched ignore patterns)

# Public API changes - MAJOR version bump
# Changed: src/PublicApi/IUserService.cs
dotnet build
# Result: Major bump 2.0.0 → 3.0.0 (even if commit says "fix:")

# Feature file changes - MINOR version bump
# Changed: src/Features/Authentication.cs
dotnet build
# Result: Minor bump 2.0.0 → 2.1.0

# Combined with conventional commits (takes highest)
# Commit: fix: resolve bug (patch)
# Changed: src/PublicApi/IService.cs (major pattern)
# Result: MAJOR bump (file pattern overrides commit message)
```

#### Configuration

**Via MSBuild:**

```xml
<PropertyGroup>
  <!-- Enable file pattern-based change detection -->
  <MonoRepoChangeDetectionEnabled>true</MonoRepoChangeDetectionEnabled>

  <!-- Ignore documentation changes (won't trigger version bumps) -->
  <MonoRepoIgnoreFilePatterns>**/*.md;**/docs/**;**/*.txt;**/.editorconfig</MonoRepoIgnoreFilePatterns>

  <!-- Force major version for public API changes -->
  <MonoRepoMajorFilePatterns>**/PublicApi/**;**/Contracts/**;**/Interfaces/**</MonoRepoMajorFilePatterns>

  <!-- Force minor version for new features -->
  <MonoRepoMinorFilePatterns>**/Features/**</MonoRepoMinorFilePatterns>

  <!-- Force patch version for internal changes -->
  <MonoRepoPatchFilePatterns>**/Internal/**;**/Utils/**</MonoRepoPatchFilePatterns>

  <!-- Source-only mode: ignore all non-source changes -->
  <MonoRepoSourceOnlyMode>false</MonoRepoSourceOnlyMode>
</PropertyGroup>
```

**Via YAML:**

```yaml
changeDetection:
  enabled: true

  # Ignore patterns (won't trigger version bumps)
  ignorePatterns:
    - "**/*.md"           # All markdown files
    - "**/docs/**"        # Documentation folder
    - "**/*.txt"          # Text files
    - "**/.editorconfig"  # Editor config
    - "**/.gitignore"     # Git ignore files

  # Major version patterns (breaking changes)
  majorPatterns:
    - "**/PublicApi/**"   # Public API folder
    - "**/Contracts/**"   # Contract definitions
    - "**/Interfaces/**"  # Public interfaces

  # Minor version patterns (new features)
  minorPatterns:
    - "**/Features/**"    # New features

  # Patch version patterns (bug fixes)
  patchPatterns:
    - "**/Internal/**"    # Internal code
    - "**/Utils/**"       # Utility code

  # Source-only mode
  sourceOnlyMode: false
```

#### Pattern Syntax

Supports glob patterns with these wildcards:

| Pattern | Description | Example Matches |
|---------|-------------|-----------------|
| `*` | Matches any characters except `/` | `*.md` matches `README.md` |
| `**` | Matches any number of directories | `**/docs/**` matches `src/docs/api.md` |
| `?` | Matches any single character | `test.??` matches `test.cs` |

#### Pattern Priority Rules

1. **Ignore patterns** are evaluated first (highest priority)
2. **Major patterns** take precedence over minor/patch
3. **Minor patterns** take precedence over patch
4. **Patch patterns** are the baseline
5. **Unclassified files** default to patch (or `MinimumBumpType` if configured)

**Example:**

```
Changed files:
- README.md              → Ignored (matches **/*.md)
- src/PublicApi/IFoo.cs  → Major (matches **/PublicApi/**)
- src/Features/Bar.cs    → Minor (matches **/Features/**)
- src/Internal/Baz.cs    → Patch (matches **/Internal/**)

Result: MAJOR version bump (highest priority wins)
```

#### Integration with Conventional Commits

When both conventional commits AND file pattern detection are enabled, **both are analyzed** and the **higher bump type wins**:

```
Scenario 1:
  Commit: chore: update (ignored)
  Files: src/Features/Auth.cs (minor pattern)
  Result: MINOR bump

Scenario 2:
  Commit: feat: add feature (minor)
  Files: src/PublicApi/IService.cs (major pattern)
  Result: MAJOR bump

Scenario 3:
  Commit: fix: resolve bug (patch)
  Files: README.md (ignored)
  Result: PATCH bump

Scenario 4:
  Commit: docs: update (ignored)
  Files: docs/guide.md (ignored)
  Result: NO version bump
```

#### Source-Only Mode

Enable `SourceOnlyMode` to ignore ALL documentation, test, and configuration changes:

```xml
<MonoRepoSourceOnlyMode>true</MonoRepoSourceOnlyMode>
```

In this mode:
- Only changes to files NOT matching ignore patterns will trigger version bumps
- Perfect for libraries where docs/tests don't warrant new versions
- Combine with ignore patterns for fine-grained control

#### Additional Directory Monitoring

Monitor changes in directories outside your project directory. This is useful when your project depends on shared libraries, common utilities, or external modules that should trigger version bumps.

**Use Cases:**
- Shared code libraries used by multiple projects
- Common utilities or helper directories
- External modules included in your build
- Monorepo shared resources

**Via MSBuild:**

```xml
<PropertyGroup>
  <!-- Monitor additional directories for changes -->
  <MonoRepoAdditionalMonitorPaths>../shared/common;../libs/core;/absolute/path/to/utils</MonoRepoAdditionalMonitorPaths>

  <!-- These paths respect file pattern rules -->
  <MonoRepoIgnoreFilePatterns>**/*.md;**/docs/**</MonoRepoIgnoreFilePatterns>
  <MonoRepoMajorFilePatterns>**/PublicApi/**</MonoRepoMajorFilePatterns>
</PropertyGroup>
```

**Via YAML (per-project):**

```yaml
projects:
  MyApi:
    # Project-specific additional paths
    additionalMonitorPaths:
      - "../shared/common"
      - "../libs/authentication"
      - "/absolute/path/to/contracts"

  MyWeb:
    # Different paths for different projects
    additionalMonitorPaths:
      - "../shared/frontend"
      - "../libs/ui-components"
```

**How It Works:**

1. Changes in additional directories are detected alongside project changes
2. File pattern rules (major/minor/patch/ignore) apply to additional paths
3. Both absolute and relative paths are supported
4. Paths are relative to repository root when using relative paths
5. Multiple paths can be specified (semicolon-separated in MSBuild, list in YAML)

**Example:**

```bash
# Project structure:
# /monorepo
#   /projects
#     /MyApi        (monitors /shared/common)
#   /shared
#     /common       (contains shared utilities)

# Change shared/common/Utils.cs
cd /monorepo/projects/MyApi
dotnet build

# Result: MyApi version bumps because shared/common changed
# If Utils.cs matches majorPatterns → MAJOR bump
# If Utils.cs matches minorPatterns → MINOR bump
# Otherwise → PATCH bump (or ignored if matches ignorePatterns)
```

**Configuration Priority:**

When both MSBuild properties and YAML config specify additional paths:
1. YAML project-specific paths are loaded
2. MSBuild property paths are added/merged
3. Duplicates are automatically removed

### Git Integration Enhancements

Mister.Version includes advanced Git repository integration features to handle various repository scenarios.

#### Shallow Clone Support

Works seamlessly with repositories cloned using `git clone --depth N`:

```xml
<PropertyGroup>
  <!-- Enabled by default -->
  <MonoRepoShallowCloneSupport>true</MonoRepoShallowCloneSupport>

  <!-- Optional: Fallback version when history is unavailable -->
  <MonoRepoShallowCloneFallbackVersion>1.0.0</MonoRepoShallowCloneFallbackVersion>
</PropertyGroup>
```

Features:
- Automatically detects shallow clones
- Emits warning `MRV001` when the clone is shallow and no version tag is reachable (otherwise every project
  silently falls back to `0.1.0`); fetch the history and tags, e.g. `actions/checkout` with `fetch-depth: 0`
- Uses fallback version when tags aren't available
- Perfect for CI/CD pipelines with shallow checkouts

#### Custom Tag Patterns

Define custom tag naming conventions per project:

```xml
<PropertyGroup>
  <!-- Format: ProjectName={name}-{prefix}{version} -->
  <MonoRepoCustomTagPatterns>
    MyLib={name}_{prefix}{version};
    MyApp={name}/{prefix}{version}
  </MonoRepoCustomTagPatterns>
</PropertyGroup>
```

Supported placeholders:
- `{name}`: Project name
- `{prefix}`: Tag prefix (e.g., "v")
- `{version}`: Semantic version

#### Submodule Change Detection

Track changes in Git submodules:

```xml
<PropertyGroup>
  <MonoRepoSubmoduleSupport>true</MonoRepoSubmoduleSupport>
</PropertyGroup>
```

Monitors:
- `.gitmodules` file changes
- Submodule pointer updates (gitlink changes)
- Triggers version bumps when submodules are updated

#### Branch Metadata in Versions

Include branch names in version build metadata:

```xml
<PropertyGroup>
  <MonoRepoIncludeBranchInMetadata>true</MonoRepoIncludeBranchInMetadata>
</PropertyGroup>
```

Example outputs:
- `1.2.3+auth-feature` (on feature/auth-feature branch)
- `1.2.3+bugfix-login` (on bugfix/login-issue branch)
- `1.2.3` (on main/master - no metadata added)

Branch names are sanitized:
- Common prefixes removed (feature/, hotfix/, bugfix/)
- Invalid characters replaced with hyphens
- Truncated to 20 characters max

#### Tag Ancestry Validation

Ensure version tags are reachable from current branch:

```xml
<PropertyGroup>
  <!-- Enabled by default -->
  <MonoRepoValidateTagAncestry>true</MonoRepoValidateTagAncestry>
</PropertyGroup>
```

Benefits:
- Filters out tags not in current branch's history
- Prevents using versions from unmerged branches
- Automatically disabled for shallow clones
- Ensures accurate version calculation

### Feature Branch Versioning

Feature branches use the next patch version of their base tag as a prerelease named after the branch:

```
Format: {next-patch-version}-{branch-name}.{commit-height}
Example: 3.0.5-awesome-feature.1   (base tag v3.0.4, branch feature/awesome-feature)
```

Where:
- `3.0.5` is the base version from the last tag, with the patch incremented
- `awesome-feature` is the normalized branch name (the `feature/` prefix is removed)
- `1` is the number of commits since the base tag

Set `MonoRepoIncludeBranchInMetadata=true` to also add `+<branch>` build metadata.

## Getting Started

### Prerequisites

- .NET SDK 8.0 or later (`dotnet build`), or Visual Studio 2022+ / MSBuild.exe (x86, x64 or ARM64)
- A git repository (git itself does not need to be installed; libgit2 is bundled)
- Supported hosts: Windows x64/x86/ARM64, Linux x64/ARM64/ARM (glibc and musl/Alpine), macOS x64/Apple Silicon

### Installation

#### Option 1: NuGet Package

```bash
dotnet add package Mister.Version --version 3.1.1
```

#### Option 2: CLI Tool

```bash
dotnet tool install --global Mister.Version.CLI --version 3.1.1
```

### Basic Setup

1. Reference the package from every project, typically in a `Directory.Build.props` at the repository root
   (NuGet imports the package's build logic automatically; no `<Import>` is needed):

```xml
<Project>
  <ItemGroup>
    <PackageReference Include="Mister.Version" Version="3.*" PrivateAssets="all" />
  </ItemGroup>
</Project>
```

2. Create an initial version tag for your repository:

```bash
git tag v1.0.0
```

3. Build your solution:

```bash
dotnet build
```

The tool will automatically calculate and apply versions to your assemblies and packages.

### Quick Start: Enable Conventional Commits

To enable automatic semantic versioning based on commit messages:

1. Add to your project file or Directory.Build.props:

```xml
<PropertyGroup>
  <MonoRepoConventionalCommitsEnabled>true</MonoRepoConventionalCommitsEnabled>
</PropertyGroup>
```

2. Use conventional commit messages:

```bash
# Minor version bump (new feature)
git commit -m "feat: add user authentication"

# Patch version bump (bug fix)
git commit -m "fix: resolve login issue"

# Major version bump (breaking change)
git commit -m "feat!: redesign API"
```

3. Build and see semantic versioning in action:

```bash
dotnet build
```

The version will be automatically incremented based on your commit types!

## CLI Usage

The CLI tool provides comprehensive reporting and single-project version calculation:

### Generate Version Report

```bash
# Generate a text report
mr-version report

# Generate JSON report
mr-version report -o json -f versions.json

# Include test projects and detailed info
mr-version report --include-test-projects --include-commits

# Generate CSV for analysis
mr-version report -o csv -f report.csv

# Generate dependency graph
mr-version report -o graph

# Generate Mermaid graph for GitHub
mr-version report -o graph --graph-format mermaid

# Generate DOT graph for Graphviz
mr-version report -o graph --graph-format dot -f dependencies.dot

# Generate ASCII tree in console
mr-version report -o graph --graph-format ascii

# Show only changed projects in graph
mr-version report -o graph --changed-only
```

#### CLI Options

| Option | Description | Default |
|--------|-------------|---------|
| `-r, --repo` | Repository root path | Current directory |
| `-p, --project-dir` | Projects directory | Repository root |
| `-o, --output` | Output format (text, json, csv, graph) | `text` |
| `-f, --file` | Output file path | Console |
| `-b, --branch` | Version as if on this branch (e.g. for detached-HEAD CI checkouts) | Current branch |
| `-t, --tag-prefix` | Tag prefix (a `tagPrefix` in `mr-version.yml` takes precedence) | `v` |
| `--include-commits` | Include commit information | `true` |
| `--include-dependencies` | Include dependency information | `true` |
| `--include-test-projects` | Include test projects | `false` |
| `--include-non-packable` | Include non-packable projects | `false` |
| `--graph-format` | Graph format (mermaid, dot, ascii) | `mermaid` |
| `--show-versions` | Show version numbers in graph nodes | `true` |
| `--changed-only` | Show only projects with changes | `false` |

Boolean options accept a bare flag (`--changed-only`) or an explicit value (`--changed-only true|false`,
`--show-versions=false`), so options that default to `true` can be turned off.

### Calculate Single Project Version

```bash
# Get version for specific project
mr-version version -p src/MyProject/MyProject.csproj

# Detailed output with reasoning
mr-version version -p src/MyProject/MyProject.csproj -d

# JSON output for automation
mr-version version -p src/MyProject/MyProject.csproj -j

# Version as if on a given branch, adding extra dependency directories
mr-version version -p src/MyProject/MyProject.csproj -b main --dependencies shared/common
```

The CLI computes the same versions as the MSBuild task: transitive project references are detected
automatically, and projects are packable unless `IsPackable=false` and test projects when `IsTestProject=true`
or they reference `Microsoft.NET.Test.Sdk` (including values set in `Directory.Build.props`). MSBuild properties
set only in project files (e.g. `MonoRepoConventionalCommitsEnabled`) are not read by the CLI; put shared settings
in `mr-version.yml` so both agree.

### Generate Changelog

✨ **NEW** - Automatically generate changelogs from conventional commits:

```bash
# Generate changelog from last tag to HEAD
mr-version changelog

# Generate for specific version range
mr-version changelog --from 2.2.0 --to 2.3.0

# Output to file
mr-version changelog --output-file CHANGELOG.md

# Different output formats
mr-version changelog --output markdown  # Default, GitHub-friendly
mr-version changelog --output text      # Plain text
mr-version changelog --output json      # Structured JSON

# With repository URL for clickable links
mr-version changelog --repo-url https://github.com/owner/repo

# Customize output
mr-version changelog --include-authors --include-commits --include-issues

# For monorepo - specify project
mr-version changelog --project MyProject
```

#### Changelog CLI Options

| Option | Description | Default |
|--------|-------------|---------|
| `-r, --repo` | Repository root path | Current directory |
| `-p, --project` | Project name or project file; limits the changelog to commits touching that project | None |
| `-f, --from` | Start version tag | Previous tag |
| `-t, --to` | End version tag | HEAD |
| `-o, --output` | Output format (markdown, text, json) | `markdown` |
| `--output-file` | Output file path | Console |
| `--repo-url` | Repository URL for links | None |
| `--include-authors` | Include commit authors | `false` |
| `--include-commits` | Include commit links | `true` |
| `--include-issues` | Include issue references | `true` |
| `--include-prs` | Include PR references | `true` |
| `--group-breaking` | Group breaking changes separately | `true` |

The boolean options accept `true`/`false` values, and settings from the `changelog:` section of `mr-version.yml`
apply unless the option is given explicitly.

#### Example Changelog Output

**Markdown format:**

```markdown
## v2.3.0 (2025-11-20)

**Minor release** - 15 commit(s) by 4 contributor(s)

### 💥 Breaking Changes

- **api:** remove deprecated endpoints [#42](https://github.com/owner/repo/issues/42) ([abc1234](https://github.com/owner/repo/commit/abc1234))
  > ⚠️ **BREAKING:** The /v1/users endpoint has been removed. Use /v2/users instead.

### 🚀 Features

- **core:** add conventional commits support ([def5678](https://github.com/owner/repo/commit/def5678))
- **cli:** add changelog generation (#45) ([ghi9012](https://github.com/owner/repo/commit/ghi9012))
- **msbuild:** add version bump detection ([jkl3456](https://github.com/owner/repo/commit/jkl3456))

### 🐛 Bug Fixes

- **git:** resolve memory leak in git service #43 ([mno7890](https://github.com/owner/repo/commit/mno7890))
- **cli:** fix JSON output formatting ([pqr1234](https://github.com/owner/repo/commit/pqr1234))

### ⚡ Performance

- **core:** optimize commit analysis ([stu5678](https://github.com/owner/repo/commit/stu5678))

### 📝 Documentation

- update README with new features ([vwx9012](https://github.com/owner/repo/commit/vwx9012))
```

**JSON format:**

```json
{
  "version": "2.3.0",
  "previousVersion": "2.2.0",
  "date": "2025-11-20T10:30:00Z",
  "projectName": null,
  "totalCommits": 15,
  "contributorCount": 4,
  "contributors": ["Alice", "Bob", "Charlie", "Diana"],
  "bumpType": "Minor",
  "sections": [
    {
      "title": "Breaking Changes",
      "emoji": "💥",
      "order": 1,
      "entries": [
        {
          "commitSha": "abc1234",
          "type": "feat",
          "scope": "api",
          "description": "remove deprecated endpoints",
          "isBreakingChange": true,
          "breakingChangeDescription": "The /v1/users endpoint has been removed",
          "issueReferences": ["42"],
          "bumpType": "Major"
        }
      ]
    }
  ]
}
```

**Plain text format:**

```
v2.3.0 (2025-11-20)
============================================================

MINOR release - 15 commit(s) by 4 contributor(s)

Breaking Changes
----------------

  * [api] remove deprecated endpoints (#42) (abc1234)
    WARNING: The /v1/users endpoint has been removed. Use /v2/users instead.

Features
--------

  * [core] add conventional commits support (def5678)
  * [cli] add changelog generation (#45) (ghi9012)
  * [msbuild] add version bump detection (jkl3456)

Bug Fixes
---------

  * [git] resolve memory leak in git service (#43) (mno7890)
  * [cli] fix JSON output formatting (pqr1234)
```

## Calendar Versioning (CalVer) Support

📅 **NEW in v3.0** - Mister.Version now supports Calendar Versioning (CalVer) as an alternative to Semantic Versioning (SemVer). CalVer is a date-based versioning scheme commonly used by projects like Ubuntu, Windows, and many others.

### What is CalVer?

Calendar Versioning uses date-based version numbers instead of arbitrary increments. For example:
- `2025.11.0` - Released in November 2025 (first release)
- `2025.11.5` - Released in November 2025 (sixth release)

### Supported CalVer Formats

Mister.Version supports four CalVer formats:

| Format | Description | Example | Use Case |
|--------|-------------|---------|----------|
| `YYYY.MM.PATCH` | Full year, month, patch | `2025.11.0` | Ubuntu-style releases |
| `YY.0M.PATCH` | Short year, zero-padded month, patch | `25.11.0` | Compact year format |
| `YYYY.WW.PATCH` | Full year, ISO week number, patch | `2025.47.0` | Weekly release cadence |
| `YYYY.0M.PATCH` | Full year, zero-padded month, patch | `2025.11.0` | Alternative month format |

### How CalVer Works

When CalVer is enabled:
1. **Major** version = Year or short year (e.g., 2025 or 25)
2. **Minor** version = Month (1-12) or ISO week number (1-53)
3. **Patch** version = Incremental counter (0, 1, 2, ...)

The patch version increments for each release within the same period (month/week):
- Same month/week: Patch increments (e.g., `2025.11.0` → `2025.11.1`)
- New month/week: Patch resets to 0 (e.g., `2025.11.5` → `2025.12.0`)

The base is the newest reachable project tag or global tag (`Core/v2025.11.0` or `v2025.11.0`). Versions never go
below it: if the newest tag is from a later period than today (a tag created on a machine whose clock was ahead),
its period is continued (`2031.6.0` → `2031.6.1`) and warning `MRV001` explains why.

### Configuration

#### MSBuild Configuration

Add these properties to your project file or `Directory.Build.props`:

```xml
<PropertyGroup>
  <!-- Enable CalVer -->
  <MonoRepoVersionScheme>CalVer</MonoRepoVersionScheme>

  <!-- Choose format -->
  <MonoRepoCalVerFormat>YYYY.MM.PATCH</MonoRepoCalVerFormat>

  <!-- Optional: Reset patch version each period (default: true) -->
  <MonoRepoCalVerResetPatch>true</MonoRepoCalVerResetPatch>

  <!-- Optional: Custom separator (default: ".") -->
  <MonoRepoCalVerSeparator>.</MonoRepoCalVerSeparator>
</PropertyGroup>
```

#### YAML Configuration

Add CalVer configuration to your `mr-version.yml`:

```yaml
# Enable CalVer versioning scheme
versionScheme: calver  # or semver (default)

# CalVer configuration
calver:
  format: "YYYY.MM.PATCH"  # Options: YYYY.MM.PATCH, YY.0M.PATCH, YYYY.WW.PATCH, YYYY.0M.PATCH
  resetPatchPeriodically: true  # Reset patch to 0 each month/week
  separator: "."  # Version separator
  startDate: "2025-01-01"  # Optional: Starting date for versioning

# Project-specific CalVer overrides
projects:
  MyProject:
    versionScheme: calver
    calver:
      format: "YY.0M.PATCH"
      resetPatchPeriodically: true
```

### CLI Usage

#### Calculate CalVer Version

```bash
# Use CalVer format from configuration
mr-version version --project MyProject/MyProject.csproj

# View detailed CalVer information
mr-version version --project MyProject/MyProject.csproj --detailed
```

**Sample Output (with `--detailed`):**

```
Project: MyProject
Version: 2025.11.2
Changed: Yes
Reason: CalVer - Changes detected in project (patch increment)
Branch: main (Main)
Scheme: CalVer
CalVer Format: YYYY.MM.PATCH
CalVer Reset Patch: True
```

#### JSON Output

```bash
mr-version version --project MyProject/MyProject.csproj --json
```

```json
{
  "project": "MyProject",
  "version": "2025.11.2",
  "versionChanged": true,
  "changeReason": "CalVer - Changes detected in project (patch increment)",
  "scheme": "CalVer",
  "calver": {
    "format": "YYYY.MM.PATCH",
    "startDate": null,
    "resetPatchPeriodically": true,
    "separator": "."
  }
}
```

### CalVer with Prereleases

CalVer works seamlessly with prerelease versions:

```xml
<PropertyGroup>
  <MonoRepoVersionScheme>CalVer</MonoRepoVersionScheme>
  <MonoRepoCalVerFormat>YYYY.MM.PATCH</MonoRepoCalVerFormat>
  <MonoRepoPrereleaseType>alpha</MonoRepoPrereleaseType>
</PropertyGroup>
```

**Result:** `2025.11.0-alpha`

### CalVer with Build Metadata

Include branch names in version metadata for feature branches:

```xml
<PropertyGroup>
  <MonoRepoVersionScheme>CalVer</MonoRepoVersionScheme>
  <MonoRepoCalVerFormat>YYYY.MM.PATCH</MonoRepoCalVerFormat>
  <MonoRepoIncludeBranchInMetadata>true</MonoRepoIncludeBranchInMetadata>
</PropertyGroup>
```

**Result on feature branch:** `2025.11.2+feature-calver-support`

Note that branches do not change a CalVer version itself: a feature branch build and a main build of the same
change both get `2025.11.2`, and NuGet ignores `+metadata` when comparing versions. Publish packages only from your
release branch, or give other branches a prerelease (`MonoRepoPrereleaseType`).

### Use Cases for CalVer

CalVer is ideal for projects with:
- **Time-based releases**: Monthly or weekly release schedules
- **Long-term support**: Clear indication of when versions were released
- **Marketing alignment**: Version numbers that match release dates
- **Operating systems**: Following Ubuntu's model (e.g., 22.04 for April 2022)
- **Tools and utilities**: Where release date is more meaningful than feature changes

### CalVer vs SemVer

| Aspect | CalVer | SemVer |
|--------|---------|---------|
| **Version format** | Date-based (2025.11.0) | Feature-based (3.0.0) |
| **Breaking changes** | Not explicitly indicated | Major version bump |
| **Release timing** | Tied to calendar | Independent of calendar |
| **Best for** | Time-based releases | Feature-driven releases |
| **Examples** | Ubuntu, Windows 10 | Most libraries/frameworks |

You can use either scheme in the same repository - configure CalVer per-project in your `mr-version.yml`!

### Examples

#### Ubuntu-Style Releases

```yaml
versionScheme: calver
calver:
  format: "YYYY.MM.PATCH"
  resetPatchPeriodically: true
```

**Versions:** `2025.04.0` (April 2025 LTS), `2025.10.0` (October 2025)

#### Week-Based Releases

```yaml
versionScheme: calver
calver:
  format: "YYYY.WW.PATCH"
  resetPatchPeriodically: true
```

**Versions:** `2025.01.0` (Week 1), `2025.47.2` (Week 47, third release)

#### Compact Year Format

```yaml
versionScheme: calver
calver:
  format: "YY.0M.PATCH"
  resetPatchPeriodically: true
```

**Versions:** `25.11.0`, `25.12.5`

## Report Formats

### Dependency Graph Visualization

MonoRepo Versioning can generate visual dependency graphs in multiple formats to help understand project relationships and dependencies:

#### Mermaid Format (GitHub Compatible)

Perfect for GitHub markdown files and documentation:

```bash
mr-version report -o graph --graph-format mermaid
```

```mermaid
graph TD
    %% MonoRepo Dependency Graph with Versions

    Core["Core<br/>1.2.3"]
    class Core changed;
    
    ProjectA["ProjectA<br/>1.2.4"]
    class ProjectA packable;
    
    ProjectB_Tests["ProjectB.Tests<br/>1.0.0"]
    class ProjectB_Tests test;

    Core --> ProjectA
    ProjectA --> ProjectB_Tests

    classDef changed fill:#ff9999,stroke:#ff0000,stroke-width:2px,color:#000;
    classDef test fill:#ccccff,stroke:#0000ff,stroke-width:1px,color:#000;
    classDef packable fill:#ccffcc,stroke:#00aa00,stroke-width:1px,color:#000;
    classDef normal fill:#f9f9f9,stroke:#333,stroke-width:1px,color:#000;
```

#### DOT Format (Graphviz)

For professional diagrams and complex visualizations:

```bash
mr-version report -o graph --graph-format dot -f dependencies.dot
```

```dot
digraph MonoRepoDependencies {
    rankdir=TD;
    node [shape=box, style=filled];
    edge [color=gray];

    Core [label="Core\n1.2.3", fillcolor="#ff9999"];
    ProjectA [label="ProjectA\n1.2.4", fillcolor="#ccffcc"];
    ProjectB_Tests [label="ProjectB.Tests\n1.0.0", fillcolor="#ccccff"];

    Core -> ProjectA [label="1.2.3"];
    ProjectA -> ProjectB_Tests [label="1.2.4"];
}
```

#### ASCII Format (Console)

For quick terminal viewing:

```bash
mr-version report -o graph --graph-format ascii
```

```
=== MonoRepo Dependency Graph ===

🔄 Core (1.2.3) [CHANGED]
  📦 ProjectA (1.2.4)
    🧪 ProjectB.Tests (1.0.0)
```

#### Graph Features

- **Visual Project Status**: 
  - 🔄 Changed projects (red in Mermaid/DOT)
  - 📦 Packable projects (green in Mermaid/DOT)
  - 🧪 Test projects (blue in Mermaid/DOT)
  - 📁 Other projects (gray in Mermaid/DOT)

- **Version Information**: Show calculated versions on nodes (`--show-versions`)
- **Dependency Edges**: Visual connections showing project dependencies
- **Filtering Options**: Show only changed projects (`--changed-only`)

### JSON Report Example

```json
{
  "repository": "/path/to/repo",
  "branch": "feature/new-feature",
  "branchType": "Feature",
  "globalVersion": "3.0.4",
  "generatedAt": "2024-01-15T10:30:00Z",
  "totalProjects": 5,
  "projectsWithChanges": 2,
  "projects": [
    {
      "name": "Core",
      "path": "src/Core/Core.csproj",
      "version": {
        "version": "3.0.4-feature.1-abc1234",
        "semVer": {
          "major": 3,
          "minor": 0,
          "patch": 4,
          "preRelease": "feature.1-abc1234"
        },
        "versionChanged": true,
        "changeReason": "Feature branch: Using pre-release version with commit height 1",
        "commitHeight": 1,
        "branchType": "Feature"
      },
      "dependencies": {
        "direct": [],
        "all": []
      },
      "isTestProject": false,
      "isPackable": true
    }
  ]
}
```

## Configuration

Mister.Version can be configured using MSBuild properties or a YAML configuration file.

### MSBuild Properties

| Property | Description | Default |
|----------|-------------|---------|
| `MonoRepoVersioningEnabled` | Enable/disable automatic versioning | `true` |
| `MonoRepoRoot` | Starting directory for Git repository discovery | `$(MSBuildProjectDirectory)` |
| `MonoRepoBranchName` | Branch to version as (overrides the checked-out branch; see detached HEAD above) | Empty |
| `MonoRepoRequireGitRepository` | Fail the build when no git repository is found (default: warning `MRV003`, the project's own version is kept) | `false` |
| `MonoRepoVersionCacheEnabled` | Cache results in memory and in `obj/<Project>.mrversion.cache`, keyed on the full repository state | `true` |
| `MonoRepoTagPrefix` | Prefix for version tags | `v` |
| `MonoRepoUpdateProjectFile` | Update project files with versions | `false` |
| `MonoRepoDebug` | Enable debug logging | `false` |
| `MonoRepoExtraDebug` | Enable extra debug logging | `false` |
| `MonoRepoSkipTestProjects` | Skip versioning for test projects | `true` |
| `MonoRepoSkipNonPackableProjects` | Skip versioning for non-packable projects (they keep their own `<Version>`) | `true` |
| `MonoRepoPrereleaseType` | Prerelease type for main/dev branches (none, alpha, beta, rc) | `none` |
| `MonoRepoConfigFile` | Path to YAML configuration file | Empty |
| `ForceVersion` | Force a specific version | Empty |
| `MonoRepoConventionalCommitsEnabled` | ✨ Enable conventional commits analysis for semantic versioning | `false` |
| `MonoRepoMajorPatterns` | ✨ Semicolon-separated patterns for major version bumps | `BREAKING CHANGE:;!:` |
| `MonoRepoMinorPatterns` | ✨ Semicolon-separated patterns for minor version bumps | `feat:;feature:` |
| `MonoRepoPatchPatterns` | ✨ Semicolon-separated patterns for patch version bumps | `fix:;bugfix:;perf:;refactor:` |
| `MonoRepoIgnorePatterns` | ✨ Semicolon-separated patterns to ignore for versioning | `chore:;docs:;style:;test:;ci:` |
| `MonoRepoChangeDetectionEnabled` | ✨ Enable file pattern-based change detection | `false` |
| `MonoRepoIgnoreFilePatterns` | ✨ File patterns to ignore (semicolon-separated) | `**/*.md;**/docs/**;**/*.txt;**/.editorconfig;**/.gitignore` |
| `MonoRepoMajorFilePatterns` | ✨ File patterns requiring major version bumps | Empty |
| `MonoRepoMinorFilePatterns` | ✨ File patterns requiring minor version bumps | Empty |
| `MonoRepoPatchFilePatterns` | ✨ File patterns requiring patch version bumps | Empty |
| `MonoRepoSourceOnlyMode` | ✨ Only version when source code changes (ignore docs/tests) | `false` |
| `MonoRepoAdditionalMonitorPaths` | ✨ Additional directories to monitor for changes (semicolon-separated) | Empty |
| `MonoRepoGenerateChangelog` | ✨ Enable automatic changelog generation during build | `false` |
| `MonoRepoChangelogFormat` | ✨ Changelog output format (markdown, text, json) | `markdown` |
| `MonoRepoChangelogOutputPath` | ✨ Changelog output file path | `CHANGELOG.md` |
| `MonoRepoChangelogRepositoryUrl` | ✨ Repository URL for generating links in changelog | Empty |
| `MonoRepoChangelogIncludeAuthors` | ✨ Include commit authors in changelog | `false` |
| `MonoRepoShallowCloneSupport` | 🔧 Enable shallow clone support for repos cloned with --depth | `true` |
| `MonoRepoShallowCloneFallbackVersion` | 🔧 Fallback version for shallow clones with limited history | Empty |
| `MonoRepoSubmoduleSupport` | 🔧 Reserved. Submodule pointer changes inside a project directory are always detected | `false` |
| `MonoRepoCustomTagPatterns` | 🔧 Custom tag patterns (semicolon-separated): ProjectName={name}-{prefix}{version} | Empty |
| `MonoRepoBranchBasedVersioning` | 🔧 Reserved for future use (no effect yet) | `false` |
| `MonoRepoBranchVersioningRules` | 🔧 Reserved for future use (no effect yet) | Empty |
| `MonoRepoIncludeBranchInMetadata` | 🔧 Include branch name in version build metadata for feature branches | `false` |
| `MonoRepoValidateTagAncestry` | 🔧 Validate that version tags are reachable from current branch | `true` |
| `MonoRepoFetchDepth` | 🔧 Reserved for future use (no effect yet) | `50` |
| `MonoRepoVersionScheme` | 📅 Version scheme to use: SemVer or CalVer | `SemVer` |
| `MonoRepoCalVerFormat` | 📅 CalVer format (YYYY.MM.PATCH, YY.0M.PATCH, YYYY.WW.PATCH, YYYY.0M.PATCH) | `YYYY.MM.PATCH` |
| `MonoRepoCalVerResetPatch` | 📅 Reset patch version at the start of each period | `true` |
| `MonoRepoCalVerSeparator` | 📅 Separator between version components | `.` |
| `MonoRepoCalVerStartDate` | 📅 Optional start date for CalVer (YYYY-MM-DD format) | Empty |
| `MonoRepoValidationEnabled` | ✅ Enforce version constraints; a violation fails the build (`MRV004`) | `false` |
| `MonoRepoMinimumVersion` / `MonoRepoMaximumVersion` | ✅ Lowest / highest allowed version | Empty |
| `MonoRepoAllowedVersionRange` | ✅ Allowed range pattern, e.g. `3.x.x` | Empty |
| `MonoRepoBlockedVersions` | ✅ Semicolon-separated versions that must not be produced | Empty |
| `MonoRepoRequireMajorApproval` / `MonoRepoMajorVersionApproved` | ✅ Require (and grant) approval for major bumps | `false` |
| `MonoRepoRequireMonotonicIncrease` | ✅ Versions must increase | `true` |
| `MonoRepoEnableFileCache` / `MonoRepoFileCachePath` | Legacy shared cache under `.mrversion/` (keyed on the full repository state) | `false` / Empty |

#### Example MSBuild Configuration

```xml
<PropertyGroup>
  <MonoRepoDebug>true</MonoRepoDebug>
  <MonoRepoTagPrefix>release-</MonoRepoTagPrefix>
  <MonoRepoPrereleaseType>beta</MonoRepoPrereleaseType>

  <!-- Enable conventional commits for semantic versioning -->
  <MonoRepoConventionalCommitsEnabled>true</MonoRepoConventionalCommitsEnabled>
</PropertyGroup>
```

#### Example: Custom Conventional Commit Patterns

```xml
<PropertyGroup>
  <!-- Enable conventional commits -->
  <MonoRepoConventionalCommitsEnabled>true</MonoRepoConventionalCommitsEnabled>

  <!-- Custom patterns (semicolon-separated) -->
  <MonoRepoMajorPatterns>BREAKING CHANGE:;breaking:;MAJOR:</MonoRepoMajorPatterns>
  <MonoRepoMinorPatterns>feat:;feature:;add:</MonoRepoMinorPatterns>
  <MonoRepoPatchPatterns>fix:;bugfix:;patch:;perf:;refactor:</MonoRepoPatchPatterns>
  <MonoRepoIgnorePatterns>chore:;docs:;style:;test:;ci:;wip:</MonoRepoIgnorePatterns>
</PropertyGroup>
```

#### Example: File Pattern-Based Change Detection

```xml
<PropertyGroup>
  <!-- Enable file pattern-based change detection -->
  <MonoRepoChangeDetectionEnabled>true</MonoRepoChangeDetectionEnabled>

  <!-- Ignore documentation and config files -->
  <MonoRepoIgnoreFilePatterns>**/*.md;**/docs/**;**/*.txt;**/.editorconfig;**/.gitignore</MonoRepoIgnoreFilePatterns>

  <!-- Force major version for public API changes -->
  <MonoRepoMajorFilePatterns>**/PublicApi/**;**/Contracts/**;**/Interfaces/**</MonoRepoMajorFilePatterns>

  <!-- Force minor version for new features -->
  <MonoRepoMinorFilePatterns>**/Features/**</MonoRepoMinorFilePatterns>

  <!-- Force patch version for internal changes -->
  <MonoRepoPatchFilePatterns>**/Internal/**;**/Utils/**</MonoRepoPatchFilePatterns>

  <!-- Enable source-only mode (optional) -->
  <MonoRepoSourceOnlyMode>false</MonoRepoSourceOnlyMode>
</PropertyGroup>
```

### YAML Configuration

For more complex scenarios, use a YAML configuration file with project-specific overrides.

#### Example YAML Configuration

Create a `mr-version.yml` file in your repository root:

```yaml
# Base global version used as fallback when no tags or versions are found
baseVersion: "8.2.0"

# Global settings
prereleaseType: none  # Options: none, alpha, beta, rc
tagPrefix: v
skipTestProjects: true
skipNonPackableProjects: true

# ✨ Conventional commits configuration
commitConventions:
  enabled: true
  majorPatterns:
    - "BREAKING CHANGE:"
    - "!:"
    - "breaking:"
  minorPatterns:
    - "feat:"
    - "feature:"
  patchPatterns:
    - "fix:"
    - "bugfix:"
    - "perf:"
    - "refactor:"
  ignorePatterns:
    - "chore:"
    - "docs:"
    - "style:"
    - "test:"
    - "ci:"

# ✨ Changelog generation configuration
changelog:
  enabled: true
  outputFormat: markdown
  outputPath: CHANGELOG.md
  repositoryUrl: https://github.com/owner/repo
  includeCommitLinks: true
  includeIssueReferences: true
  includePullRequestReferences: true
  includeAuthors: false
  groupBreakingChanges: true
  includeScopes: true
  sections:
    - title: "Breaking Changes"
      emoji: "💥"
      commitTypes: ["breaking"]
      order: 1
    - title: "Features"
      emoji: "🚀"
      commitTypes: ["feat", "feature"]
      order: 2
    - title: "Bug Fixes"
      emoji: "🐛"
      commitTypes: ["fix", "bugfix"]
      order: 3
    - title: "Performance"
      emoji: "⚡"
      commitTypes: ["perf"]
      order: 4
    - title: "Documentation"
      emoji: "📝"
      commitTypes: ["docs"]
      order: 5

# Project-specific overrides
projects:
  # Force a specific project to use alpha prereleases
  MyLibrary:
    prereleaseType: alpha

  # Pin a specific project to a fixed version
  LegacyProject:
    forceVersion: 1.0.0

  # Project that should use beta prereleases
  ExperimentalFeature:
    prereleaseType: beta
```

Reference the config file in your project:

```xml
<PropertyGroup>
  <MonoRepoConfigFile>$(MSBuildProjectDirectory)/../mr-version.yml</MonoRepoConfigFile>
</PropertyGroup>
```

Or set it globally in a Directory.Build.props file:

```xml
<Project>
  <PropertyGroup>
    <MonoRepoConfigFile>$(MSBuildThisFileDirectory)/mr-version.yml</MonoRepoConfigFile>
  </PropertyGroup>
</Project>
```

### Configuration Precedence

Configuration values are applied in this order (later values override earlier ones):

1. Default values in Mister.Version.props
2. MSBuild properties in project files
3. Global settings from YAML configuration file
4. Project-specific settings from YAML configuration file

### Prerelease Types

- `none` - No prerelease suffix (e.g., `1.0.0`)
- `alpha` - Alpha prerelease (e.g., `1.0.0-alpha.1`)
- `beta` - Beta prerelease (e.g., `1.0.0-beta.1`)
- `rc` - Release candidate (e.g., `1.0.0-rc.1`)

## Advanced Features

### Global vs. Project-Specific Tags

MonoRepo Versioning supports two types of tags:

1. **Project-specific tags**: Apply to individual projects
   - Format: `{ProjectName}/{prefix}{version}` or `{ProjectName}-{prefix}{version}` (e.g., `Core/v1.2.3`,
     `Core-v1.2.3`; the project name is matched case-insensitively)
   - Allow independent versioning of projects in the monorepo
   - Note: `v1.2.3-core` is **not** a project tag - it is a global prerelease tag (`1.2.3` with prerelease `core`)
   - The project name is the project file name. Projects with the same file name in different directories share
     their project tags (and their `projects:` settings in `mr-version.yml`; `mr-version report` warns about this).
     A project whose file name contains a space cannot have a project tag, because git ref names cannot contain
     spaces; use a global tag or `MonoRepoCustomTagPatterns`

Versions in tags must be SemVer 2.0 (`v1.2.3`, `v1.2.3-rc.1`); `v1.2` is read as `1.2.0`. Tags that are not valid
SemVer (for example `v2`, `v1.0.0-01` with a leading zero, which NuGet rejects) and tags that do not point at a
commit are ignored. Only tags reachable from HEAD count: after amending or rebasing a tagged commit, the old tag no
longer applies and versions continue from the previous reachable tag.

2. **Global tags**: Apply to the entire repository
   - Format: `v1.0.0` (prefix + version)
   - Used to mark releases or milestones across the entire monorepo

A project uses its own tag unless a global tag starts a newer major/minor release cycle: after `v2.0.0`, an
unchanged project whose own latest tag is `Core/v1.2.0` is `2.0.0`, and its next change is `2.0.1`. Builds never create
tags; create them with `git tag`, the CLI, or the `mr-version/tag` GitHub Action.

### Enhanced Change Detection

The system examines multiple sources for changes since the project's base tag:

- Files in the project directory (exact directory boundaries: a change in `src/Lib10` or `src/Lib.Tests` is not a
  change in `src/Lib`), including files moved out of it and `packages.lock.json`
- Direct **and transitive** project references, so `App -> Lib -> Core` is bumped when only `Core` changes. Every
  `ProjectReference` edge counts, including `ReferenceOutputAssembly="false"` (source generators, analyzers,
  build-order references) and `PrivateAssets="all"`, and references in any target framework. The MSBuild task
  combines the closure NuGet restore recorded in `obj/project.assets.json` with the references in the project files;
  the CLI reads the project files the way MSBuild evaluates them: properties such as `$(MSBuildThisFileDirectory)` or
  a `$(RepoRoot)` from `Directory.Build.props`, `;`-separated lists, wildcards, imports and references added in
  `Directory.Build.props`/`Directory.Build.targets`. References that depend on values only known during a build
  (target framework, configuration) count for every value
- A `ProjectReference` into a git submodule changes when the submodule's commit pointer moves. Projects inside a
  submodule (or another nested repository or worktree) are versioned from that repository; `mr-version report`
  lists only the projects of the repository it runs in
- Additional monitored paths (`MonoRepoAdditionalMonitorPaths` / YAML `additionalMonitorPaths`); relative paths are
  resolved against the repository root, or against the project directory when they start with `./` or `../`

With conventional commits or file-pattern detection enabled, a project whose changes are all ignored (for example
docs-only files, or only `chore:`/`docs:` commits) keeps its current version. Conventional-commit analysis only
considers commits that touched the project, its dependencies or its monitored paths, and classifies merge commits by
the commits they bring in (so merging a `chore:`-only branch with a merge commit does not bump). Only an upper-case
`BREAKING CHANGE:` or `BREAKING-CHANGE:` footer, or `!` before the colon, is a breaking change; the phrase in prose
("not a breaking change: ...") is not.

What change detection does **not** see:

- Changes outside the repository: a `ProjectReference` outside the repository (another checkout, a sibling folder)
  never bumps its dependents, and a project outside the repository is always treated as changed. Both are reported
  with a warning (`MRV001`). Paths reached through symbolic links into the repository are resolved
- Repository-wide build inputs above the project directory, such as `Directory.Build.props`, `Directory.Packages.props`
  (central package versions) or `global.json`. A central package version change therefore changes package
  dependencies without a version bump. Enable NuGet lock files (`RestorePackagesWithLockFile=true`: the project's
  `packages.lock.json` then changes) or add those files to `MonoRepoAdditionalMonitorPaths`

### Version Policies

Coordinate versions across projects in `mr-version.yml`:

```yaml
versionPolicy:
  policy: Grouped          # Independent (default), LockStep or Grouped
  groups:
    core:
      projects: [Contoso.Core, Contoso.Core.*]   # names or wildcards
      strategy: LockStep
      baseVersion: "2.0.0"                     # optional floor for the group
```

- `LockStep`: every project gets the highest version calculated for any project in the repository.
- `Grouped`: projects in a `LockStep` group share the group's highest version (or its `baseVersion` if higher);
  all other projects are versioned independently.

### How the Version Flows Through the Build

- The version is computed once per project and applied as `Version`, `PackageVersion`, `AssemblyVersion`,
  `FileVersion` and `InformationalVersion` before the SDK generates assembly attributes, so unchanged versions never
  trigger recompilation. Values for these properties set in the project, `Directory.Build.props` or on the command
  line (`-p:Version=...`) are replaced (a message at detailed verbosity says so); use `ForceVersion` to pin a version.
- Multi-targeted projects use the same settings in every inner (per-TFM) build and in the outer build (pack, and
  targets hooked on the outer `Build` such as `AfterTargets="Build"`), so the package version always equals the
  assembly version.
- Package dependencies on other projects (ProjectReference → nuspec dependency) use each referenced project's
  calculated version, including multi-targeted references, references with their own settings, and `pack --no-build`.
- IDE design-time builds skip the calculation.
- Test projects and non-packable projects are not versioned (unless `MonoRepoSkipTestProjects=false` /
  `MonoRepoSkipNonPackableProjects=false`, or `skipTestProjects: false` / `skipNonPackableProjects: false` in
  `mr-version.yml`) and keep their own `Version`; the CLI reports that version. Test projects are also non-packable
  by default, so versioning them takes both settings (or `IsPackable=true`). Projects using
  `Microsoft.NET.Sdk.Web`, `Microsoft.NET.Sdk.Worker` or `Microsoft.NET.Sdk.BlazorWebAssembly` are non-packable
  unless they set `IsPackable=true`, so set it (or `MonoRepoSkipNonPackableProjects=false`) to version deployable apps.
- Limitation: `<App>.deps.json` lists referenced projects with the version NuGet restore saw (their static version),
  not the calculated one; assemblies and packages carry the calculated version.

### Performance and Caching

Results are cached per project, in memory in every MSBuild node and on disk in `obj/<Project>.mrversion.cache`,
keyed on a fingerprint of everything the version depends on: HEAD (branch and commit), all tags, the shallow-clone
state, the configuration file contents, every versioning setting and the UTC date (for CalVer). A new commit, tag,
branch switch or configuration edit therefore always produces a fresh calculation, while repeated invocations
(other target frameworks, pack, later builds, separate build/pack/test CI steps) reuse it. Set
`MonoRepoVersionCacheEnabled=false` to disable caching.

### Diagnostics

| Code | Meaning |
|------|---------|
| `MRV001` | A problem reported by the versioning core (for example an unreadable or partly unknown configuration file, a shallow clone without reachable tags, a project reference outside the repository, or a version tag from a later CalVer period) |
| `MRV002` | An error reported by the versioning core; the build continues with a fallback |
| `MRV003` | No git repository was found, or git refuses to open it (for example a repository owned by another user: the message gives the `git config --global --add safe.directory` command); the project's own version is kept (`MonoRepoRequireGitRepository=true` makes this an error) |
| `MRV004` | The calculated version violates the configured version constraints (error) |

Warnings can be suppressed or promoted with the usual MSBuild switches, e.g. `-nowarn:MRV001` or `-warnaserror:MRV001`.

### Feature Branch Workflow

Feature branches provide detailed versioning for development workflows:

```bash
# Start feature branch from main (v3.0.4)
git checkout -b feature/awesome-feature

# Make changes and commit
git add .
git commit -m "Add awesome feature"

# Build shows: 3.0.5-awesome-feature.1
dotnet build

# More commits increase the height
git commit -m "Fix awesome feature"
# Build shows: 3.0.5-awesome-feature.2
```

## CI/CD Integration

### GitHub Actions Example

```yaml
name: Build and Version
on: [push, pull_request]

jobs:
  build:
    runs-on: ubuntu-latest
    steps:
    - uses: actions/checkout@v4
      with:
        fetch-depth: 0  # Required for git history
    
    - name: Setup .NET
      uses: actions/setup-dotnet@v4
      with:
        dotnet-version: '10.0.x'
    
    - name: Install CLI tool
      run: dotnet tool install --global Mister.Version.CLI
    
    - name: Generate version report
      run: mr-version report -o json -f version-report.json
    
    - name: Build with versioning
      run: dotnet build --configuration Release
    
    - name: Upload version report
      uses: actions/upload-artifact@v4
      with:
        name: version-report
        path: version-report.json
```

## Debugging and Troubleshooting

Enable debug logging to see detailed information about the versioning process:

```bash
dotnet build -p:MonoRepoDebug=true
```

For even more details:

```bash
dotnet build -p:MonoRepoExtraDebug=true
```

To print each project's version without building: `dotnet msbuild -t:GetMrVersion` (on a solution, or on a
`Microsoft.Build.Traversal` `dirs.proj`, which is not versioned itself and forwards the target to its projects).

This will display:
- Branch type detection
- Tag analysis and selection
- Change detection results
- Dependency graph analysis
- Feature branch commit height calculation
- Detailed reasoning for version decisions

### Common Issues

1. **Every project is `0.1.0` in CI**: the checkout has no reachable version tags. A shallow clone gets warning
   `MRV001`; a full clone fetched without tags (`--no-tags`) looks like a repository that was never tagged and gets
   no warning. Use `actions/checkout` with `fetch-depth: 0`, which fetches all history and tags
2. **CI builds of main get `-no-branch` versions**: the checkout is a detached HEAD that no CI variable or branch tip
   identifies; set `MonoRepoBranchName` (e.g. `-p:MonoRepoBranchName=main`)
3. **Versions not incrementing**: Check that changes were detected in the project, its dependencies or monitored
   paths (`-p:MonoRepoDebug=true`); with conventional commits or file patterns enabled, ignored changes do not bump
4. **Wrong version on feature branch**: Verify branch naming and check for changes
5. **"The libgit2 native library could not be loaded"**: the host OS/architecture is not one of the supported ones
   listed under Prerequisites
6. **`MRV003` although the repository exists**: git refused to open it, typically because it is owned by another
   user (containers, mounted volumes); the warning names the `safe.directory` command to run
7. **A changed reference does not bump its dependent**: check for a `MRV001` warning about a reference outside the
   repository, and run `mr-version version -p <project> --debug` to see the tracked dependencies

## Migration from v1.0.x

The new architecture is backward compatible, but you may want to take advantage of new features:

1. **Dev branches**: No changes needed - dev branches will now increment patch versions
2. **Feature branch enhancements**: Feature branches automatically get commit height
3. **JSON reporting**: Use the CLI tool with `-o json` for structured reports
4. **Enhanced change detection**: Automatic - better dependency change detection

## Contributing

Contributions are welcome! The new modular architecture makes it easier to contribute:

1. **Core Logic**: Add features to `Mister.Version.Core`
2. **MSBuild Integration**: Enhance the MSBuild task
3. **CLI Features**: Extend the command-line interface
4. **Testing**: Add tests for core functionality

## License

This project is licensed under the MIT License - see the LICENSE file for details.

---

**Mister.Version** - Making monorepo versioning simple, intelligent, and developer-friendly.