using System;
using System.Security.Cryptography;

namespace Pingi.Core
{
    // Simple tunnel helper using RSA-OAEP to securely exchange a symmetric key,
    // then ChaCha20-Poly1305 for AEAD encryption.
    public class Tunnel
    {
        private byte[]? _key; // 32 bytes key for ChaCha20-Poly1305
        private ulong _nonceCounter;
        private RSA? _rsa; // only for responder that holds private key

        private Tunnel() { }

        // Create a responder that holds an RSA private key and can accept encrypted keys
        public static Tunnel CreateResponder(int rsaKeySize = 2048)
        {
            var t = new Tunnel();
            t._rsa = RSA.Create(rsaKeySize);
            return t;
        }

        // Export responder's public key (SubjectPublicKeyInfo DER)
        public byte[] GetPublicKeyBytes()
        {
            if (_rsa == null) throw new InvalidOperationException("Not a responder.");
            return _rsa.ExportSubjectPublicKeyInfo();
        }

        // Initiator: create Tunnel, generate symmetric key, encrypt with responder public key
        // Returns (tunnel, encryptedKey)
        public static (Tunnel initiator, byte[] encryptedKey) InitiateFromResponderPublicKey(byte[] responderPubKey)
        {
            var initiator = new Tunnel();
            // generate symmetric key
            initiator._key = RandomNumberGenerator.GetBytes(32);

            // import responder public key
            using var rsa = RSA.Create();
            rsa.ImportSubjectPublicKeyInfo(responderPubKey, out _);
            var encrypted = rsa.Encrypt(initiator._key, RSAEncryptionPadding.OaepSHA256);
            return (initiator, encrypted);
        }

        // Responder: accept encrypted symmetric key and initialize tunnel
        public void AcceptEncryptedKey(byte[] encryptedKey)
        {
            if (_rsa == null) throw new InvalidOperationException("Responder RSA key not initialized.");
            _key = _rsa.Decrypt(encryptedKey, RSAEncryptionPadding.OaepSHA256);
        }

        // Encrypt plaintext and return ciphertext (nonce || tag || ciphertext)
        public byte[] Seal(byte[] plaintext, byte[]? associatedData = null)
        {
            if (_key == null) throw new InvalidOperationException("Tunnel key not established.");
            var nonce = new byte[12]; // 96-bit nonce
            var ctr = _nonceCounter++;
            // little-endian counter into nonce
            Array.Copy(BitConverter.GetBytes(ctr), 0, nonce, 0, 8);
            // remaining 4 bytes are zero

            var cipher = new byte[plaintext.Length];
            var tag = new byte[16];
            ChaCha20Poly1305 chacha = new ChaCha20Poly1305(_key);
            chacha.Encrypt(nonce, plaintext, cipher, tag, associatedData);

            // format: nonce(12) || tag(16) || cipher
            var outBuf = new byte[12 + 16 + cipher.Length];
            Buffer.BlockCopy(nonce, 0, outBuf, 0, 12);
            Buffer.BlockCopy(tag, 0, outBuf, 12, 16);
            Buffer.BlockCopy(cipher, 0, outBuf, 28, cipher.Length);
            return outBuf;
        }

        // Decrypt a ciphertext produced by Seal
        public byte[] Open(byte[] sealed, byte[]? associatedData = null)
        {
            if (_key == null) throw new InvalidOperationException("Tunnel key not established.");
            if (sealed.Length < 28) throw new ArgumentException("Sealed data too short");
            var nonce = new byte[12];
            var tag = new byte[16];
            Array.Copy(sealed, 0, nonce, 0, 12);
            Array.Copy(sealed, 12, tag, 0, 16);
            var cipherLen = sealed.Length - 28;
            var cipher = new byte[cipherLen];
            Array.Copy(sealed, 28, cipher, 0, cipherLen);

            var plaintext = new byte[cipherLen];
            ChaCha20Poly1305 chacha = new ChaCha20Poly1305(_key);
            chacha.Decrypt(nonce, cipher, tag, plaintext, associatedData);
            return plaintext;
        }
    }
}
