# Multi-Path Routing — Pseudocode and Design

This document contains an expanded pseudocode description of the multipath routing engine, monitoring, scheduling, FEC, retransmit, and path selection logic.

## Goals
- Reduce effective latency and packet loss seen by game traffic by using multiple UDP-encrypted paths to edge servers.
- Provide adaptive scheduling that weights paths by RTT, loss, and recent jitter.
- Use FEC and selective duplication to reduce perceivable packet loss without excessive retransmits.

## Data Structures

- Path: {
  id,
  endpoint (ip:port),
  lastProbeRtt, smoothedRtt (EWMA),
  lossRate (EWMA),
  jitter (EWMA),
  bwEstimate,
  score
}

- PacketShard: {seq, flowId, shardIndex, totalShards, payload}
- FecBlock: {baseSeq, k, m, dataShards[], parityShards[]}

## Parameters (tunable)
- probeInterval = 250 ms
- rttEWMA_alpha = 0.2
- lossEWMA_alpha = 0.3
- duplicateThresholdLoss = 0.02 (2%)
- fec_k = 6, fec_m = 2 (6 data + 2 parity for small blocks; adaptive)

## High-level session lifecycle

start_session(flowFilter):
  create virtual adapter (Wintun)
  intercept packets matching flowFilter
  selectedEndpoints = fetchEndpointsForRegion()
  for endpoint in selectedEndpoints: open_udp_tunnel(endpoint)
  for each path: spawn path_probe_loop(path)
  start packet_sender_loop()
  start packet_receiver_loop()

path_probe_loop(path):
  while session_active:
    send probe with timestamp
    wait for reply or timeout
    rtt_sample = now - probe_sent
    update path.smoothedRtt = EWMA(path.smoothedRtt, rtt_sample, rttEWMA_alpha)
    update path.lossRate using ack/miss statistics
    update path.jitter using rtt deltas
    compute path.score = computeScore(path)
    sleep(probeInterval)

computeScore(path):
  rtt_norm = normalize(path.smoothedRtt, 1..200)  # smaller is better
  loss_score = 1 - clamp(path.lossRate, 0, 0.2)
  bw_norm = smoothBandwidthEstimate(path.bwEstimate)
  return w1*(1/rtt_norm) + w2*loss_score + w3*bw_norm

packet_sender_loop():
  buffer = []
  while session_active:
    packet = read_from_virtual_adapter()
    if is_control_packet(packet): handle locally
    assign seq = next_seq()
    if useFec:
      add packet to fecBuffer
      if fecBuffer.size == fec_k:
        fecBlock = buildFecBlock(fecBuffer, fec_m)
        scheduleFecBlock(fecBlock)
        fecBuffer.clear()
    else:
      shards = chunkPacket(packet)
      for shard in shards:
        path = selectPathForShard()
        sendShardOnPath(shard, path)

scheduleFecBlock(fecBlock):
  // distribute data and parity shards across multiple paths
  totalShards = fecBlock.k + fecBlock.m
  weights = [path.score for path in activePaths]
  normalized = normalizeWeights(weights)
  assign shards to paths proportional to normalized weights (round-robin within proportion)
  for each shard assigned: sendShardOnPath(shard, assignedPath)

selectPathForShard():
  // probabilistic selection: prefer higher scored paths but keep diversity
  if high_loss_detected(): return top2_paths_round_robin()
  else: pick by weighted random where weight = path.score

receive_loop():
  while session_active:
    inbound = read_from_any_udp_tunnel()
    decrypt and validate inbound
    if inbound.isFecParity(): insert into fecReconstructor
    else store shard in reorder buffer by seq
    attemptReconstructionIfNeeded()
    outputInOrderPacketsToVirtualAdapter()

attemptReconstructionIfNeeded():
  if missing shards in block and (received dataShards + parityShards >= k):
    reconstructMissing()
    output reconstructed packets

handling_retransmits():
  only for flows where retransmit is acceptable (e.g., tunneled TCP segments)
  detect missing sequence gaps beyond reorder window
  send NACK via control channel to path(s) that saw the packet
  allow limited retransmit attempts to avoid amplification

path_failure_handling():
  if path.offline or path.lossRate > 0.5 or rtt spikes extremely:
    mark path inactive
    increase FEC parity or duplicate rate temporarily
    optionally open additional path to alternate endpoint

security_and_integrity:
  per-session ephemeral keys via ECDH
  AEAD encryption for each tunnel (ChaCha20-Poly1305 or AES-GCM)
  sequence numbers and replay window per-flow

metrics_to_collect:
  per-path RTT, loss, jitter, session throughput, packet duplication rate
  export metrics to Prometheus/OpenTelemetry for offline optimization

Notes:
- Tune fec_k/fec_m based on typical game packet sizes and latency sensitivity.
- Avoid aggressive duplication which wastes bandwidth; favor FEC for short bursts.
- Keep follow-up control messages small and rate-limited to prevent control-plane overload.
