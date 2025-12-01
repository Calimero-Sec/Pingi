package main

import (
    "crypto/hmac"
    crand "crypto/rand"
    "crypto/sha256"
    "encoding/binary"
    "flag"
    "fmt"
    "log"
    "net"
    "net/http"
    "sync"
    "sync/atomic"
    "time"

    "golang.org/x/crypto/chacha20poly1305"
    "golang.org/x/crypto/curve25519"
)

var (
    udpPort  = flag.Int("udp", 50000, "UDP port to listen on")
    httpPort = flag.Int("http", 8080, "HTTP metrics port")
)

var (
    totalPackets uint64
    totalBytes   uint64
    handshakeSuccess uint64
    handshakeFail    uint64
    replayDrops      uint64
    // map client addr -> session
    sessions = struct{
        m map[string]*Session
        sync.RWMutex
    }{ m: make(map[string]*Session) }
)

type Session struct {
    key       []byte
    // lastCounter is the highest seen counter; bitmap tracks recent received counters
    lastCounter uint64
    bitmap      uint64
    lastSeen    time.Time
}

func hkdfExtractExpand(salt, ikm, info []byte, length int) []byte {
    if salt == nil {
        salt = make([]byte, sha256.Size)
    }
    mac := hmac.New(sha256.New, salt)
    mac.Write(ikm)
    prk := mac.Sum(nil)

    okm := make([]byte, length)
    var t []byte
    counter := byte(1)
    written := 0
    for written < length {
        mac2 := hmac.New(sha256.New, prk)
        mac2.Write(t)
        mac2.Write(info)
        mac2.Write([]byte{counter})
        t = mac2.Sum(nil)
        toCopy := len(t)
        if toCopy > length-written {
            toCopy = length - written
        }
        copy(okm[written:], t[:toCopy])
        written += toCopy
        counter++
    }
    return okm
}

