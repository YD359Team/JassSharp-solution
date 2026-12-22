# Publishing JASS# to the Visual Studio Code Marketplace

## Current configuration

The extension lives in `src/jasssharp-vscode`. Its manifest defines:

- package name: `jasssharp`;
- publisher ID: `YD359Team`;
- a version synchronized from the root `Version.props`;
- `@vscode/vsce` as its packaging tool.

GitHub Actions builds and tests the extension, creates a VSIX, and attaches it to the GitHub Release. For stable `vX.Y.Z` tags, a separate job publishes the extension to the Visual Studio Code Marketplace using `vsce publish --oidc`. Prerelease tags (for example, `v0.1.1-preview.1`) skip Marketplace publication.

## One-time publisher-owner setup

Publishing uses Marketplace Trusted Publishing. No long-lived PAT is required in GitHub Secrets.

1. Open [Manage Publishers](https://marketplace.visualstudio.com/manage/publishers/).
2. Select the publisher with ID `YD359Team` (already configured in `package.json`; it must exist and be owned by you).
3. Open **Trusted Publishing** and create a policy:
   - **Policy name:** `JASS# GitHub Actions release` (or another descriptive name);
   - **Repository owner:** `YD359Team`;
   - **Repository:** `JassSharp-solution`;
   - **Workflow:** `release.yml`;
   - **Environment:** leave empty; this workflow does not use a GitHub Environment.
4. Save the policy.

GitHub Actions can then obtain short-lived publishing credentials through OIDC. The workflow requests only `id-token: write` and `contents: read`; no publishing secret is required.

## Releasing a new version

1. Update the version in `Version.props`.
2. Add a matching version section to `CHANGELOG.md`; the GitHub Release extracts its notes from that section.
3. Ensure CI passes on the release commit.
4. Create and push a `v<Version>` tag matching `Version.props`.

After compiler unit tests, smoke tests, VS Code extension tests, and Lua runtime integration pass, CI creates the GitHub Release and publishes the stable extension version to the Marketplace. Prerelease tags still publish GitHub Release assets but do not publish to the Marketplace.

## Sharing a publisher across repositories

The JASS# and ZeppelinForms VS Code extensions use the same publisher, `YD359Team`. Each repository needs its own Trusted Publishing policy, even when both workflows have the same filename.

The JASS# Marketplace extension ID is `YD359Team.jasssharp`. If you installed an older VSIX manually under the previous publisher, uninstall `jasssharp.jasssharp` before installing the new build. VS Code treats the two IDs as separate extensions.

## Manual local packaging

From the extension directory:

```powershell
npm.cmd ci
npm.cmd test
npm.cmd run package
```

This creates a VSIX that can be installed manually through **Install from VSIX...**. Local publishing is not required for normal releases.
