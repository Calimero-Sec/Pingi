package main

import (
    "crypto/rand"
    "crypto/rsa"
    "crypto/x509"
    "encoding/pem"
    "flag"
    "fmt"
    "log"
    "net"
    "net/http"
    "sync"
    "sync/atomic"
    "time"
)

var (
    udpPort = flag.Int("udp", 50000, "UDP port to listen on")
    httpPort = flag.Int("http", 8080, "HTTP metrics port")
)

var (
    totalPackets uint64
    totalBytes uint64
    // map client addr -> has session key established
    sessions = struct{
        m map[string][]byte
        sync.RWMutex
    }{ m: make(map[string][]byte) }
)

func main() {
    flag.Parse()

    addr := fmt.Sprintf(":%d", *udpPort)
    pc, err := net.ListenPacket("udp", addr)
    if err != nil {
        log.Fatalf("failed to listen on UDP %s: %v", addr, err)
    }
    defer pc.Close()
    log.Printf("UDP echo server listening on %s", addr)

    // start metrics HTTP server
    http.HandleFunc("/metrics", func(w http.ResponseWriter, r *http.Request) {
        w.Header().Set("Content-Type", "text/plain; version=0.0.4")
        fmt.Fprintf(w, "# HELP pingi_packets_total Total packets processed\n")
        fmt.Fprintf(w, "pingi_packets_total %d\n", atomic.LoadUint64(&totalPackets))
        fmt.Fprintf(w, "# HELP pingi_bytes_total Total bytes processed\n")
        fmt.Fprintf(w, "pingi_bytes_total %d\n", atomic.LoadUint64(&totalBytes))
    })

    go func() {
        haddr := fmt.Sprintf(":%d", *httpPort)
        log.Printf("Metrics HTTP server listening on %s", haddr)
        if err := http.ListenAndServe(haddr, nil); err != nil {
            log.Fatalf("http server failed: %v", err)
        }
    }()

    buf := make([]byte, 65536)
    for {
        n, raddr, err := pc.ReadFrom(buf)
        if err != nil {
            log.Printf("read error: %v", err)
            continue
        }
        atomic.AddUint64(&totalPackets, 1)
        atomic.AddUint64(&totalBytes, uint64(n))

        // handle handshake messages
        if n >= 6 && string(buf[:6]) == "GETPUB" {
            // return public key DER
            pubDer := x509.MarshalPKCS1PublicKey(&priv.PublicKey)
            if _, err := pc.WriteTo(pubDer, raddr); err != nil {
                log.Printf("failed to send pubkey: %v", err)
            }
            continue
        }

        if n >= 3 && string(buf[:3]) == "KEY" {
            // encrypted key follows
            encrypted := make([]byte, n-3)
            copy(encrypted, buf[3:n])
            key, err := rsa.DecryptOAEP(nil, rand.Reader, priv, encrypted, nil)
            if err != nil {
                log.Printf("failed to decrypt session key: %v", err)
                // respond with error
                pc.WriteTo([]byte("ERR"), raddr)
                continue
            }
            // store session key by client address
            sessions.Lock()
            sessions.m[raddr.String()] = key
            sessions.Unlock()
            pc.WriteTo([]byte("OK"), raddr)
            continue
        }

        // For other packets: if a session exists for this client, just echo back the payload
        go func(data []byte, size int, addr net.Addr) {
            // simulate small processing delay
            time.Sleep(5 * time.Millisecond)
            if _, err := pc.WriteTo(data[:size], addr); err != nil {
                log.Printf("write error: %v", err)
            }
        }(append([]byte(nil), buf[:n]...), n, raddr)
    }
}
