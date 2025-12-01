using System;
using Xunit;
using Pingi.Core;

namespace Pingi.Core.Tests
{
    public class TunnelTests
    {
        [Fact]
        public void KeyExchange_EncryptsAndDecrypts()
        {
            // Responder creates keypair
            var responder = Tunnel.CreateResponder();
            var pub = responder.GetPublicKeyBytes();

            // Initiator creates symmetric key and encrypted blob
            var (initiator, encryptedKey) = Tunnel.InitiateFromResponderPublicKey(pub);

            // Responder accepts and derives same symmetric key
            responder.AcceptEncryptedKey(encryptedKey);

            var message = System.Text.Encoding.UTF8.GetBytes("hello pingi");
            var sealed = initiator.Seal(message);
            var opened = responder.Open(sealed);
            Assert.Equal(message, opened);
        }
    }
}
