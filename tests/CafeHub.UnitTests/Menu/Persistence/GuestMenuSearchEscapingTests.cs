using CafeHub.Infrastructure.Menu;

namespace CafeHub.UnitTests.Menu.Persistence
{
    public sealed class GuestMenuSearchEscapingTests
    {
        [Theory]
        [InlineData("", "")]
        [InlineData("Espresso", "Espresso")]
        [InlineData("50%", @"50\%")]
        [InlineData("a_b", @"a\_b")]
        [InlineData(@"a\b", @"a\\b")]
        [InlineData(@"50%_\", @"50\%\_\\")]
        [InlineData("قهوة", "قهوة")]
        public void EscapeLike_EscapesWildcardsAndEscapeCharacter(string input, string expected)
        {
            Assert.Equal(expected, GuestMenuStore.EscapeLike(input));
        }
    }
}
