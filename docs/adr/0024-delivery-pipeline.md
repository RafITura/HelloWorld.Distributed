# ADR-0024: Delivery pipeline

- **Status:** Proposed
- **Date:** 2026-12-23

## Context
CI built and tested the code. Nothing looked for vulnerable images, kept versions current or published
anything.

## Decision

### Checks
- Three jobs run side by side: build and tests, end-to-end tests, and the real containers.
- Image scanning fails only for high or critical problems **that an update fixes**. The first scan found 26
  medium ones in Ubuntu packages, none with a fix. A check that nobody can satisfy is soon ignored.
- All checks also run every Monday, because new vulnerabilities appear in old code.

### Updates
- Dependabot proposes updates every week. It waits seven days after a release, because most malicious
  packages are found within days. Security fixes do not wait.
- MediatR, the .NET major version and the PostgreSQL major version are held back.
  [The reasons are recorded](../technology-baseline.md).
- Tests read image versions from the Compose file. An update in one place cannot leave the tests behind.

### Releases
- A version tag starts a release. It repeats every check, then builds the images, starts and scans them, and
  publishes **those same images**. Building again after testing could publish something nobody tested.
- Only the publishing job may write, and only packages. Nothing needs a stored password.
- Each image records its source commit.

### Protection against tampering
Actions are pinned to commits and the scanner to a digest, because tags can be moved. Update proposals
keep the pins current.

## Alternatives
- **Publish on every merge:** right for a team that deploys continuously. Here nothing is deployed, so it would
  only fill the registry.
- **Deploy to a cloud:** a pipeline to a real environment would show more, but costs money every month and
  leaves a public system to look after.
- **Signed images:** worthwhile when someone checks the signatures before running them. Nobody does here yet.

## Consequences
- A release takes about ten minutes, because the checks run on the tagged commit again.
- The scanner downloads its list of vulnerabilities on each run. If that fails, the job fails.
- Libraries inside native files, such as the OpenSSL in the Kafka client, are invisible to the scanner.
  Updating the client is the only protection.
