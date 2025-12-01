# Pingi (Network Optimization for Gamers)

This repository contains design material and early prototypes for Pingi — a Windows application to reduce latency and improve stability for online games.

Diagram Preview

![Pingi architecture preview](./diagrams/architecture-web.png)

See `diagrams/` for the full-resolution PNGs, SVG source, and PDF export.

---

Local development notes

Requirements
- .NET 8 SDK (for building and running C# projects and tests)
- Go 1.21+ (for building/running the edge server prototype)

Quick run
1) Start the Go edge server (in a terminal):

```powershell
cd E:\Pingi\backend\edge
go run server.go
```

2) In another terminal, run the C# client (requires .NET SDK):

```powershell
cd E:\Pingi
dotnet run --project Pingi.Client --configuration Release
```

Run tests
- Restore and run unit+integration tests (integration launches the Go server if `go` is available):

```powershell
cd E:\Pingi
dotnet restore
dotnet test --verbosity normal
```

Notes
- The integration test will attempt to run `go run backend/edge/server.go` from the repository root. Ensure `go` is on PATH for CI or local runs if you want the integration test to exercise the live server.
- CI (GitHub Actions) installs Go and .NET; the workflow will run `dotnet test` which includes the integration test.

Security
- The prototype uses X25519 (Curve25519) for key exchange, HKDF-SHA256 for key derivation, and ChaCha20-Poly1305 for AEAD.
- Replay protection is implemented server-side as a sliding window (size 64). This is a prototype and should be hardened before production.

If you'd like, I can:
- Harden the replay window and session lifecycle further,
- Add logging and metrics to the Go server,
- Add packaging/build scripts for production releases.
