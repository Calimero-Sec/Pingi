# Pingi Control Plane — Backend API

This document shows example requests for the control-plane API (see `backend/api/openapi.yaml`).

1) Authenticate (get JWT):

```bash
curl -X POST "https://api.pingi.example.com/v1/auth/login" \
  -H "Content-Type: application/json" \
  -d '{"email":"user@example.com","password":"secret"}'
```

Response:
```json
{ "token": "<jwt>", "expires_in": 3600 }
```

2) List edge endpoints for a region:

```bash
curl -H "Authorization: Bearer <jwt>" "https://api.pingi.example.com/v1/endpoints?region=eu-west"
```

3) Send aggregated telemetry (client -> server):

```bash
curl -X POST "https://api.pingi.example.com/v1/telemetry/ingest" \
  -H "Authorization: Bearer <jwt>" \
  -H "Content-Type: application/json" \
  -d '{"client_id":"anon-123","session_id":"s-456","metrics":{"rtt_ms":45,"loss":0.01}}'
```

4) Validate license / trial status:

```bash
curl -X POST "https://api.pingi.example.com/v1/license/validate" \
  -H "Authorization: Bearer <jwt>" \
  -H "Content-Type: application/json" \
  -d '{"user_id":"user-123","device_hash":"<device-hash>"}'
```

Adapt these examples to your staging / production host and API keys.
