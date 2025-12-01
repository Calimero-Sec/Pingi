# Pingi Wire Protocol — v1

This document describes the wire protocol v1 used by the Pingi client and edge server prototypes. It covers the handshake, message formats, key derivation, AEAD usage, nonce rules, replay protection, versioning, and implementation notes for the C# and Go reference code.

Summary
- KEX: X25519 (Curve25519) ephemeral ECDH
- KDF: HKDF-SHA256
- AEAD: ChaCha20-Poly1305 (IETF, 96-bit nonce, 16-byte tag)
- Wire: UDP messages (simple, small message formats for handshake and sealed payloads)
- Replay protection: per-session bitmap sliding window (64-bit)

Goals
- Secure, forward-secret key exchange for per-session AEAD keys
- Small and deterministic wire formats for easy parsing
- Minimal server-side state (session key + replay/window + lastSeen)
- Easy to implement in both C# and Go (reference implementations provided)

Wire Protocol Overview (v1)

1. Client discovers server public key
   - Client sends ASCII `GETPUB` to the server UDP port.
   - Server responds with a 32-byte raw X25519 public key (raw public key format, per RFC7748).

2. KEX (client -> server)
   - Client generates an ephemeral X25519 keypair (32-byte private scalar, clamped per RFC7748) and computes the 32-byte public key.
   - Client sends the 32-byte initiator public key as a single UDP packet (no header), exactly 32 bytes.
   - Server computes shared = X25519(server_priv, initiator_pub).
   - Server derives the symmetric key via HKDF-SHA256: `key = HKDF-ExtractAndExpand(salt=null, IKM=shared, info="pingu-session", L=32)`.
   - Server stores session state associated with client address: { key, lastCounter=0, bitmap=0, lastSeen=now }.
   - Server replies with ASCII `OK` on success, or `ERR` on failure.

Notes:
- The server's X25519 key is *ephemeral* in this prototype (generated on server start). For production, servers should have long-term identity keys and use authenticated control-plane registration.

3. Sealed payloads (client <-> server)
- After `OK`, both sides use the derived 32-byte symmetric key with ChaCha20-Poly1305 AEAD.
- Wire format for a sealed packet:
  - `nonce` (12 bytes) || `tag` (16 bytes) || `ciphertext` (variable)

Nonce format (96 bits):
- First 8 bytes: little-endian unsigned 64-bit counter (monotonic per-session from the initiator side that sends it).
- Last 4 bytes: zeros (reserved)

AEAD usage notes
- The AEAD is constructed as ChaCha20-Poly1305 with the derived key.
- Associated data (AD): current prototype uses no AD (null). Recommendation: include a small header in AD, e.g., protocol version, session id, or a short direction byte to bind context.

Replay protection (server)
- The server implements a sliding-window bitmap replay check per session:
  - Keep `lastCounter` (the highest counter seen) and a 64-bit `bitmap` where bit 0 corresponds to `lastCounter`, bit 1 to `lastCounter-1`, etc.
  - On receiving a packet with counter `ctr`:
    - If `ctr > lastCounter`: shift `bitmap` left by (`ctr - lastCounter`), set LSB to 1, set `lastCounter = ctr`.
    - Else (ctr <= lastCounter): compute `diff = lastCounter - ctr`.
      - If `diff >= 64`: treat as too old — reject as replay.
      - Else check `bitmap >> diff & 1`: if 1, it's a duplicate — reject. Otherwise set that bit to 1 and accept.
  - This allows reordering up to 63 packets and detects duplicates.

Session lifetime and cleanup
- `lastSeen` timestamp updated on each accepted packet. Server runs a cleanup goroutine that evicts sessions not seen for an expiry (prototype: 5 minutes).

Key derivation details
- Shared secret: the raw X25519 output (32 bytes) is used as IKM.
- HKDF: Extract with salt = zeros (sha256 length) per the code's Extract implementation; Expand with info = ASCII `"pingu-session"` and output length L = 32 bytes.
- The 32-byte HKDF output is the symmetric key used by ChaCha20-Poly1305.

Session identifiers
- Current prototype does not send an explicit session ID on the wire. For production, derive a session ID as the first 8 or 16 bytes of HKDF(shared, info="pingu-session-id") and include it in messages or AD to permit routing and logging without relying on remote IP:port alone.

Wire protocol message summary (example sequences)

