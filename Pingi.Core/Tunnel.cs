using System;
using System.Security.Cryptography;
using System.Text;
using NSec.Cryptography;

namespace Pingi.Core
{
    // Tunnel using X25519 (Curve25519) + HKDF-SHA256 to derive a symmetric key, then ChaCha20-Poly1305.
    public class Tunnel
    {
        private byte[]? _symmetricKey; // 32 bytes key for ChaCha20-Poly1305
        private ulong _nonceCounter;
        private Key? _x25519Key; // NSec Key for X25519 (private)

        private Tunnel() { }

        // Create a responder holding an ephemeral X25519 keypair
        public static Tunnel CreateResponder()
        {
            var t = new Tunnel();
            t._x25519Key = Key.Create(KeyAgreementAlgorithm.X25519, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });
            return t;
        }

        // Export responder's public key (32 bytes raw X25519 public key)
        public byte[] GetPublicKeyBytes()
        {
            if (_x25519Key == null) throw new InvalidOperationException("Not a responder.");
            return _x25519Key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        }

        // Initiator: given responder's public key (32 bytes), create X25519 key and derive shared key.
        // Returns (Tunnel initiator, initiatorPublicKeyBytes)
        public static (Tunnel initiator, byte[] initiatorPub) InitiateFromResponderPublicKey(byte[] responderPub)
        {
            if (responderPub == null || responderPub.Length != 32) throw new ArgumentException("Responder public key must be 32 bytes (X25519)");
            var initiator = new Tunnel();
            initiator._x25519Key = Key.Create(KeyAgreementAlgorithm.X25519, new KeyCreationParameters { ExportPolicy = KeyExportPolicies.AllowPlaintextExport });

            var responderPk = PublicKey.Import(KeyAgreementAlgorithm.X25519, responderPub, KeyBlobFormat.RawPublicKey);
            var shared = KeyAgreementAlgorithm.X25519.Agree(initiator._x25519Key, responderPk);

            initiator._symmetricKey = Hkdf.ExtractAndExpand(null, shared, Encoding.UTF8.GetBytes("pingu-session"), 32);

            var initiatorPub = initiator._x25519Key.PublicKey.Export(KeyBlobFormat.RawPublicKey);
            return (initiator, initiatorPub);
        }

        // Responder: accept initiator public key (32 bytes) and derive key
        public void AcceptInitiatorPublic(byte[] initiatorPub)
        {
            if (_x25519Key == null) throw new InvalidOperationException("Responder key not initialized.");
            if (initiatorPub == null || initiatorPub.Length != 32) throw new ArgumentException("Initiator public key must be 32 bytes (X25519)");
            var initiatorPk = PublicKey.Import(KeyAgreementAlgorithm.X25519, initiatorPub, KeyBlobFormat.RawPublicKey);
            var shared = KeyAgreementAlgorithm.X25519.Agree(_x25519Key, initiatorPk);
            _symmetricKey = Hkdf.ExtractAndExpand(null, shared, Encoding.UTF8.GetBytes("pingu-session"), 32);
        }

        // Encrypt plaintext and return ciphertext (nonce || tag || ciphertext)
        public byte[] Seal(byte[] plaintext, byte[]? associatedData = null)
        {
            if (_symmetricKey == null) throw new InvalidOperationException("Tunnel key not established.");
            var nonce = new byte[12]; // 96-bit nonce
            var ctr = _nonceCounter++;
            Array.Copy(BitConverter.GetBytes(ctr), 0, nonce, 0, 8);

            var cipher = new byte[plaintext.Length];
            var tag = new byte[16];
            ChaCha20Poly1305 chacha = new ChaCha20Poly1305(_symmetricKey);
            chacha.Encrypt(nonce, plaintext, cipher, tag, associatedData);

            var outBuf = new byte[12 + 16 + cipher.Length];
            Buffer.BlockCopy(nonce, 0, outBuf, 0, 12);
            Buffer.BlockCopy(tag, 0, outBuf, 12, 16);
            Buffer.BlockCopy(cipher, 0, outBuf, 28, cipher.Length);
            return outBuf;
        }

        // Decrypt a ciphertext produced by Seal
        public byte[] Open(byte[] sealed, byte[]? associatedData = null)
        {
            if (_symmetricKey == null) throw new InvalidOperationException("Tunnel key not established.");
            if (sealed.Length < 28) throw new ArgumentException("Sealed data too short");
            var nonce = new byte[12];
            var tag = new byte[16];
            Array.Copy(sealed, 0, nonce, 0, 12);
            Array.Copy(sealed, 12, tag, 0, 16);
            var cipherLen = sealed.Length - 28;
            var cipher = new byte[cipherLen];
            Array.Copy(sealed, 28, cipher, 0, cipherLen);

            var plaintext = new byte[cipherLen];
            ChaCha20Poly1305 chacha = new ChaCha20Poly1305(_symmetricKey);
            chacha.Decrypt(nonce, cipher, tag, plaintext, associatedData);
            return plaintext;
        }
    }

    // Minimal HKDF helper (extract+expand) using HMACSHA256
    internal static class Hkdf
    {
        public static byte[] ExtractAndExpand(byte[]? salt, byte[] ikm, byte[] info, int length)
        {
            // extract
            byte[] prk;
            using (var hmac = new HMACSHA256(salt ?? new byte[32]))
            {
                prk = hmac.ComputeHash(ikm);
            }

            // expand
            var okm = new byte[length];
            var previous = new byte[0];
            int pos = 0;
            byte counter = 1;
            while (pos < length)
            {
                using var hmac2 = new HMACSHA256(prk);
                hmac2.TransformBlock(previous, 0, previous.Length, null, 0);
                hmac2.TransformBlock(info, 0, info.Length, null, 0);
                hmac2.TransformFinalBlock(new byte[] { counter }, 0, 1);
                var t = hmac2.Hash;
                var toCopy = Math.Min(t.Length, length - pos);
                Array.Copy(t, 0, okm, pos, toCopy);
                pos += toCopy;
                previous = t;
                counter++;
            }
            return okm;
        }
    }
}
