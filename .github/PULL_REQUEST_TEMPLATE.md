## Summary

This PR contains the X25519 migration and supporting changes.

**What it does**
- Migrates `Pingi.Core.Tunnel` to X25519 (Curve25519) key exchange (NSec.Cryptography)
- Updates `backend/edge/server.go` to use X25519 + HKDF-SHA256 and ChaCha20-Poly1305
- Adds bitmap sliding-window replay protection and session expiry
- Adds integration tests and replay unit tests that exercise the handshake
- Adds CI steps for linting/formatting and integration testing
- Adds packaging scripts and a changelog

**Testing**
- Unit tests and integration tests included under `tests/Pingi.Core.Tests/`.
- Run `dotnet test` locally (requires .NET 8 and Go 1.21+).

**Notes**
- The repo currently uses a local branch `release/x25519-migration`.
- Please ensure your CI has permissions to publish releases if tagging.

**Changelog**
See `CHANGELOG.md` for full details.
