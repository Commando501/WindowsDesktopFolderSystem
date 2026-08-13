# Security policy

## Reporting a vulnerability

Do not disclose suspected vulnerabilities, credentials, private keys, or other
sensitive information in a public issue, pull request, discussion, workflow
log, or release asset.

Use the **Report a vulnerability** button on this repository's Security tab to
submit a private report. Include the affected version, impact, reproduction
steps, and any suggested mitigation. If private vulnerability reporting is not
enabled, contact a maintainer privately and include only enough information to
establish a secure reporting channel.

Maintainers should acknowledge a private report, coordinate remediation and
disclosure with the reporter, and publish a security advisory when appropriate.
No response-time commitment is made until a staffed security contact is
documented.

## Supported versions

Only the latest published release receives security updates. Pre-release and
older versions are unsupported unless a release notice explicitly says
otherwise.

## Secrets and signing material

Release signing keys, certificates containing private keys, passwords, tokens,
and encoded secrets must never be committed. If a secret is exposed, revoke
and rotate it immediately; deleting it from the latest commit is not sufficient.

Release SHA-256 values provide integrity metadata, not proof of publisher
identity. Authenticode signing remains disabled until trusted signing
infrastructure is provisioned. When signing is configured as required, release
automation fails closed if signing or signature verification cannot complete.
