# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

- feat: migrate Tunnel to X25519 (Curve25519) KEX + HKDF-SHA256 and ChaCha20-Poly1305
- feat: Go edge server updated to X25519, per-session HKDF key derivation
- feat: server: bitmap sliding-window replay protection, session expiry, and metrics
- test: integration tests for handshake and replay detection
- ci: install Go and run tests; added format/lint steps
- docs: README with run/test instructions

### Release notes (suggested PR body)

This PR introduces the following:

- Migration of client/server tunnel key exchange to X25519 for modern, fast ECDH.
- Consistent HKDF-SHA256 key derivation and ChaCha20-Poly1305 AEAD for the data plane.
- Server-side replay protection using a bitmap sliding window (window size 64) and session expiry.
- Integration tests that run a live handshake and validate encrypted echo behavior.
- CI additions: linting/format checks and a release workflow that builds artifacts on tag push.

Security considerations:

- The prototype demonstrates the X25519 flow. For production, the following should be completed:
	- Authenticated control-plane and endpoint authentication (TLS/JWT) for server registration.
	- Stronger anti-replay (larger window or per-session sequence numbers with MAC binding).
	- Rate-limiting and per-client quotas.
	- Signed release artifacts and reproducible build steps.

