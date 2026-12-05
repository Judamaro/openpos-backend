# hello-plugin

A small ASP.NET minimal API that shows what an out-of-process OpenPOS plugin looks like (API-03). It is licensed AGPL-3.0-or-later like the rest of the repository.

What it does:

- `POST /pos/events` receives the events the core delivers (`sale.completed`), verifies the signature and records them.
- `POST /pos/hooks/Diagnostics/ping` answers the connectivity test (`POST /api/v1/plugins/{id}/ping`). `HELLO_PING_DELAY_MS` delays the answer, which is
  how the 3 second limit of the core is tried.
- `POST /pos/lifecycle` receives `installed`, `enabled`, `disabled`, `upgraded`, `uninstalled` and `settings_changed`.
- `GET /pos/received` lists what was accepted. It has no authentication and shows the payloads, so it exists only with `HELLO_EXPOSE_RECEIVED=1` (or
  `ExposeReceived` in the state); do not enable it outside a demo.

Every request carries `X-POS-Timestamp` and `X-POS-Signature: v1=<hex>`, where the value is `HMAC-SHA256(signing_secret, timestamp + "." + body)` in lower-case hexadecimal.
Requests with a wrong signature or a timestamp more than five minutes old get `401`.

## Run it

```bash
POS_SIGNING_SECRET='whsec_...' ASPNETCORE_URLS=http://0.0.0.0:8080 dotnet run --project samples/hello-plugin
```

Install it from a registry (`POST /api/v1/plugins` with `base_url` pointing at this service); the response carries the `signing_secret` (set it as `POS_SIGNING_SECRET`)
and the `api_key` the plugin uses to call the core. Both are shown once.

## The manifest and its signature

`plugin.json` is signed byte for byte: do not reformat it after signing. The signature is base64 of an ECDSA P-256 / SHA-256 signature, which is what OpenSSL produces:

```bash
# 1. a key pair (the private key stays with the publisher; the public key goes into the `trusted_keys` of the registry source)
openssl ecparam -name prime256v1 -genkey -noout -out publisher.key.pem
openssl ec -in publisher.key.pem -pubout -out publisher.pub.pem

# 2. sign the manifest exactly as it is
openssl dgst -sha256 -sign publisher.key.pem plugin.json | base64 -w0 > plugin.json.sig

# 3. check it the way the core does
openssl dgst -sha256 -verify publisher.pub.pem -signature <(base64 -d plugin.json.sig) plugin.json
```

The registry index lists each version with its `manifest_url` and that `signature`:

```json
{ "plugins": [ { "id": "co.openpos.hello", "name": "Hello plugin", "versions": [
  { "version": "1.0.0", "core_compat": ">=0.4.0 <1.0.0", "manifest_url": "plugin.json", "signature": "<contents of plugin.json.sig>" } ] } ] }
```

`test-keys/` holds a key pair that is **for tests and examples only**: the private key is public, so nobody must trust the public key in production.
`plugin.json.sig` is the signature of `plugin.json` made with it.
