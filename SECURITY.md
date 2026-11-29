# Security Policy

## Reporting a vulnerability

**Do not open a public issue for security problems.** Report privately by either:

* using GitHub's private vulnerability reporting ("Security" tab, "Report a vulnerability") of this repository, or
* emailing **security@openpos.dev** (PGP key available on request).

Please include the affected version or commit, a description of the impact, steps to reproduce (a request/response pair
with the `X-Request-Id` is ideal) and any suggested fix. Never include real customer or card data in a report.

### What to expect

| Step | Target |
| --- | --- |
| Acknowledgement of your report | within **72 hours** |
| Initial assessment and severity | within 7 days |
| Fix or mitigation plan for confirmed issues | within 30 days (critical issues sooner) |

We follow **coordinated disclosure**: we agree a disclosure date with you, publish a patched release first, and then publish
an advisory crediting the reporter (unless you prefer to stay anonymous). We ask that you do not disclose the issue publicly,
access data that is not yours, or degrade a production service while researching. Good-faith research that follows this
policy will not be pursued legally.

## Supported versions

Security fixes are released for the latest minor version of the current major version. Older versions receive fixes at the
maintainers' discretion. While the project is pre-1.0 only the latest release is supported.

## Security design summary

* Passwords and PINs are hashed with Argon2id (m=19 MiB, t=2, p=1); refresh, device and API-key secrets are stored as SHA-256
  hashes and shown once.
* Access tokens are short-lived (15 min) JWTs; refresh tokens rotate and reuse revokes the whole family.
* Every endpoint declares its required permission (verified by an architecture test); sensitive actions require a
  supervisor override and are always audited.
* The audit trail is a tamper-evident SHA-256 hash chain in an append-only table; the database role used by the application
  (`openpos_app`) has only `INSERT` and `SELECT` on it. A verifier reports the first broken link.
* Logs and the audit trail pass through a redactor that masks anything shaped like a card number.

## PCI DSS scope

OpenPOS is designed to stay **out of PCI DSS cardholder-data scope** (spec story PAG-05):

1. **No cardholder data is stored, processed or transmitted by this software.** No endpoint, DTO, entity, table or column holds
   a primary account number (PAN), CVV/CVC, expiry date or magnetic-stripe/track data. Only an opaque `reference`, an optional
   `provider_transaction_id`, `card_brand` and `last4` may be recorded.
2. **Card capture always happens outside OpenPOS**, on the payment terminal (datáfono) or the payment gateway's own page or SDK.
   Integrations with gateways (plugins) must only exchange tokens and transaction references.
3. **Input filter**: free-text fields (notes, references) that contain a 13 to 19 digit sequence passing the Luhn check are
   rejected with `422 SENSITIVE_DATA_REJECTED`; the value is neither persisted nor logged.
4. **Redaction**: logs and audit entries mask card-number-shaped strings before they are written.
5. **Architecture guard**: a test fails the build when any type or database column is named `Pan`, `CardNumber`, `Cvv`, `Cvc`,
   `ExpiryDate` or `Track`.

The operator remains responsible for the rest of their PCI DSS obligations (network segmentation, the payment terminal, TLS in
front of the API, access control and the hosting environment). Plugin authors must not add code paths that handle cardholder
data; such plugins are out of the scope of this policy and would bring the deployment into PCI scope.

## Deployment hardening checklist

* Terminate TLS in front of the API (reverse proxy) and keep `/health` and the database private.
* Set a unique `Jwt__SigningKey` (32+ characters) and strong database passwords; keep `.env` out of version control; the compose file runs the API and the worker as the restricted `openpos_app` database role (no `UPDATE`/`DELETE` on the audit trail or the ledgers).
* Run the application with the restricted `openpos_app` database role (see the README, "Hardened database role").
* Restrict `Cors__AllowedOrigins` to the origins of your front ends.
* Schedule backups and test restores; verify the audit chain regularly (the worker does it daily).
