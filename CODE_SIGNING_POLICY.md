# Code Signing Policy

Free code signing provided by SignPath.io, certificate by SignPath Foundation.

## Status

This project is prepared for the SignPath Foundation open-source signing program. The signing workflow is in `.github/workflows/build-sign.yml`; releases are signed only after the project has been accepted and the repository secrets/variables are configured.

## Signed artifacts

- `FlClashSpeedTest.exe`
- Built from the source in this repository by GitHub Actions on a GitHub-hosted Windows runner
- Signed through SignPath.io; publisher shown as **SignPath Foundation**

## Team roles

This is a single-maintainer project (`aha-dlut`).

- Author / Committer: `aha-dlut`
- Reviewer: `aha-dlut` (all changes reviewed before release)
- Approver: `aha-dlut` (every signing request requires manual approval)
- MFA is enabled for the GitHub account and SignPath account.

If contributors are added, external pull requests must be reviewed by a maintainer before merge.

## Release process

1. Changes are made in the public GitHub repository.
2. A version tag (`v*`) triggers GitHub Actions to build the executable from source.
3. The unsigned artifact is uploaded and submitted to SignPath.
4. The approver reviews the signing request and approves it.
5. The signed executable is verified and attached to the GitHub Release.

Unsigned local builds are for development only and are not published as official releases.

## Privacy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

Specifically:

- It connects to the user's local FlClash external controller (default `127.0.0.1:9090`) to read node/group information and switch nodes.
- It downloads a speed-test file from the URL configured by the user, through the user's local proxy.
- It stores settings locally in `settings.json` next to the executable. Settings may include the FlClash API address, secret, selected group, and test URL.
- It does not collect telemetry, analytics, or usage data and does not upload settings to any server.
- Speed-test downloads are streamed and discarded; they are not written to disk.

## Verification

Users and release maintainers can verify a downloaded release with:

```powershell
Get-AuthenticodeSignature .\FlClashSpeedTest.exe
```

A valid SignPath Foundation signature shows `Status: Valid` and publisher `SignPath Foundation`.

## Reporting

If you believe a signed release violates this policy or contains malware, report it to SignPath (`support@signpath.io`) and open an issue in this repository.

## Limitations

SignPath Foundation signs open-source projects; the certificate is issued to SignPath Foundation, not to the maintainer personally. SmartScreen reputation builds over downloads and may not disappear immediately after the first signed release.
