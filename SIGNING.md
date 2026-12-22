# Code signing policy

**Lyra v1.0.0 is unsigned.** Its SHA-256 checksum is on the [release page](https://github.com/himeworkshop/Lyra/releases/tag/v1.0.0). A checksum identifies a file but does not authenticate its publisher.

Lyra is applying to the SignPath Foundation program. The following attribution will apply only to releases explicitly marked as signed after acceptance.

> Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

## Responsibilities

[himeworkshop](https://github.com/himeworkshop) is the individual maintainer, committer, reviewer and release approver. The maintainer reviews contributions, including workflow changes, before merging them. The signing policy requires multi-factor authentication for GitHub and SignPath and manual approval of every signing request.

## Release process

1. A [GitHub-hosted Windows workflow](https://github.com/himeworkshop/Lyra/actions/workflows/windows.yml) checks out the source, compiles Lyra, runs offline tests and uploads a fresh build of `Lyra.exe` as a workflow artifact. The executable stored in the repository is excluded from the build inputs.
2. Once the project is approved and configured, a maintainer can manually request signing from the main branch. The request identifies the exact GitHub Actions artifact. The maintainer checks the source revision, test results, version and build origin before approving it in SignPath.
3. A signed build must pass Windows Authenticode verification and identify SignPath Foundation as the signer. The maintainer publishes the approved file and its SHA-256 checksum in a new GitHub Release.

Only the Lyra executable built from this repository is eligible. The signing process does not accept user-supplied binaries. Report unexpected signatures or checksum mismatches through [GitHub Issues](https://github.com/himeworkshop/Lyra/issues) without sharing personal information.

See the [privacy policy](./PRIVACY.md) for network requests and local storage.