Client -> Server: `GETPUB` (ASCII)
Server -> Client: `server_pub` (32 bytes)
Client -> Server: `initiator_pub` (32 bytes)
Server -> Client: `OK` (ASCII)  // or `ERR`
Client -> Server: `nonce(12) || tag(16) || ciphertext`
Server -> Client: `nonce(12) || tag(16) || ciphertext` (echo or response)

Example (hex) — for illustration only
- Suppose counter = 1 -> nonce = 0x010000000000000000000000
- ciphertext (plaintext "ping") after AEAD might be: `ciphertext||tag` (variable)
- packet: `010000000000000000000000 || <16byte tag> || <ciphertext>`

Versioning and upgrade path
- The wire protocol should include an explicit version token in a future revision, e.g., server responds to `GETPUB` with `v1||pub` or include a small `version` byte in AD.
- Clients and servers should negotiate protocol versions at handshake time. For compatibility: if an old client receives a newer server response, it must fail gracefully.

Implementation notes — C# (Pingi.Core/Tunnel.cs)
- Uses `NSec.Cryptography` KeyAgreementAlgorithm.X25519 to create ephemeral keys.
- `PublicKey.Export(KeyBlobFormat.RawPublicKey)` yields 32-byte public key to send.
- Use `KeyAgreementAlgorithm.X25519.Agree(privateKey, peerPublicKey)` to derive the shared secret.
- HKDF helper implemented (Extract+Expand) in `Hkdf.ExtractAndExpand` (HMAC-SHA256).
- AEAD: `ChaCha20Poly1305` (System.Security.Cryptography) used with 12-byte nonce and 16-byte tag; Seal/Open functions produce/consume `nonce||tag||ciphertext`.
- Nonce counter is a 64-bit little-endian in the first 8 bytes; increment before sending each message.

Implementation notes — Go (backend/edge/server.go)
- Server generates a 32-byte private scalar (`priv`) and clamps per RFC7748: `priv[0] &= 248; priv[31] &= 127; priv[31] |= 64`.
- `curve25519.X25519(priv, basepoint)` yields the server public key (basepoint is 9).
- On receiving 32-byte initiator public, compute `shared, _ := curve25519.X25519(priv, clientPub)`.
- Derive key via HKDF-SHA256 (simple Extract+Expand implemented in code) to 32 bytes.
- AEAD: `chacha20poly1305.NewX(key)` used. For Open, pass nonce(12) and `ciphertext||tag`.
- Replay protection: the bitmap sliding-window algorithm described above.

Recommended Improvements (production)
- Add protocol versioning to handshake and include version in AD.
- Include a session ID in AD and logs to avoid relying on IP:port.
- Bind direction/role into AD (client->server vs server->client) to prevent reflection attacks.
- Rotate AEAD keys periodically using re-keying: e.g., derive `next_key = HKDF(key, "rekey", 32)` on schedule or after N messages.
- Authenticate control-plane (server registration) with long-term keys and TLS; avoid accepting unauthenticated ephemeral public keys in production.
- Use monotonic nonces strictly (per-key) to avoid AEAD misuse; if counter wraps, re-key immediately.
- Consider using AEAD associated data that includes a timestamp or sequence number field to strengthen replay detection.

Compatibility note
- This document describes Wire Protocol v1 used by the current code in this repository. It replaces older RSA-based KEX prototypes; mixing clients that use RSA-OAEP with X25519 servers (or vice versa) is incompatible. Plan migration windows or version negotiation for mixed deployments.

Appendix: HKDF pseudocode (SHA-256)

Extract(salt, IKM): PRK = HMAC-SHA256(salt, IKM)
Expand(PRK, info, L): T(0) = empty; T(1) = HMAC-SHA256(PRK, T(0)||info||0x01); T(2) = HMAC(PRK, T(1)||info||0x02); OKM = T(1)||T(2)||... (truncate to L)

Appendix: Nonce increments and AD guidance
- Nonce generation: counter++ (64-bit little-endian) -> nonce = LE(counter) || 0x00000000
- Associated data (recommended): `AD = version || session_id || direction_byte` where `direction_byte` = 0x01 for client->server, 0x02 for server->client.

Change history
- v1: initial X25519-based handshake and AEAD usage; server-side bitmap replay protection; minimal AD (none) in prototypes.

Contact
- For questions about this protocol or changes required for production deployments, contact the repository owner or the network/security team listed in the PR.
