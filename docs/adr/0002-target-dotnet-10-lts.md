# ADR-0002: Target .NET 10 LTS

- **Status:** Accepted
- **Date:** 2026-12-22

## Context
.NET 11 is available, but it is a standard-term release. .NET 10 is the long-term support release.

## Decision
Target `net10.0`. Pin the SDK in `global.json`, keep framework packages on 10.0.x, and manage all
versions centrally in `Directory.Packages.props`.

## Alternatives
- **.NET 11:** newer features, but no requirement here needs them.

## Consequences
- "Latest stable" on NuGet is often 11.x, so automated updates must not cross the major version.
- CI fails on known vulnerable packages, including transitive ones.
- The repository's `nuget.config` clears inherited feeds and uses only nuget.org. This keeps builds
  reproducible and avoids resolving packages from unrelated feeds on a developer's machine.
