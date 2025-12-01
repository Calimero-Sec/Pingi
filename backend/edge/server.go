package main

import (
    "flag"
    "fmt"
    "log"
    "net"
    "net/http"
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

        // simple echo — send payload back to sender
        go func(data []byte, size int, addr net.Addr) {
            // simulate small processing delay
            time.Sleep(5 * time.Millisecond)
            if _, err := pc.WriteTo(data[:size], addr); err != nil {
                log.Printf("write error: %v", err)
            }
        }(append([]byte(nil), buf[:n]...), n, raddr)
    }
}
