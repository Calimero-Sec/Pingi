# Pingi Security Plan

This document outlines security measures for the Pingi project — covering data-plane encryption, authentication, update mechanisms, telemetry minimization, and abuse mitigation.

## Data-plane encryption
- Per-session ephemeral key exchange using ECDH (Curve25519).
- Use AEAD ciphers for tunnels: prefer ChaCha20-Poly1305 for speed and simplicity; AES-GCM as alternative on hardware-accelerated platforms.
- Include sequence numbers and a sliding replay window to prevent replay attacks.

## Control-plane security
- All control-plane APIs served over TLS 1.3 using strong ciphers.
- Issue short-lived JWT session tokens after successful auth; sign tokens with server private key and validate on edge.
- Use mutual TLS for administrative interfaces and service-to-service communication.

## Authentication and subscription
- Use OAuth-like flow for login; primary auth via email/password or OAuth providers.
- Store only hashed email and minimal profile info; payment data handled by Stripe (no sensitive card data on our servers).
- Session tokens include entitlements and expiry; validate on each new session establishment.

## Update mechanism
- Sign all update artifacts (code-signed installers) and publish signed manifest.
- Client verifies signature + checksum before applying updates.

## Telemetry & privacy
- Collect minimal telemetry: per-path RTT/loss in aggregated, non-identifying form.
- Store PII separately and encrypted at rest; avoid sending it with telemetry events.
- Provide users with opt-out for analytics and clear privacy policy.

## DDoS & abuse mitigation
- Use cloud DDoS protection for public endpoints (Cloudflare, AWS Shield) in front of control plane.
- Edge UDP endpoints enforce per-client rate limits and behavioral heuristics.
- Implement connection throttling and session limits per account to prevent abuse.

## Logging and operational security
- Redact PII in logs. Store logs in centralized, access-controlled system (Loki/ELK) with RBAC.
- Rotate keys and secrets periodically. Use a secrets manager (Vault/Azure KeyVault).

## Secure development and CI
- Enforce code scanning and dependency checks in CI pipelines.
- Sign artifacts in CI before release.

## Incident response & monitoring
- Maintain playbooks for key incidents (credential compromise, DDoS, data leakage).
- Monitor metrics and set alert thresholds for anomalous traffic patterns.

## Regulatory & legal
- Provide privacy policy and terms of service that explain telemetry and trial/licensing behavior.