func main() {
    flag.Parse()

    // generate ephemeral X25519 keypair (responder)
    priv := make([]byte, 32)
    if _, err := crand.Read(priv); err != nil {
        log.Fatalf("failed to generate server key: %v", err)
    }
    // clamp private scalar per RFC7748
    priv[0] &= 248
    priv[31] &= 127
    priv[31] |= 64
    var basepoint [32]byte
    basepoint[0] = 9
    serverPub, err := curve25519.X25519(priv, basepoint[:])
    if err != nil {
        log.Fatalf("failed to compute server public key: %v", err)
    }

    addr := fmt.Sprintf(":%d", *udpPort)
    pc, err := net.ListenPacket("udp", addr)
    if err != nil {
        log.Fatalf("failed to listen on UDP %s: %v", addr, err)
    }
    defer pc.Close()
    log.Printf("UDP X25519 handshake server listening on %s", addr)

    // start metrics HTTP server
    http.HandleFunc("/metrics", func(w http.ResponseWriter, r *http.Request) {
        w.Header().Set("Content-Type", "text/plain; version=0.0.4")
        fmt.Fprintf(w, "# HELP pingi_packets_total Total packets processed\n")
        fmt.Fprintf(w, "pingi_packets_total %d\n", atomic.LoadUint64(&totalPackets))
        fmt.Fprintf(w, "# HELP pingi_bytes_total Total bytes processed\n")
        fmt.Fprintf(w, "pingi_bytes_total %d\n", atomic.LoadUint64(&totalBytes))
        fmt.Fprintf(w, "# HELP pingi_handshake_success Total successful handshakes\n")
        fmt.Fprintf(w, "pingi_handshake_success %d\n", atomic.LoadUint64(&handshakeSuccess))
        fmt.Fprintf(w, "# HELP pingi_handshake_fail Total failed handshakes\n")
        fmt.Fprintf(w, "pingi_handshake_fail %d\n", atomic.LoadUint64(&handshakeFail))
        fmt.Fprintf(w, "# HELP pingi_replay_drops Total replayed/dropped packets\n")
        fmt.Fprintf(w, "pingi_replay_drops %d\n", atomic.LoadUint64(&replayDrops))
    })

    go func() {
        haddr := fmt.Sprintf(":%d", *httpPort)
        log.Printf("Metrics HTTP server listening on %s", haddr)
        if err := http.ListenAndServe(haddr, nil); err != nil {
            log.Fatalf("http server failed: %v", err)
        }
    }()

    // session cleanup goroutine: purge sessions not seen for expiry duration
    go func() {
        ticker := time.NewTicker(1 * time.Minute)
        defer ticker.Stop()
        expiry := 5 * time.Minute
        for range ticker.C {
            now := time.Now()
            sessions.Lock()
            for k, s := range sessions.m {
                if now.Sub(s.lastSeen) > expiry {
                    delete(sessions.m, k)
                }
            }
            sessions.Unlock()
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

        // handshake: client asks for server pub by sending GETPUB
        if n >= 6 && string(buf[:6]) == "GETPUB" {
            if _, err := pc.WriteTo(serverPub, raddr); err != nil {
                log.Printf("failed to send pubkey: %v", err)
            }
            continue
        }

            // If client sent an initiator public key (32 bytes)
        if n == 32 {
            clientPub := make([]byte, 32)
            copy(clientPub, buf[:32])
            shared, err := curve25519.X25519(priv, clientPub)
            if err != nil {
                log.Printf("curve25519 agreement failed: %v", err)
                pc.WriteTo([]byte("ERR"), raddr)
                continue
            }

            // derive key via HKDF-SHA256
            key := hkdfExtractExpand(nil, shared, []byte("pingu-session"), 32)

            // store session
            sessions.Lock()
            sessions.m[raddr.String()] = &Session{ key: key, lastCounter: 0, bitmap: 0, lastSeen: time.Now() }
            sessions.Unlock()

            atomic.AddUint64(&handshakeSuccess, 1)
            if _, err := pc.WriteTo([]byte("OK"), raddr); err != nil {
                log.Printf("failed to send OK: %v", err)
            }
            continue
        }

        // For other packets: if a session exists for this client, attempt to decrypt and echo back
        go func(data []byte, size int, addr net.Addr) {
            sessions.RLock()
            s := sessions.m[addr.String()]
            sessions.RUnlock()
            if s == nil {
                // no session; ignore or respond with ERR
                pc.WriteTo([]byte("NOSESSION"), addr)
                return
            }

            if size < 28 {
                pc.WriteTo([]byte("TOOSHORT"), addr)
                return
            }
            nonce := data[:12]
            tag := data[12:28]
            cipher := data[28:size]

            // enforce sliding-window replay protection: nonce first 8 bytes are little-endian counter
            ctr := binary.LittleEndian.Uint64(nonce[:8])
            const window = uint64(64)
            sessions.Lock()
            // refresh lastSeen
            s.lastSeen = time.Now()
            // if packet is newer than lastCounter
            if ctr > s.lastCounter {
                shift := ctr - s.lastCounter
                if shift >= 64 {
                    // too big jump; reset bitmap
                    s.bitmap = 0
                } else {
                    s.bitmap = s.bitmap << shift
                }
                // set LSB for this received packet
                s.bitmap |= 1
                s.lastCounter = ctr
            } else {
                // packet is older or within window
                diff := s.lastCounter - ctr
                if diff >= window {
                    // too old
                    sessions.Unlock()
                    atomic.AddUint64(&replayDrops, 1)
                    pc.WriteTo([]byte("REPLAY"), addr)
                    return
                }
                // check bit at position diff
                if (s.bitmap>>diff)&1 == 1 {
                    // duplicate
                    sessions.Unlock()
                    atomic.AddUint64(&replayDrops, 1)
                    pc.WriteTo([]byte("REPLAY"), addr)
                    return
                }
                // mark bit
                s.bitmap |= (1 << diff)
            }
            sessions.Unlock()

            aead, err := chacha20poly1305.NewX(s.key)
            if err != nil {
                log.Printf("failed to create aead: %v", err)
                return
            }
            // chacha20poly1305.Open expects ciphertext+tag
            ct := append(cipher, tag...)
            plain, err := aead.Open(nil, nonce, ct, nil)
            if err != nil {
                pc.WriteTo([]byte("BADAEAD"), addr)
                return
            }

            // lastSeen already updated and bitmap/lastCounter updated under lock

            // echo: re-seal plaintext with same key
            outNonce := make([]byte, 12)
            binary.LittleEndian.PutUint64(outNonce[:8], s.lastNonce)
            // rest zero
            outAead, _ := chacha20poly1305.NewX(s.key)
            outCt := outAead.Seal(nil, outNonce, plain, nil)
            // outCt = ciphertext||tag
            outCipher := outCt[:len(outCt)-16]
            outTag := outCt[len(outCt)-16:]
            outBuf := make([]byte, 12+16+len(outCipher))
            copy(outBuf[0:12], outNonce)
            copy(outBuf[12:28], outTag)
            copy(outBuf[28:], outCipher)

            if _, err := pc.WriteTo(outBuf, addr); err != nil {
                log.Printf("write error: %v", err)
            }
        }(append([]byte(nil), buf[:n]...), n, raddr)
    }
}
