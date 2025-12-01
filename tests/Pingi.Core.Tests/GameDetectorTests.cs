using System.Linq;
using Xunit;
using Pingi.Core;

namespace Pingi.Core.Tests
{
    public class GameDetectorTests
    {
        [Fact]
        public void DetectInstalledGames_ReturnsEnumerable()
        {
            var games = GameDetector.DetectInstalledGames();
            Assert.NotNull(games);
            // We can't assert specific games in CI; ensure enumeration doesn't throw and returns collection
            var list = games.ToList();
            Assert.IsType<System.Collections.Generic.List<GameInfo>>(list);
        }
    }
}
