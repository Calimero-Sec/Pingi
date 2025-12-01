# Pingi Edge — Minimal UDP Echo Server (Prototype)

This is a small prototype UDP echo server intended for local integration tests with the Pingi client multipath probe loops.

Build (requires Go >= 1.20):

```powershell
go build -o pingi-edge ./backend/edge
```

Run:

```powershell
# starts UDP echo on 50000 and metrics on 8080
.\pingi-edge -udp 50000 -http 8080
```

Endpoints:
- UDP: listens for incoming UDP datagrams and echoes them back to the sender.
- HTTP: `/metrics` returns simple Prometheus-style counters `pingi_packets_total` and `pingi_bytes_total`.

Usage:
- Start one or more edge servers on different ports or hosts and point the `MultipathEngine` at them for probe and routing tests.
