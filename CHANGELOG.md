# Changelog

All notable changes to this project will be documented in this file.

## [Unreleased]

- feat: migrate Tunnel to X25519 (Curve25519) KEX + HKDF-SHA256 and ChaCha20-Poly1305
- feat: Go edge server updated to X25519, per-session HKDF key derivation
- feat: server: bitmap sliding-window replay protection, session expiry, and metrics
- test: integration tests for handshake and replay detection
- ci: install Go and run tests; added format/lint steps
- docs: README with run/test instructions
