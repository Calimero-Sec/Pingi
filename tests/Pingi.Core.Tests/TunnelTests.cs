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

            // Initiator creates ECDH key and returns initiator public point
            var (initiator, initiatorPub) = Tunnel.InitiateFromResponderPublicKey(pub);

            // Responder accepts initiator public point and derives same symmetric key
            responder.AcceptInitiatorPublic(initiatorPub);

            var message = System.Text.Encoding.UTF8.GetBytes("hello pingi");
            var sealed = initiator.Seal(message);
            var opened = responder.Open(sealed);
            Assert.Equal(message, opened);
        }
    }
}
