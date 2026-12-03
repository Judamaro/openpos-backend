# Governance

OpenPOS is an open-source project under the **AGPL-3.0-or-later** license. This document describes how decisions are made.

## Roles

* **Users and contributors**: anyone who uses the software, files issues, reviews or submits changes. Contributors follow the
  [Code of Conduct](CODE_OF_CONDUCT.md) and [CONTRIBUTING.md](CONTRIBUTING.md).
* **Maintainers**: contributors with merge rights. They review pull requests, triage issues, cut releases and uphold the
  architecture rules. Maintainers are listed in `MAINTAINERS` (to be created with the first external maintainer; until then the
  repository owners act as maintainers).
* **Project lead**: breaks ties when maintainers cannot reach consensus and represents the project externally.

## Becoming a maintainer

A contributor with a sustained record of high-quality changes and reviews can be nominated by any maintainer. Approval needs
consensus of the current maintainers (no objection within 7 days). Maintainers who are inactive for 12 months move to
emeritus status; they can return on request.

## Decision making

* **Day-to-day changes** are decided in pull requests by lazy consensus: one maintainer approval, no unresolved objections, green CI.
* **Significant changes** (architecture, public API contract, data model, dependencies, licensing, governance) go through an
  **RFC** (a GitHub issue labelled `rfc`). Discussion stays open for at least 7 days. Acceptance needs approval from a majority of maintainers
  and no unresolved blocking objection; the project lead decides when consensus fails. Accepted outcomes that shape the code base
  are summarised in the implementing pull request and, when they change the architecture, in the README.
* **Breaking API changes** follow the versioning policy: `/api/v1` stays backward compatible; incompatible changes ship under
  `/api/v2`. Event schemas are versioned (`schema_version`; incompatible changes create a new event type).

## Releases

Releases follow semantic versioning. A release needs green CI, up-to-date migrations (forward-only) and release notes that
list breaking changes and migrations.

The product version comes from git tags `vX.Y.Z` (read at build time by MinVer); there is no version number to edit in the
code. Without a tag, builds are `0.1.0-alpha.0.N+<sha>`. To cut a release:

1. Move the `[Unreleased]` entries of [CHANGELOG.md](CHANGELOG.md) under a new `[X.Y.Z] - YYYY-MM-DD` heading, list breaking
   changes and migrations, update the compare links at the bottom, and commit it.
2. Tag that commit with an annotated tag: `git tag -a vX.Y.Z -m "OpenPOS X.Y.Z"`.
3. Push the commit and the tag: `git push origin main vX.Y.Z`.
4. Build the images from the tagged commit, passing the version (without the `v`) and the commit:
   `docker build -f deploy/docker/Dockerfile.api --build-arg VERSION=X.Y.Z --build-arg GIT_SHA=$(git rev-parse HEAD) -t openpos-api:X.Y.Z .`
   and the same for `Dockerfile.worker`.
5. Check the result: `GET /api/v1/system/version` must answer `X.Y.Z` and the commit, and `pos --version` prints `X.Y.Z+<sha>`.

## Security

Vulnerabilities are handled privately according to [SECURITY.md](SECURITY.md).

## Licensing and contributions

All contributions are accepted under the project license and must be signed off under the Developer Certificate of Origin
(`git commit -s`). Every source file carries the SPDX header `SPDX-License-Identifier: AGPL-3.0-or-later`. Relicensing requires
unanimous maintainer approval and, where applicable, the consent of copyright holders.

## Changes to this document

Changes to governance are proposed as an RFC.
